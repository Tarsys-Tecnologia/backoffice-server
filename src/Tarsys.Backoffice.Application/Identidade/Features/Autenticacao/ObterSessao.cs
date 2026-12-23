using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;

/// <summary>Quem está logado e qual etapa falta (spec FR-010; contrato autenticacao-api, <c>GET /sessao</c>).</summary>
public sealed record ObterSessaoQuery(Guid? SessaoId) : IQuery<SituacaoSessao>;

/// <remarks><see cref="TamanhoMinimoSenha"/>: o da empresa, com sessão (tela de troca de senha, fluxo 05).</remarks>
public sealed record SituacaoSessao(bool Autenticado, string? Etapa, string? Nome, string? Usuario, string? CodigoEmpresa, string? EmailMascarado,
    int? TamanhoMinimoSenha = null)
{
    public const int TamanhoMaximoSenha = 128;

    public static readonly SituacaoSessao Nenhuma = new(false, null, null, null, null, null);
}

public sealed class ObterSessaoHandler(ISessaoRepositorio sessoes, IAcessoRepositorio acessos, IGestaoConsulta gestao, IParametros parametros,
    TimeProvider relogio)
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

        // A sessão de login segue o mesmo ocioso e máximo do cargo (visão §7.5).
        var (ocioso, maximo) = await Oidc.ParametrosAuth.TemposAsync(parametros, acesso.Cargo, acesso.EmpresaId, null, ct).ConfigureAwait(false);
        if (!sessao.Ativa(relogio.GetUtcNow(), ocioso, maximo))
        {
            return Result<SituacaoSessao>.Success(SituacaoSessao.Nenhuma);
        }

        var empresa = await gestao.ObterEmpresaAsync(acesso.EmpresaId, ct).ConfigureAwait(false);
        var emailMascarado = sessao.EtapaPendente == EtapaLogin.CodigoEmail ? MascaraEmail.Aplicar(pessoa.Email) : null;
        var minimo = await parametros.ObterAsync<int>("auth.senha.tamanhoMinimo", acesso.EmpresaId, ct).ConfigureAwait(false);
        return Result<SituacaoSessao>.Success(new SituacaoSessao(sessao.Concluida, sessao.EtapaPendente?.ToString(), pessoa.Nome, acesso.Usuario,
            empresa?.Codigo, emailMascarado, minimo));
    }
}
