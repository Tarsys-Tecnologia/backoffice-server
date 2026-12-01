using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Tarsys.Backoffice.Api.Http;

/// <summary>
/// Resposta dos health checks no formato de <c>contracts/health.openapi.yaml</c>: <c>status</c> sempre;
/// <c>verificacoes</c> (nome, status, duração) só fora de produção.
/// </summary>
public static class Saude
{
    public const string TagPronto = "pronto";

    public static HealthCheckOptions Opcoes(IHostEnvironment ambiente, Func<HealthCheckRegistration, bool> filtro)
    {
        ArgumentNullException.ThrowIfNull(ambiente);
        var detalhes = !ambiente.IsProduction();
        return new HealthCheckOptions
        {
            Predicate = filtro,
            ResponseWriter = (contexto, relatorio) =>
            {
                contexto.Response.ContentType = "application/json; charset=utf-8";
                object corpo = detalhes
                    ? new
                    {
                        status = relatorio.Status.ToString(),
                        verificacoes = relatorio.Entries.Select(e => new
                        {
                            nome = e.Key,
                            status = e.Value.Status.ToString(),
                            duracaoMs = Math.Round(e.Value.Duration.TotalMilliseconds, 1),
                        }),
                    }
                    : new { status = relatorio.Status.ToString() };
                return contexto.Response.WriteAsync(JsonSerializer.Serialize(corpo));
            },
        };
    }
}
