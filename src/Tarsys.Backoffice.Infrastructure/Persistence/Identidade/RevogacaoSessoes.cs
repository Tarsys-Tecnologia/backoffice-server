using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>
/// Derruba as sessões de um acesso (spec 003 FR-024): encerra as sessões de login (menos a de quem pediu) e revoga as
/// autorizações e os tokens OIDC do <c>sub</c>, para nenhuma renovação passar. Fica no registro de autenticação (FR-027)
/// e cada produto de cliente do pedido recebe <c>AcessoRevogado</c> (spec 004 FR-011), com o mesmo instante.
/// </summary>
public sealed class RevogacaoSessoes(
    IdentidadeDbContext contexto,
    IOpenIddictAuthorizationManager autorizacoes,
    IOpenIddictTokenManager tokens,
    IOutbox outbox,
    ICorrelacao correlacao,
    IOrigemRequest origem,
    TimeProvider relogio) : IRevogacaoSessoes
{
    public async Task RevogarAsync(Revogacao pedido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var agora = relogio.GetUtcNow();
        var abertas = await contexto.Set<SessaoLogin>()
            .Where(s => s.AcessoId == pedido.AcessoId && s.EncerradaEm == null && s.Id != pedido.Exceto)
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var sessao in abertas)
        {
            sessao.Encerrar(agora);
        }

        var sub = pedido.AcessoId.ToString();
        await autorizacoes.RevokeAsync(sub, client: null, status: null, type: null, ct).ConfigureAwait(false);
        await tokens.RevokeAsync(sub, client: null, status: null, type: null, ct).ConfigureAwait(false);
        var empresaId = await contexto.Set<Acesso>().Where(a => a.Id == pedido.AcessoId).Select(a => (Guid?)a.EmpresaId)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        contexto.Add(RegistroAutenticacao.Registrar(EventoAutenticacao.SessaoRevogada, pedido.Motivo.ToString(), empresaId,
            pedido.AcessoId, origem.Ip, origem.Navegador, correlacao.Id, agora));
        await EncerrarSuportesAsync(pedido.AcessoId, agora, ct).ConfigureAwait(false);

        if (empresaId is not { } tenant)
        {
            return;
        }

        var dados = new DadosAcessoRevogado(pedido.AcessoId, RevogacaoProdutos.RevogadoEm(agora),
            RevogacaoProdutos.MotivoDoEvento(pedido.Motivo));
        foreach (var produto in RevogacaoProdutos.Destinos(pedido.ProdutosAvisar))
        {
            outbox.Gravar(new EventoIntegracao(EventosProdutos.AcessoRevogado, EventosProdutos.VersaoAcessoRevogado,
                tenant, produto, dados));
        }
    }

    /// <summary>
    /// Staff revogado: as sessões de suporte ativas dele acabam com <c>AcessoDoStaffRevogado</c>, cada uma avisando o produto
    /// dela (spec 006, FR-015; research R6). Os tokens de suporte já caíram com a revogação do <c>sub</c> acima.
    /// </summary>
    private async Task EncerrarSuportesAsync(Guid acessoId, DateTimeOffset agora, CancellationToken ct)
    {
        var ativas = await contexto.Set<SessaoSuporte>()
            .Where(s => s.StaffAcessoId == acessoId && s.EncerradaEm == null && s.FimPrevisto > agora)
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var sessao in ativas)
        {
            _ = sessao.Encerrar(null, null, MotivoEncerramentoSuporte.AcessoDoStaffRevogado, agora);
            outbox.Gravar(RevogacaoProdutos.SuporteEncerrado(sessao, agora));
            contexto.Add(RegistroAutenticacao.Registrar(EventoAutenticacao.SuporteEncerrado, nameof(MotivoEncerramentoSuporte.AcessoDoStaffRevogado),
                sessao.EmpresaId, acessoId, origem.Ip, origem.Navegador, correlacao.Id, agora, sessao.Id));
        }
    }
}
