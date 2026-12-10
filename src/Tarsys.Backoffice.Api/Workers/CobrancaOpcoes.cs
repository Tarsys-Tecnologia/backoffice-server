using Tarsys.Backoffice.Application.Gestao.Cobranca;

namespace Tarsys.Backoffice.Api.Workers;

/// <summary>
/// Seção <c>Cobranca</c> (spec 008, research R8, R14, R17). O processo diário nasce desligado: nenhuma licença passa a ser
/// cobrada no deploy até alguém ligar <c>Cobranca__Ativa=true</c>.
/// </summary>
public sealed class CobrancaOpcoes
{
    public const string Secao = "Cobranca";

    public bool Ativa { get; set; }

    /// <summary>Intervalo do ciclo do worker, em minutos (padrão 60).</summary>
    public int IntervaloMinutos { get; set; } = 60;

    /// <summary>Link da área de faturas no conta-web, usado nos e-mails; vazio = e-mail sem link.</summary>
    public string? UrlFaturas { get; set; }

    public IReadOnlyList<string> Validar(bool ambienteLocal)
    {
        var problemas = new List<string>();
        if (IntervaloMinutos is < 1 or > 1440)
        {
            problemas.Add($"{Secao}:IntervaloMinutos precisa ficar entre 1 e 1440.");
        }

        if (!string.IsNullOrWhiteSpace(UrlFaturas)
            && (!Uri.TryCreate(UrlFaturas, UriKind.Absolute, out var url) || (!ambienteLocal && url.Scheme != Uri.UriSchemeHttps)))
        {
            problemas.Add($"{Secao}:UrlFaturas precisa ser uma URL https absoluta.");
        }

        return problemas;
    }
}

/// <summary>Link das faturas lido da configuração.</summary>
public sealed class EnderecosCobranca(string? urlFaturas) : IEnderecosCobranca
{
    public string? UrlFaturas { get; } = string.IsNullOrWhiteSpace(urlFaturas) ? null : urlFaturas;
}
