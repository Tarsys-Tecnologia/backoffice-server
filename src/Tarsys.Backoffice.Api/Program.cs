using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Compact;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Middlewares;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Api.Seguranca.Oidc;
using Tarsys.Backoffice.Api.Workers;
using Tarsys.Backoffice.Application;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure;
using Tarsys.Backoffice.Infrastructure.Email;
using Tarsys.Backoffice.Infrastructure.Outbox;
using Tarsys.Backoffice.Infrastructure.Pagamentos;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.Infrastructure.Persistence.Identidade;
using Tarsys.Backoffice.Infrastructure.Seguranca;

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

// Saúde (FR-022, contracts/health.openapi.yaml): /health sem dependências; /health/ready com o banco.
builder.Services.AddHealthChecks().AddDbContextCheck<ComumDbContext>("banco", tags: [Saude.TagPronto]);

// OpenAPI nativo e tela do Scalar, servidos só fora de produção (FR-027, research R12).
builder.Services.AddDocumentacaoApi();
builder.Services.AddExceptionHandler<ExcecaoGlobal>();

var connectionString = builder.Configuration.GetConnectionString("Backoffice")
    ?? throw new InvalidOperationException("Defina ConnectionStrings:Backoffice (User Secrets em desenvolvimento).");
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICorrelacao, CorrelacaoDoRequest>();
// Acesso do staff (spec 002, research R7/R8): chave provisória até a 003; política Staff exige o cargo.
builder.Services.Configure<StaffOpcoes>(builder.Configuration.GetSection("Staff"));
builder.Services.Configure<CorsOpcoes>(builder.Configuration.GetSection("Cors"));
// CORS (research R10 da 002 e FR-022 da 003): API pelas origens de Cors:Origens; /connect/token pelas origens dos clientes OIDC.
builder.Services.AddCors();
builder.Services.AddSingleton<Microsoft.AspNetCore.Cors.Infrastructure.ICorsPolicyProvider, PoliticaCors>();
builder.Services.AddAuthentication(AcessoStaff.Esquema)
    .AddScheme<AuthenticationSchemeOptions, ChaveStaffHandler>(AcessoStaff.Esquema, _ => { })
    .AddSessaoLogin(builder.Environment);
builder.Services.AddAuthentication()
    .AddPolicyScheme(AcessoStaff.EsquemaComposto, AcessoStaff.EsquemaComposto, o => o.ForwardDefaultSelector = contexto =>
        contexto.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? OpenIddict.Validation.AspNetCore.OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme
            : AcessoStaff.Esquema);
// Staff (spec 003, research R10): token do Backoffice do cliente backoffice-web com cargo StaffTarsys, ou a chave fora de Production.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AcessoStaff.Politica, p => p.AddAuthenticationSchemes(AcessoStaff.EsquemaComposto).RequireAssertion(c =>
        c.User.HasClaim(AcessoStaff.ClaimCargo, AcessoStaff.CargoStaff)
        && (c.User.Identities.Any(i => i.AuthenticationType == AcessoStaff.Esquema)
            || (c.User.HasClaim("aud", AcessoStaff.AudienciaBackoffice) && c.User.HasClaim("client_id", AcessoStaff.ClienteStaff)))))
    // Serviço do produto lendo a configuração (spec 004, research R4).
    .AddServicoConfiguracao()
    // Área "Minha empresa": Administrador e Gerente pelo conta-web (spec 005, research R2).
    .AddMinhaEmpresa();
builder.Services.AddScoped<IUsuarioAtual, UsuarioDoRequest>();

builder.Services.AddApplication();
builder.Services.AddInfraestrutura(connectionString);

