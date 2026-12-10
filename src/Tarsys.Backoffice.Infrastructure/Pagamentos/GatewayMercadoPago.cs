using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Infrastructure.Pagamentos;

/// <summary>Usuário de teste do Mercado Pago como pagador (só na homologação, research R6).</summary>
public sealed class PagadorTesteOpcoes
{
    public string? Email { get; set; }
}

/// <summary>
/// Seção <c>MercadoPago</c> (spec 008, research R15). O token e a assinatura secreta vêm só de variável de ambiente
/// (<c>MercadoPago__AccessToken</c>, <c>MercadoPago__SegredoAviso</c>) e nunca vão para o log.
/// </summary>
public sealed class MercadoPagoOpcoes
{
    public const string Secao = "MercadoPago";

    public string? AccessToken { get; set; }

    public string? SegredoAviso { get; set; }

    /// <summary>URL pública do aviso, registrada no painel do Mercado Pago.</summary>
    public string? UrlAviso { get; set; }

    public string UrlApi { get; set; } = "https://api.mercadopago.com/";

    public PagadorTesteOpcoes PagadorTeste { get; set; } = new();

    /// <summary>Problemas que impedem a subida: URLs que não são <c>https</c> fora de Development e Testes.</summary>
    public IReadOnlyList<string> Validar(bool ambienteLocal)
    {
        var problemas = new List<string>();
        if (!Uri.TryCreate(UrlApi, UriKind.Absolute, out var api) || (!ambienteLocal && api.Scheme != Uri.UriSchemeHttps))
        {
            problemas.Add($"{Secao}:UrlApi precisa ser uma URL https absoluta.");
        }

        if (!string.IsNullOrWhiteSpace(UrlAviso)
            && (!Uri.TryCreate(UrlAviso, UriKind.Absolute, out var aviso) || (!ambienteLocal && aviso.Scheme != Uri.UriSchemeHttps)))
        {
            problemas.Add($"{Secao}:UrlAviso precisa ser uma URL https absoluta.");
        }

        return problemas;
    }
}

