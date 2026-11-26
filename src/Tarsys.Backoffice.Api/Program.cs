using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Formatting.Compact;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Middlewares;
using Tarsys.Backoffice.Application;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

var builder = WebApplication.CreateBuilder(args);

// Logs estruturados em JSON no console (research R10). Nunca corpo de request, senha, código, token ou segredo.
builder.Services.AddSerilog((services, configuracao) => configuracao
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(new CompactJsonFormatter()));

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(opcoes => opcoes.InvalidModelStateResponseFactory = contexto =>
    {
        var campos = contexto.ModelState
            .Where(e => e.Value?.Errors.Count > 0)
            .ToDictionary(
                e => string.IsNullOrEmpty(e.Key) ? e.Key : char.ToLowerInvariant(e.Key[0]) + e.Key[1..],
                e => e.Value!.Errors.Select(x => string.IsNullOrEmpty(x.ErrorMessage) ? "Valor inválido." : x.ErrorMessage).ToArray());
        var problema = Problemas.Criar(contexto.HttpContext, Error.Validacao(campos));
        return new ObjectResult(problema) { StatusCode = problema.Status, ContentTypes = { "application/problem+json" } };
    });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ExcecaoGlobal>();

var connectionString = builder.Configuration.GetConnectionString("Backoffice")
    ?? throw new InvalidOperationException("Defina ConnectionStrings:Backoffice (User Secrets em desenvolvimento).");
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICorrelacao, CorrelacaoDoRequest>();
builder.Services.AddApplication();
builder.Services.AddInfraestrutura(connectionString);

var app = builder.Build();

app.UseMiddleware<CorrelacaoMiddleware>();
app.UseExceptionHandler();
app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testes"))
{
    await AplicarMigracoesAsync(app).ConfigureAwait(false);
}

app.MapControllers();

await app.RunAsync().ConfigureAwait(false);

static async Task AplicarMigracoesAsync(WebApplication app)
{
    await using var escopo = app.Services.CreateAsyncScope();
    var servicos = escopo.ServiceProvider;
    await servicos.GetRequiredService<ComumDbContext>().Database.MigrateAsync().ConfigureAwait(false);
    await servicos.GetRequiredService<GestaoDbContext>().Database.MigrateAsync().ConfigureAwait(false);
    await servicos.GetRequiredService<IdentidadeDbContext>().Database.MigrateAsync().ConfigureAwait(false);
}

/// <summary>Ponto de entrada; <c>partial</c> para a <c>WebApplicationFactory</c> dos testes.</summary>
public partial class Program;
