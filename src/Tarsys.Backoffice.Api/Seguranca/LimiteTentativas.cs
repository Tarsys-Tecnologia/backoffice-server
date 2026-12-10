using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Tentativas por IP em cada janela (seção <c>LimiteTentativas</c>, research R8). É operação, não regra de negócio:
/// fica em configuração, com os valores do plano como padrão.
/// </summary>
public sealed class LimiteTentativasOpcoes
{
    public int Entrar { get; init; } = 10;
    public int Codigo { get; init; } = 10;
    public int CodigoReenviar { get; init; } = 5;
    public int EsqueciSenha { get; init; } = 5;

    /// <summary>Links do e-mail: consultar o convite, ativar e redefinir a senha.</summary>
    public int Links { get; init; } = 10;
    public int Token { get; init; } = 30;

    /// <summary>Avisos do gateway de pagamento (spec 008, research R7): rota anônima, limite próprio por IP.</summary>
    public int AvisoGateway { get; init; } = 120;
    public int JanelaSegundos { get; init; } = 60;
}

/// <summary>
/// Limite por IP na API de autenticação e no <c>/connect/token</c> (spec FR-026) e IP real atrás do proxy (FR-028).
/// O limite é global, por caminho, e roda antes da autenticação: o OpenIddict trata o <c>/connect/token</c> no
/// middleware de autenticação, antes de qualquer endpoint.
/// </summary>
public static class LimiteTentativas
{
    private static readonly (string Caminho, Func<LimiteTentativasOpcoes, int> Limite)[] _caminhos =
    [
        ("/api/v1/autenticacao/entrar", o => o.Entrar),
        ("/api/v1/autenticacao/codigo/reenviar", o => o.CodigoReenviar),
        ("/api/v1/autenticacao/codigo", o => o.Codigo),
        ("/api/v1/autenticacao/esqueci-senha", o => o.EsqueciSenha),
        ("/api/v1/autenticacao/convite", o => o.Links),
        ("/api/v1/autenticacao/ativar", o => o.Links),
        ("/api/v1/autenticacao/redefinir-senha", o => o.Links),
        ("/connect/token", o => o.Token),
        ("/api/v1/integracao/mercadopago/avisos", o => o.AvisoGateway),
    ];

    public static IServiceCollection AddLimiteTentativas(this IServiceCollection services, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var opcoes = configuracao.GetSection("LimiteTentativas").Get<LimiteTentativasOpcoes>() ?? new LimiteTentativasOpcoes();
        var janela = TimeSpan.FromSeconds(opcoes.JanelaSegundos);
        return services.AddRateLimiter(o =>
        {
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(contexto =>
            {
                var regra = HttpMethods.IsPost(contexto.Request.Method)
                    ? Array.Find(_caminhos, c => contexto.Request.Path.Equals(c.Caminho, StringComparison.OrdinalIgnoreCase))
                    : default;
                if (regra.Caminho is null)
                {
                    return RateLimitPartition.GetNoLimiter(string.Empty);
                }

                var ip = contexto.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
                return RateLimitPartition.GetSlidingWindowLimiter($"{regra.Caminho}|{ip}", _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = regra.Limite(opcoes),
                    Window = janela,
                    SegmentsPerWindow = 6,
                    QueueLimit = 0,
                });
            });
            o.OnRejected = async (contexto, ct) =>
            {
                var espera = contexto.Lease.TryGetMetadata(MetadataName.RetryAfter, out var tempo) && tempo > TimeSpan.Zero
                    ? tempo
                    : janela / 6;
                var http = contexto.HttpContext;
                http.Response.Headers.RetryAfter = Math.Ceiling(espera.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                var problema = Problemas.Criar(http, new Error(Error.Codigos.MuitasTentativas,
                    "Muitas tentativas seguidas. Espere um pouco e tente de novo."));
                http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await http.Response.WriteAsJsonAsync(problema, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json", ct)
                    .ConfigureAwait(false);
            };
        });
    }

    /// <summary>
    /// <c>X-Forwarded-For</c> e <c>X-Forwarded-Proto</c> só de <c>Proxy:RedesConfiaveis</c> (CIDR). Sem rede configurada,
    /// nenhum cabeçalho encaminhado é aceito: sem lista, o middleware confiaria em qualquer um.
    /// </summary>
    public static IApplicationBuilder UseProxyConfiavel(this IApplicationBuilder app, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var redes = configuracao.GetSection("Proxy:RedesConfiaveis").Get<string[]>() ?? [];
        if (redes.Length == 0)
        {
            return app;
        }

        var opcoes = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
        opcoes.KnownIPNetworks.Clear();
        opcoes.KnownProxies.Clear();
        foreach (var rede in redes)
        {
            opcoes.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(rede));
        }

        return app.UseForwardedHeaders(opcoes);
    }

    /// <summary>Production só sobe com os hosts aceitos definidos (FR-028): <c>AllowedHosts = *</c> aceitaria qualquer <c>Host</c>.</summary>
    public static void ExigirHostsRestritos(IConfiguration configuracao, IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(ambiente);
        var hosts = configuracao["AllowedHosts"];
        if (ambiente.IsProduction() && (string.IsNullOrWhiteSpace(hosts) || hosts.Split(';').Any(h => h.Trim() == "*")))
        {
            throw new InvalidOperationException("Em Production, defina AllowedHosts com os hosts da API (ex.: login.tarsys.com.br), sem '*'.");
        }
    }
}