/// <summary>
/// Adaptador da API de Orders do Mercado Pago com Pix (spec 008, research R6), por HTTP e sem SDK (Art. IX). Campos
/// conferidos com o guia do plugin oficial do Mercado Pago (atualizado em 2026-06-22) e com a integração do NexusBot:
/// <c>POST /v1/orders</c>, <c>GET /v1/orders/{id}</c> e <c>POST /v1/orders/{id}/cancel</c>.
/// </summary>
public sealed partial class GatewayMercadoPago(HttpClient http, IOptions<MercadoPagoOpcoes> opcoes, TimeProvider relogio,
    ILogger<GatewayMercadoPago> logger) : IGatewayPagamento
{
    public const string NomeProvedor = "MercadoPago";

    /// <summary>Limites de validade do Pix aceitos pela API de Orders.</summary>
    public static readonly TimeSpan ValidadeMinima = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan ValidadeMaxima = TimeSpan.FromDays(30);

    public string Provedor => NomeProvedor;

    public async Task<Result<CobrancaCriada>> CriarCobrancaPixAsync(PedidoCobranca pedido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var validade = TimeSpan.FromMinutes(Math.Floor(Math.Clamp(pedido.Validade.TotalMinutes, ValidadeMinima.TotalMinutes,
            ValidadeMaxima.TotalMinutes)));
        var valor = (pedido.Valor / 100m).ToString("0.00", CultureInfo.InvariantCulture);
        var pagador = new JsonObject
        {
            ["email"] = string.IsNullOrWhiteSpace(opcoes.Value.PagadorTeste.Email) ? pedido.EmailPagador : opcoes.Value.PagadorTeste.Email,
        };
        if (pedido.Documento is { Length: 11 or 14 } documento)
        {
            pagador["identification"] = new JsonObject { ["type"] = documento.Length == 11 ? "CPF" : "CNPJ", ["number"] = documento };
        }

        var corpo = new JsonObject
        {
            ["type"] = "online",
            ["processing_mode"] = "automatic",
            ["external_reference"] = pedido.FaturaId.ToString(),
            ["total_amount"] = valor,
            ["description"] = pedido.Descricao,
            ["payer"] = pagador,
            ["transactions"] = new JsonObject
            {
                ["payments"] = new JsonArray(new JsonObject
                {
                    ["amount"] = valor,
                    ["payment_method"] = new JsonObject { ["id"] = "pix", ["type"] = "bank_transfer" },
                    ["expiration_time"] = DuracaoIso(validade),
                }),
            },
        };

        var agora = relogio.GetUtcNow();
        using var resposta = await EnviarAsync(HttpMethod.Post, "v1/orders", corpo, pedido.CobrancaId.ToString(), ct).ConfigureAwait(false);
        if (resposta is null)
        {
            return ErrosGateway.Indisponivel();
        }

        if (!resposta.IsSuccessStatusCode)
        {
            LogRecusa(logger, "criar", (int)resposta.StatusCode);
            return ErrosGateway.Indisponivel();
        }

        using var json = await LerAsync(resposta, ct).ConfigureAwait(false);
        var raiz = json?.RootElement;
        var id = raiz is { } r ? Texto(r, "id") : null;
        var metodo = raiz is { } r2 ? Caminho(r2, "transactions", "payments", 0, "payment_method") : null;
        var codigo = metodo is { } m ? Texto(m, "qr_code") : null;
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(codigo))
        {
            LogRespostaIncompleta(logger);
            return ErrosGateway.Indisponivel();
        }

        return Result<CobrancaCriada>.Success(new CobrancaCriada(id, codigo, metodo is { } m2 ? Texto(m2, "qr_code_base64") : null,
            agora + validade));
    }

    public async Task<Result<SituacaoCobrancaGateway?>> ConsultarAsync(string idExterno, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idExterno);
        using var resposta = await EnviarAsync(HttpMethod.Get, $"v1/orders/{Uri.EscapeDataString(idExterno)}", null, null, ct)
            .ConfigureAwait(false);
        if (resposta is null)
        {
            return ErrosGateway.Indisponivel();
        }

        if (resposta.StatusCode == HttpStatusCode.NotFound)
        {
            return Result<SituacaoCobrancaGateway?>.Success(null);
        }

        if (!resposta.IsSuccessStatusCode)
        {
            LogRecusa(logger, "consultar", (int)resposta.StatusCode);
            return ErrosGateway.Indisponivel();
        }

        using var json = await LerAsync(resposta, ct).ConfigureAwait(false);
        if (json is null)
        {
            return ErrosGateway.Indisponivel();
        }

        var raiz = json.RootElement;
        var status = Texto(raiz, "status");
        var detalhe = Texto(raiz, "status_detail");
        var estado = (status, detalhe) switch
        {
            ("processed", "accredited") => EstadoCobrancaGateway.Paga,
            ("expired", _) => EstadoCobrancaGateway.Expirada,
            ("canceled" or "cancelled" or "failed" or "refunded", _) => EstadoCobrancaGateway.Cancelada,
            _ => EstadoCobrancaGateway.Pendente,
        };
        long? pago = estado == EstadoCobrancaGateway.Paga ? Centavos(Texto(raiz, "total_paid_amount") ?? Texto(raiz, "total_amount")) : null;
        DateTimeOffset? pagaEm = estado == EstadoCobrancaGateway.Paga
            ? DateTimeOffset.TryParse(Texto(raiz, "last_updated_date"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var data)
                ? data.ToUniversalTime()
                : relogio.GetUtcNow()
            : null;
        return Result<SituacaoCobrancaGateway?>.Success(
            new SituacaoCobrancaGateway(Texto(raiz, "id") ?? idExterno, Texto(raiz, "external_reference"), estado, pago, pagaEm));
    }

    public async Task CancelarAsync(string idExterno, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idExterno);
        using var resposta = await EnviarAsync(HttpMethod.Post, $"v1/orders/{Uri.EscapeDataString(idExterno)}/cancel", null,
            $"cancelar-{idExterno}", ct).ConfigureAwait(false);
        if (resposta is { IsSuccessStatusCode: false })
        {
            LogRecusa(logger, "cancelar", (int)resposta.StatusCode);
        }
    }

    public bool AvisoAutentico(AvisoRecebido aviso, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        return AvisoMercadoPago.Autentico(aviso.Assinatura, aviso.IdRequisicao, aviso.IdDado, opcoes.Value.SegredoAviso, agora);
    }

    /// <summary>Validade em duração ISO 8601 (ex.: <c>P3DT4H</c>), em minutos inteiros.</summary>
    public static string DuracaoIso(TimeSpan validade)
    {
        var texto = new StringBuilder("P");
        if (validade.Days > 0)
        {
            texto.Append(CultureInfo.InvariantCulture, $"{validade.Days}D");
        }

        if (validade.Hours > 0 || validade.Minutes > 0)
        {
            texto.Append('T');
            if (validade.Hours > 0)
            {
                texto.Append(CultureInfo.InvariantCulture, $"{validade.Hours}H");
            }

            if (validade.Minutes > 0)
            {
                texto.Append(CultureInfo.InvariantCulture, $"{validade.Minutes}M");
            }
        }

        return texto.ToString();
    }

    /// <summary>Nulo quando não houve resposta (sem token, rede ou timeout); o motivo vai para o log, nunca o token.</summary>
    private async Task<HttpResponseMessage?> EnviarAsync(HttpMethod metodo, string caminho, JsonNode? corpo, string? idempotencia,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opcoes.Value.AccessToken))
        {
            LogSemToken(logger);
            return null;
        }

        using var pedido = new HttpRequestMessage(metodo, caminho);
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opcoes.Value.AccessToken);
        if (idempotencia is not null)
        {
            pedido.Headers.Add("X-Idempotency-Key", idempotencia);
        }

        if (corpo is not null)
        {
            pedido.Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json");
        }

        try
        {
            return await http.SendAsync(pedido, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogFalhaRede(logger, metodo.Method, ex.GetType().Name);
            return null;
        }
    }

    private static async Task<JsonDocument?> LerAsync(HttpResponseMessage resposta, CancellationToken ct)
    {
        try
        {
            return await JsonDocument.ParseAsync(await resposta.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct)
                .ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Texto(JsonElement elemento, string propriedade) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propriedade, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()
            : null;

    private static JsonElement? Caminho(JsonElement raiz, string a, string b, int indice, string c) =>
        raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty(a, out var pa) && pa.ValueKind == JsonValueKind.Object
        && pa.TryGetProperty(b, out var pb) && pb.ValueKind == JsonValueKind.Array && pb.GetArrayLength() > indice
        && pb[indice].TryGetProperty(c, out var pc)
            ? pc
            : null;

    private static long? Centavos(string? valor) =>
        decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out var reais) ? (long)Math.Round(reais * 100m) : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago sem AccessToken configurado: cobrança Pix indisponível")]
    private static partial void LogSemToken(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago recusou ao {Operacao}: HTTP {Status}")]
    private static partial void LogRecusa(ILogger logger, string operacao, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago sem resposta ({Metodo}): {Erro}")]
    private static partial void LogFalhaRede(ILogger logger, string metodo, string erro);

    [LoggerMessage(Level = LogLevel.Error, Message = "Mercado Pago criou a order sem id ou sem código Pix")]
    private static partial void LogRespostaIncompleta(ILogger logger);
}
