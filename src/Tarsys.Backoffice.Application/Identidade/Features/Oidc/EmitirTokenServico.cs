using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade.Features.Integracao;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Identidade.Features.Oidc;

/// <summary>
/// Token de serviço por client credentials (spec US8; contracts/oidc.md): o servidor do CRM ou do Bot com a própria
/// credencial, ou a credencial de integração de uma empresa (spec 009). O OpenIddict já conferiu o segredo e o escopo
/// pedido; aqui só se decide o que o token leva.
/// </summary>
public sealed record EmitirTokenServicoQuery(string ClienteId) : IQuery<DadosTokenServico>;

/// <param name="Audiencia">O <c>aud</c> do token.</param>
/// <param name="Escopos">Escopos que o cliente pode receber; sem escopo pedido, recebe todos.</param>
/// <param name="ValidadeAccessToken">Validade do access token (<c>auth.tokenAcesso.minutos</c> do sistema).</param>
/// <param name="EmpresaId">Empresa dona da credencial de integração (vira <c>tenant_id</c>); nulo nos clientes de configuração.</param>
public sealed record DadosTokenServico(string Audiencia, IReadOnlyList<string> Escopos, TimeSpan ValidadeAccessToken, Guid? EmpresaId = null);

/// <summary>Escopo dos clientes de serviço (confidenciais, com Produto na configuração; sem empresa dona).</summary>
public static class ClientesServico
{
    public const string EscopoConfiguracao = "backoffice.configuracao";

    /// <summary>Credencial de integração de empresa desativada: o controller responde <c>invalid_client</c> (spec 009).</summary>
    public const string EmpresaInativa = "Integracao.EmpresaInativa";

    /// <summary>Credencial de integração revogada que ainda existe no cadastro: o controller responde <c>invalid_client</c> (spec 009).</summary>
    public const string CredencialRevogada = "Integracao.CredencialRevogada";
}

public sealed class EmitirTokenServicoHandler(IParametros parametros, IClientesProduto clientes, ICatalogoProdutos catalogo,
    ICredenciaisIntegracaoRepositorio credenciais, IGestaoConsulta gestao) : IQueryHandler<EmitirTokenServicoQuery, DadosTokenServico>
{
    public async Task<Result<DadosTokenServico>> Handle(EmitirTokenServicoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await catalogo.DeClienteAsync(clientes.ProdutoDoServico(query.ClienteId), ct).ConfigureAwait(false))
        {
            return Result<DadosTokenServico>.Success(new DadosTokenServico("BACKOFFICE", [ClientesServico.EscopoConfiguracao], await ValidadeAsync(ct).ConfigureAwait(false)));
        }

        var existente = await credenciais.ObterPorClientIdAsync(query.ClienteId, ct).ConfigureAwait(false);
        if (existente is null)
        {
            return new Error(Error.Codigos.Proibido, "Este cliente não emite token de serviço.");
        }

        // Em geral o OpenIddict já apagou o cliente revogado; isto cobre o intervalo e mantém a recusa invalid_client.
        if (existente is not { Ativa: true } credencial)
        {
            return new Error(ClientesServico.CredencialRevogada, "A credencial de integração foi revogada.");
        }

        if (await gestao.ObterEmpresaAsync(credencial.EmpresaId, ct).ConfigureAwait(false) is not { Ativa: true })
        {
            return new Error(ClientesServico.EmpresaInativa, "A empresa da credencial está desativada.");
        }

        return Result<DadosTokenServico>.Success(new DadosTokenServico(credencial.Produto,
            [GeradorCredencial.Escopo(credencial.Produto)], await ValidadeAsync(ct).ConfigureAwait(false), credencial.EmpresaId));
    }

    private async Task<TimeSpan> ValidadeAsync(CancellationToken ct) =>
        TimeSpan.FromMinutes(await parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, null, ct).ConfigureAwait(false));
}
