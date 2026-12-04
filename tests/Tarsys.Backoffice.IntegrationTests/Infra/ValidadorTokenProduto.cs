using System.Globalization;
using System.Text.Json.Nodes;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>
/// Validador de referência do produto (spec 004, research R13, visão §7.5): confere o JWT pelo JWKS do Backoffice e
/// recusa o token do acesso que tem <c>iat &lt; revogadoEm</c>, comparando em segundos inteiros. O mapa
/// <c>acessoId → revogadoEm</c> vem dos <c>AcessoRevogado</c> recebidos, como o CRM faz.
/// </summary>
public sealed class ValidadorTokenProduto(ClienteOidc oidc, string audiencia)
{
    private readonly Dictionary<string, DateTimeOffset> _revogados = new(StringComparer.Ordinal);

    /// <summary>Guarda o <c>revogadoEm</c> do evento; fica o maior, se o mesmo acesso for revogado de novo.</summary>
    public void Registrar(WebhookRecebido evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        var corpo = JsonNode.Parse(evento.Corpo)!;
        if (corpo["eventType"]?.GetValue<string>() != "AcessoRevogado")
        {
            return;
        }

        var acesso = corpo["acessoId"]!.GetValue<string>();
        var revogadoEm = DateTimeOffset.ParseExact(corpo["revogadoEm"]!.GetValue<string>(), "yyyy-MM-dd'T'HH:mm:ss'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        if (!_revogados.TryGetValue(acesso, out var atual) || revogadoEm > atual)
        {
            _revogados[acesso] = revogadoEm;
        }
    }

    /// <summary>Aceita se o token é válido (assinatura, emissor, audiência, validade) e não é anterior à revogação.</summary>
    public async Task<bool> AceitaAsync(string accessToken)
    {
        var validacao = await oidc.ValidarComJwksAsync(accessToken, audiencia);
        if (!validacao.IsValid)
        {
            return false;
        }

        var sub = validacao.Claims["sub"].ToString()!;
        var iat = DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(validacao.Claims["iat"], CultureInfo.InvariantCulture));
        return !_revogados.TryGetValue(sub, out var revogadoEm) || iat >= revogadoEm;
    }
}