// Outbox: destinos e segredos por configuração/secret de ambiente (FR-013); worker e limpeza em segundo plano.
builder.Services.Configure<OutboxOpcoes>(builder.Configuration.GetSection("Outbox"));
builder.Services.AddHttpClient<EntregadorWebhook>(http => http.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHostedService<OutboxWorker>();

// E-mail (FR-014 a FR-016a): SMTP por configuração; conteúdo da fila cifrado com Data Protection, chaves fora da imagem.
builder.Services.Configure<EmailOpcoes>(builder.Configuration.GetSection("Email"));
builder.Services.AddDataProtectionNoBanco(builder.Configuration, builder.Environment, connectionString);
builder.Services.AddSingleton<ICifra, CifraDataProtection>();
builder.Services.AddHostedService<LimpezaOutboxWorker>();

// Login único (spec 003): servidor OIDC, hash de senha, segredos e senhas comuns.
builder.Services.AddServidorOidc(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<IHashSenha, HashSenhaIdentity>();
builder.Services.AddSingleton<IGeradorSegredo, GeradorSegredo>();
builder.Services.AddSingleton<ISenhasComuns>(SenhasComunsEmbutidas.Instancia);
builder.Services.AddSingleton<IClientesProduto, ClientesProdutoConfigurados>();
builder.Services.AddHostedService<CadastroClientesOidc>();
builder.Services.AddHostedService<LimpezaOidc>();
builder.Services.AddSingleton<IEnderecosLogin, EnderecosLogin>();

// Modo suporte (spec 006, research R3): rota de entrada de suporte de cada produto; configuração errada não sobe.
var rotasSuporte = EnderecosSuporte.Ler(builder.Configuration);
if (EnderecosSuporte.Validar(rotasSuporte, builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testes")) is { Count: > 0 } problemasSuporte)
{
    throw new InvalidOperationException(string.Join(" ", problemasSuporte));
}

builder.Services.AddSingleton<IEnderecosSuporte>(new EnderecosSuporte(rotasSuporte));

// Cobrança (spec 008, research R6, R8, R15): Mercado Pago por HTTP sem SDK; token e segredo só por variável de ambiente.
var ambienteLocal = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testes");
var mercadoPago = builder.Configuration.GetSection(MercadoPagoOpcoes.Secao).Get<MercadoPagoOpcoes>() ?? new MercadoPagoOpcoes();
var cobranca = builder.Configuration.GetSection(CobrancaOpcoes.Secao).Get<CobrancaOpcoes>() ?? new CobrancaOpcoes();
if (mercadoPago.Validar(ambienteLocal).Concat(cobranca.Validar(ambienteLocal)).ToList() is { Count: > 0 } problemasCobranca)
{
    throw new InvalidOperationException(string.Join(" ", problemasCobranca));
}

builder.Services.Configure<MercadoPagoOpcoes>(builder.Configuration.GetSection(MercadoPagoOpcoes.Secao));
builder.Services.Configure<CobrancaOpcoes>(builder.Configuration.GetSection(CobrancaOpcoes.Secao));
if (cobranca.Ativa)
{
    builder.Services.AddHostedService<CobrancaWorker>();
}

builder.Services.AddHttpClient<GatewayMercadoPago>(http =>
{
    http.BaseAddress = new Uri(mercadoPago.UrlApi);
    http.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddTransient<IGatewayPagamento>(sp => sp.GetRequiredService<GatewayMercadoPago>());
builder.Services.AddSingleton<IEnderecosCobranca>(new EnderecosCobranca(cobranca.UrlFaturas));
builder.Services.AddScoped<IOrigemRequest, OrigemDoRequest>();

// Segurança da tela (spec 003, FR-026, FR-028): limite por IP, IP real só de proxy confiável e hosts aceitos.
builder.Services.AddLimiteTentativas(builder.Configuration);
LimiteTentativas.ExigirHostsRestritos(builder.Configuration, builder.Environment);

// OpenTelemetry (research R10): traces de ASP.NET Core, HttpClient e Npgsql; métricas da outbox.
// Exporta por OTLP só se OTEL_EXPORTER_OTLP_ENDPOINT estiver configurado.
var otel = builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("tarsys-backoffice"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddNpgsql())
    .WithMetrics(m => m.AddMeter(MetricasOutbox.NomeMeter));
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    otel.UseOtlpExporter();
}

var app = builder.Build();

app.UseProxyConfiavel(app.Configuration);
app.UseMiddleware<CorrelacaoMiddleware>();
app.UseExceptionHandler();
app.UseSerilogRequestLogging();
app.UseCors(CorsOpcoes.Politica);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var aplicarMigracoes = app.Configuration.GetValue(
    "Banco:AplicarMigracoesAoIniciar", app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testes"));
if (aplicarMigracoes)
{
    await AplicarMigracoesAsync(app).ConfigureAwait(false);
}

// Comandos de linha (spec 003, research R9): rodam e saem sem subir o servidor.
if (Tarsys.Backoffice.Api.Comandos.Comandos.EhComando(args))
{
    Environment.ExitCode = await Tarsys.Backoffice.Api.Comandos.Comandos.ExecutarAsync(app.Services, args, Console.Out, CancellationToken.None)
        .ConfigureAwait(false);
    return;
}

app.MapHealthChecks("/health", Saude.Opcoes(app.Environment, _ => false));
app.MapHealthChecks("/health/ready", Saude.Opcoes(app.Environment, c => c.Tags.Contains(Saude.TagPronto)));
app.MapDocumentacaoApi();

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
