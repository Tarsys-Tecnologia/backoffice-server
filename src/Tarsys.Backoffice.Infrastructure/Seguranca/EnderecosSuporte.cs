using Microsoft.Extensions.Configuration;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.Infrastructure.Seguranca;

/// <summary>
/// Rota de entrada de suporte do front de cada produto (spec 006, Q5, research R3): seção <c>Suporte:UrlEntrada</c>, uma
/// chave por produto (<c>CRM</c>, <c>TARSYSBOT</c>), com o marcador <c>{id}</c> no lugar do id da sessão. O painel do staff
/// só abre esse link; quem chama o authorize é o front do produto (PKCE e <c>redirect_uri</c> são dele).
/// </summary>
public sealed class EnderecosSuporte(IReadOnlyDictionary<string, string> rotas) : IEnderecosSuporte
{
    public const string Secao = "Suporte:UrlEntrada";
    public const string Marcador = "{id}";

    public string? UrlEntrada(string produto, Guid sessaoId) =>
        rotas.TryGetValue(produto, out var rota) ? rota.Replace(Marcador, sessaoId.ToString(), StringComparison.Ordinal) : null;

    /// <summary>Rotas configuradas (sem as vazias).</summary>
    public static IReadOnlyDictionary<string, string> Ler(IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        return configuracao.GetSection(Secao).GetChildren()
            .Where(c => !string.IsNullOrWhiteSpace(c.Value))
            .ToDictionary(c => c.Key, c => c.Value!.Trim(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Problemas da configuração, para a aplicação não subir com rota errada: produto fora de CRM/TARSYSBOT, URL não
    /// absoluta, sem <c>{id}</c>, ou <c>http</c> fora de Development e Testes.
    /// </summary>
    public static IReadOnlyList<string> Validar(IReadOnlyDictionary<string, string> rotas, bool ambienteLocal)
    {
        ArgumentNullException.ThrowIfNull(rotas);
        var problemas = new List<string>();
        foreach (var (produto, rota) in rotas)
        {
            var chave = $"{Secao}:{produto}";
            if (!SessaoSuporte.Produtos.Contains(produto, StringComparer.Ordinal))
            {
                problemas.Add($"{chave}: o produto precisa ser CRM ou TARSYSBOT.");
            }
            else if (!rota.Contains(Marcador, StringComparison.Ordinal))
            {
                problemas.Add($"{chave}: a rota precisa ter o marcador {Marcador}.");
            }
            else if (!Uri.TryCreate(rota.Replace(Marcador, Guid.Empty.ToString(), StringComparison.Ordinal), UriKind.Absolute, out var uri)
                     || uri.Scheme is not ("http" or "https"))
            {
                problemas.Add($"{chave}: a rota precisa ser uma URL absoluta.");
            }
            else if (uri.Scheme != Uri.UriSchemeHttps && !ambienteLocal)
            {
                problemas.Add($"{chave}: use https fora de Development e Testes.");
            }
        }

        return problemas;
    }
}
