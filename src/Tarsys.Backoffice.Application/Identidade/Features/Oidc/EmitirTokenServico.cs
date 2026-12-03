using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Identidade.Features.Oidc;

/// <summary>
/// Token de serviço por client credentials (spec US8; contracts/oidc.md): o servidor do CRM ou do Bot com a própria
/// credencial. O OpenIddict já conferiu o segredo e o escopo pedido; aqui só se decide o que o token leva.
/// </summary>
public sealed record EmitirTokenServicoQuery(string ClienteId) : IQuery<DadosTokenServico>;

/// <param name="Audiencia">O <c>aud</c> do token.</param>
/// <param name="Escopos">Escopos que o cliente pode receber; sem escopo pedido, recebe todos.</param>
/// <param name="ValidadeAccessToken">Validade do access token (<c>auth.tokenAcesso.minutos</c> do sistema).</param>
public sealed record DadosTokenServico(string Audiencia, IReadOnlyList<string> Escopos, TimeSpan ValidadeAccessToken);

/// <summary>Clientes de serviço da 003 (sem empresa dona: credencial de produto).</summary>
public static class ClientesServico
{
    public const string CrmApi = "crm-api";
    public const string BotApi = "bot-api";
    public const string EscopoConfiguracao = "backoffice.configuracao";

    public static bool EhServico(string clienteId) => clienteId is CrmApi or BotApi;
}

public sealed class EmitirTokenServicoHandler(IParametros parametros) : IQueryHandler<EmitirTokenServicoQuery, DadosTokenServico>
{
    public async Task<Result<DadosTokenServico>> Handle(EmitirTokenServicoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!ClientesServico.EhServico(query.ClienteId))
        {
            return new Error(Error.Codigos.Proibido, "Este cliente não emite token de serviço.");
        }

        var minutos = await parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, null, ct).ConfigureAwait(false);
        return Result<DadosTokenServico>.Success(new DadosTokenServico("BACKOFFICE", [ClientesServico.EscopoConfiguracao],
            TimeSpan.FromMinutes(minutos)));
    }
}
