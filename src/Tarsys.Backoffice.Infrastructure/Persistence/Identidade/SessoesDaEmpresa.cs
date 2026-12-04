using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>
/// Derruba as sessões de todos os acessos da empresa desativada (spec 004, FR-014): encerra as sessões de login e
/// revoga as autorizações e os tokens OIDC de cada <c>sub</c>. Cada acesso fica no registro de autenticação.
/// </summary>
public sealed class SessoesDaEmpresa(
    IdentidadeDbContext contexto,
    IOpenIddictAuthorizationManager autorizacoes,
    IOpenIddictTokenManager tokens,
    ICorrelacao correlacao,
    IOrigemRequest origem,
    TimeProvider relogio) : ISessoesDaEmpresa
{
    public const string Motivo = "EmpresaDesativada";

    public async Task RevogarTodasAsync(Guid empresaId, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var acessos = await contexto.Set<Acesso>().Where(a => a.EmpresaId == empresaId).Select(a => a.Id)
            .ToListAsync(ct).ConfigureAwait(false);
        var abertas = await contexto.Set<SessaoLogin>()
            .Where(s => acessos.Contains(s.AcessoId) && s.EncerradaEm == null)
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var sessao in abertas)
        {
            sessao.Encerrar(agora);
        }

        foreach (var acessoId in acessos)
        {
            var sub = acessoId.ToString();
            await autorizacoes.RevokeAsync(sub, client: null, status: null, type: null, ct).ConfigureAwait(false);
            await tokens.RevokeAsync(sub, client: null, status: null, type: null, ct).ConfigureAwait(false);
            contexto.Add(RegistroAutenticacao.Registrar(EventoAutenticacao.SessaoRevogada, Motivo, empresaId, acessoId,
                origem.Ip, origem.Navegador, correlacao.Id, agora));
        }
    }
}
