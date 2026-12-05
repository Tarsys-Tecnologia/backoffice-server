using Microsoft.OpenApi;
using Scalar.AspNetCore;
using Tarsys.Backoffice.Api.Seguranca;

namespace Tarsys.Backoffice.Api.Http;

/// <summary>
/// OpenAPI nativo (<c>/openapi/v1.json</c>) e a tela do Scalar (<c>/scalar/v1</c>), os dois só fora de produção
/// (FR-027 da 001). O documento declara a chave do staff (<c>X-Chave-Staff</c>) para a tela oferecer o campo.
/// </summary>
public static class DocumentacaoApi
{
    public const string EsquemaChaveStaff = "ChaveStaff";

    public static IServiceCollection AddDocumentacaoApi(this IServiceCollection services) =>
        services.AddOpenApi(opcoes => opcoes.AddDocumentTransformer((documento, _, _) =>
        {
            documento.Components ??= new OpenApiComponents();
            documento.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            documento.Components.SecuritySchemes[EsquemaChaveStaff] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Name = AcessoStaff.Cabecalho,
                Description = "Chave provisória do staff (Staff__ChaveProvisoria). Não vale em Production.",
            };
            return Task.CompletedTask;
        }));

    public static void MapDocumentacaoApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.Environment.IsProduction())
        {
            return;
        }

        app.MapOpenApi();
        app.MapScalarApiReference(opcoes => opcoes
            .WithTitle("Tarsys Backoffice API")
            .AddPreferredSecuritySchemes(EsquemaChaveStaff));
    }
}
