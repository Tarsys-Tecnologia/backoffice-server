using Tarsys.Backoffice.Application.Identidade;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Links do front de login mandados por e-mail (<c>Login:UrlAtivar</c>, <c>Login:UrlRedefinirSenha</c>). O token vai na
/// URL da página do front; o front o manda no corpo das chamadas à API, nunca no caminho (spec FR-012).
/// </summary>
public sealed class EnderecosLogin(IConfiguration configuracao) : IEnderecosLogin
{
    public string Ativar(string token) => Montar("Login:UrlAtivar", token);

    public string RedefinirSenha(string token) => Montar("Login:UrlRedefinirSenha", token);

    private string Montar(string chave, string token)
    {
        var baseUrl = configuracao[chave] ?? throw new InvalidOperationException($"Defina {chave}.");
        return $"{baseUrl}?token={Uri.EscapeDataString(token)}";
    }
}
