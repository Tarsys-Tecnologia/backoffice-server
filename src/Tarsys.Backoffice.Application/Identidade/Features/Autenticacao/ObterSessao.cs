using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;

/// <summary>Quem está logado e qual etapa falta (spec FR-010; contrato autenticacao-api, <c>GET /sessao</c>).</summary>
public sealed record ObterSessaoQuery(Guid? SessaoId) : IQuery<SituacaoSessao>;

public sealed record SituacaoSessao(bool Autenticado, string? Etapa, string? Nome, string? Usuario, string? CodigoEmpresa, string? EmailMascarado)
{
    public static readonly SituacaoSessao Nenhuma = new(false, null, null, null, null, null);
}

public sealed class ObterSessaoHandler(ISessaoRepositorio sessoes, IAcessoRepositorio acessos, IGestaoConsulta gestao)
    : IQueryHandler<ObterSessaoQuery, SituacaoSessao>
{
    public async Task<Result<SituacaoSessao>> Handle(ObterSessaoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.SessaoId is not { } id
            || await sessoes.ObterSessaoAsync(id, ct).ConfigureAwait(false) is not { EncerradaEm: null } sessao
            || await acessos.ObterAsync(sessao.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa))
        {
            return Result<SituacaoSessao>.Success(SituacaoSessao.Nenhuma);
        }

        var empresa = await gestao.ObterEmpresaAsync(acesso.EmpresaId, ct).ConfigureAwait(false);
        var emailMascarado = sessao.EtapaPendente == EtapaLogin.CodigoEmail ? MascaraEmail.Aplicar(pessoa.Email) : null;
        return Result<SituacaoSessao>.Success(new SituacaoSessao(sessao.Concluida, sessao.EtapaPendente?.ToString(), pessoa.Nome, acesso.Usuario,
            empresa?.Codigo, emailMascarado));
    }
}
