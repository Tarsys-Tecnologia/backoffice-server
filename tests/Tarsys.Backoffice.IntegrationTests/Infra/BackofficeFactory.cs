using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Serilog.Core;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure;
using Tarsys.Backoffice.Infrastructure.Outbox;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Conexao;
using Testcontainers.PostgreSql;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>
/// API real (<see cref="WebApplicationFactory{TEntryPoint}"/>) contra um PostgreSQL 18 em container (Testcontainers).
/// Registra o command de exemplo e o <see cref="ExemploController"/>, que existem só nos testes (research R14).
/// </summary>
public sealed class BackofficeFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18")
        .WithDatabase("tarsys_backoffice")
        .Build();

    public string ConnectionString => _postgres.GetConnectionString();

    public CapturaDeLogs Logs { get; } = new();

    /// <summary>Chave provisória do staff usada nos testes (32+ caracteres).</summary>
    public const string OrigemFrontTeste = "https://front.teste";

    public const string EmissorTeste = "https://login.teste/";

    public const string UrlEntradaSuporteBot = "https://bot.teste/suporte?sessao={id}";

    public const string UrlFrontLogin = "https://login.teste/entrar";

    /// <summary>Link das faturas nos e-mails de cobrança (spec 008).</summary>
    public const string UrlFaturasTeste = "https://conta.teste/faturas";

    public const string ChaveStaffTeste = "chave-staff-de-teste-0123456789abcdef";

    public Mailpit Mailpit { get; } = new();

    public const string RemetenteTeste = "nao-responda@tarsys.test";

    public const string SenhaSmtpTeste = "senha-smtp-de-teste-nao-usar";

    public ReceptorWebhookFalso Receptor { get; } = new();

    /// <summary>Gateway de pagamento em memória (spec 008, T001).</summary>
    public GatewayPagamentoFalso Gateway { get; } = new();

    /// <summary>Destino de webhook configurado no worker que roda em segundo plano nos testes.</summary>
    public const string DestinoTeste = "TESTE";

    public const string SegredoTeste = "segredo-webhook-de-teste-nao-usar-em-producao";

    /// <summary>Destinos dos produtos (spec 004, research R1): host e segredo próprios, no mesmo receptor.</summary>
    public const string HostCrm = "crm.receptor.local";

    public const string HostBot = "bot.receptor.local";

    public const string SegredoCrmTeste = "segredo-webhook-crm-de-teste-nao-usar";

    public const string SegredoBotTeste = "segredo-webhook-bot-de-teste-nao-usar";

    /// <summary>Segredos dos clientes de serviço (US8) só para os testes.</summary>
    public const string SegredoCrmApiTeste = "segredo-crm-api-de-teste-nao-usar";

    public const string SegredoAgroApiTeste = "segredo-agro-api-de-teste-nao-usar";

    public const string SegredoBotApiTeste = "segredo-bot-api-de-teste-nao-usar";

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), Mailpit.IniciarAsync());
        await using var conexao = new NpgsqlConnection(ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(ExemploDbContext.SqlCriacao, conexao);
        await comando.ExecuteNonQueryAsync();
        _ = Server; // sobe a API e aplica as migrações
    }

    public new async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        await Mailpit.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testes");
        builder.UseSetting("ConnectionStrings:Backoffice", ConnectionString);
        builder.UseSetting("Outbox:IntervaloSegundos", "1");
        builder.UseSetting("Staff:ChaveProvisoria", ChaveStaffTeste);
        builder.UseSetting("Cors:Origens:0", OrigemFrontTeste);
        builder.UseSetting("Oidc:Emissor", EmissorTeste);
        builder.UseSetting("Login:UrlFront", UrlFrontLogin);
        builder.UseSetting("Login:UrlAtivar", "https://login.teste/ativar");
        builder.UseSetting("Login:UrlRedefinirSenha", "https://login.teste/redefinir-senha");
        builder.UseSetting("Oidc:Clientes:crm-web:Tipo", "publico");
        builder.UseSetting("Oidc:Clientes:crm-web:Produto", "CRM");
        builder.UseSetting("Oidc:Clientes:crm-web:RedirectUris:0", "https://crm.teste/callback");
        builder.UseSetting("Oidc:Clientes:crm-web:PostLogoutRedirectUris:0", "https://crm.teste/");
        builder.UseSetting("Oidc:Clientes:crm-web:Origens:0", "https://crm.teste");
        builder.UseSetting("Oidc:Clientes:crm-web:Escopos:0", "crm");
        builder.UseSetting("Oidc:Clientes:bot-web:Tipo", "publico");
        builder.UseSetting("Oidc:Clientes:bot-web:Produto", "TARSYSBOT");
        builder.UseSetting("Oidc:Clientes:bot-web:RedirectUris:0", "https://bot.teste/callback");
        builder.UseSetting("Oidc:Clientes:bot-web:PostLogoutRedirectUris:0", "https://bot.teste/");
        builder.UseSetting("Oidc:Clientes:bot-web:Origens:0", "https://bot.teste");
        builder.UseSetting("Oidc:Clientes:bot-web:Escopos:0", "bot");
        builder.UseSetting("Oidc:Clientes:backoffice-web:Tipo", "publico");
        builder.UseSetting("Oidc:Clientes:backoffice-web:RedirectUris:0", "https://painel.teste/callback");
        builder.UseSetting("Oidc:Clientes:backoffice-web:PostLogoutRedirectUris:0", "https://painel.teste/");
        builder.UseSetting("Oidc:Clientes:backoffice-web:Origens:0", "https://painel.teste");
        builder.UseSetting("Oidc:Clientes:backoffice-web:Escopos:0", "backoffice");
        builder.UseSetting("Oidc:Clientes:conta-web:Tipo", "publico");
        builder.UseSetting("Oidc:Clientes:conta-web:RedirectUris:0", "https://conta.teste/callback");
        builder.UseSetting("Oidc:Clientes:conta-web:PostLogoutRedirectUris:0", "https://conta.teste/");
        builder.UseSetting("Oidc:Clientes:conta-web:Origens:0", "https://conta.teste");
        builder.UseSetting("Oidc:Clientes:conta-web:Escopos:0", "backoffice.acessos");
        builder.UseSetting("Oidc:Clientes:conta-web:Escopos:1", "backoffice.financeiro");
        // Spec 008 (research R5, R17): worker da cobrança desligado; o teste roda cada etapa do processo diário à mão.
        builder.UseSetting("Cobranca:Ativa", "false");
        builder.UseSetting("Cobranca:UrlFaturas", UrlFaturasTeste);
        // Spec 006 (research R3): rota de entrada de suporte só do Bot; o CRM fica sem, para o caso urlEntrada = null.
        builder.UseSetting("Suporte:UrlEntrada:TARSYSBOT", UrlEntradaSuporteBot);
        builder.UseSetting("Oidc:Clientes:crm-api:Tipo", "confidencial");
        builder.UseSetting("Oidc:Clientes:crm-api:Produto", "CRM");
        builder.UseSetting("Oidc:Clientes:crm-api:Segredo", SegredoCrmApiTeste);
        builder.UseSetting("Oidc:Clientes:crm-api:Escopos:0", "backoffice.configuracao");
        builder.UseSetting("Oidc:Clientes:bot-api:Tipo", "confidencial");
        builder.UseSetting("Oidc:Clientes:bot-api:Produto", "TARSYSBOT");
        builder.UseSetting("Oidc:Clientes:bot-api:Segredo", SegredoBotApiTeste);
        builder.UseSetting("Oidc:Clientes:bot-api:Escopos:0", "backoffice.configuracao");
        // Produto AGRO só existe nos testes que o criam no catálogo (Task 8); aqui só a configuração dos clientes.
        builder.UseSetting("Oidc:Clientes:agro-web:Tipo", "publico");
        builder.UseSetting("Oidc:Clientes:agro-web:Produto", "AGRO");
        builder.UseSetting("Oidc:Clientes:agro-web:RedirectUris:0", "https://agro.teste/callback");
        builder.UseSetting("Oidc:Clientes:agro-web:PostLogoutRedirectUris:0", "https://agro.teste/");
        builder.UseSetting("Oidc:Clientes:agro-web:Origens:0", "https://agro.teste");
        builder.UseSetting("Oidc:Clientes:agro-web:Escopos:0", "agro");
        builder.UseSetting("Oidc:Clientes:agro-api:Tipo", "confidencial");
        builder.UseSetting("Oidc:Clientes:agro-api:Produto", "AGRO");
        builder.UseSetting("Oidc:Clientes:agro-api:Segredo", SegredoAgroApiTeste);
        builder.UseSetting("Oidc:Clientes:agro-api:Escopos:0", "backoffice.configuracao");
        builder.UseSetting("Email:Smtp:Host", Mailpit.Host);
        builder.UseSetting("Email:Smtp:Porta", Mailpit.PortaSmtp.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Email:Smtp:Seguranca", "Nenhuma");
        builder.UseSetting("Email:Smtp:Usuario", "teste");
        builder.UseSetting("Email:Smtp:Senha", SenhaSmtpTeste);
        builder.UseSetting("Email:Remetente:Email", RemetenteTeste);
        builder.UseSetting("Email:Remetente:Nome", "Tarsys (teste)");
        builder.UseSetting($"Outbox:Destinos:{DestinoTeste}:Url", "https://receptor-teste.local/webhooks");
        builder.UseSetting($"Outbox:Destinos:{DestinoTeste}:Segredo", SegredoTeste);
        builder.UseSetting("Outbox:Destinos:CRM:Url", $"https://{HostCrm}/webhooks/backoffice");
        builder.UseSetting("Outbox:Destinos:CRM:Segredo", SegredoCrmTeste);
        builder.UseSetting("Outbox:Destinos:TARSYSBOT:Url", $"https://{HostBot}/webhooks/backoffice");
        builder.UseSetting("Outbox:Destinos:TARSYSBOT:Segredo", SegredoBotTeste);
        // Todos os testes saem do mesmo "IP": o limite por IP (FR-026) fica alto aqui e é testado com limites baixos à parte.
        foreach (var limite in new[] { "Entrar", "Codigo", "CodigoReenviar", "EsqueciSenha", "Links", "Token", "AvisoGateway" })
        {
            builder.UseSetting($"LimiteTentativas:{limite}", "100000");
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<Microsoft.AspNetCore.Hosting.IStartupFilter, IpDaConexaoDeTeste>();
            services.AddSingleton<ILogEventSink>(Logs);
            services.AddHttpClient<EntregadorWebhook>().ConfigurePrimaryHttpMessageHandler(() => Receptor);
            services.AddSingleton<Tarsys.Backoffice.Application.Gestao.Cobranca.IGatewayPagamento>(Gateway);
            services.AdicionarContexto<ExemploDbContext>(ExemploDbContext.Esquema);
            services.AddScoped<ContextoDeModulo>(sp => sp.GetRequiredService<ExemploDbContext>());
            services.AddScoped<ICommandHandler<CriarExemploCommand, Guid>, CriarExemploHandler>();
            services.AddScoped<ICommandHandler<FalharExemploCommand, Guid>, FalharExemploHandler>();
            services.AddScoped<IQueryHandler<ObterExemploQuery, ExemploResponse>, ObterExemploHandler>();
            services.AddScoped<IValidator<CriarExemploCommand>, CriarExemploValidator>();
            services.AddScoped<ICommandHandler<CriarUnicoCommand, Guid>, CriarUnicoHandler>();
            services.AddScoped<IQueryHandler<QuemSouEuQuery, string>, QuemSouEuHandler>();
            services.AddSingleton(new TraducaoUnicidade.Registro(ExemploDbContext.IndiceUnico,
                new Tarsys.Backoffice.Domain.Abstractions.Error(Tarsys.Backoffice.Domain.Abstractions.Error.Codigos.Conflito, "Código já usado.")));
            services.AddControllers().AddApplicationPart(typeof(ExemploController).Assembly);
        });
    }

    private static readonly Lazy<(string Assinatura, string Criptografia, string DataProtection)> _certificadosProducao = new(() =>
        (Oidc.DescobertaTests.Certificado("assinatura").Pfx, Oidc.DescobertaTests.Certificado("criptografia").Pfx,
         Oidc.DescobertaTests.Certificado("data-protection").Pfx));

    /// <summary>Ambiente Production nos testes: sem migrações na subida, com os certificados e os hosts que Production exige (spec 003).</summary>
    public static void ComoProducao(IWebHostBuilder builder) => ComoAmbienteProtegido(builder, "Production");

    /// <summary>Ambiente Staging (homologação) nos testes, com os certificados que ele exige (spec 003, FR-011a).</summary>
    public static void ComoStaging(IWebHostBuilder builder) => ComoAmbienteProtegido(builder, "Staging");

    private static void ComoAmbienteProtegido(IWebHostBuilder builder, string ambiente)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var (assinatura, criptografia, dataProtection) = _certificadosProducao.Value;
        builder.UseEnvironment(ambiente);
        builder.UseSetting("Banco:AplicarMigracoesAoIniciar", "false");
        builder.UseSetting("AllowedHosts", "localhost");
        builder.UseSetting("Oidc:Certificados:Assinatura:0:Pfx", assinatura);
        builder.UseSetting("Oidc:Certificados:Assinatura:0:Senha", "senha-teste");
        builder.UseSetting("Oidc:Certificados:Criptografia:0:Pfx", criptografia);
        builder.UseSetting("Oidc:Certificados:Criptografia:0:Senha", "senha-teste");
        builder.UseSetting("DataProtection:Certificado:Pfx", dataProtection);
        builder.UseSetting("DataProtection:Certificado:Senha", "senha-teste");
    }

    /// <summary>
    /// T002 (spec 007): plano do catálogo com todos os módulos do produto e sem limites, criado uma vez por produto e código
    /// (idempotente) e reaproveitado pelos preparos que registram licença. Devolve o código.
    /// </summary>
    public async Task<string> PlanoPadraoAsync(string produto, string codigo = "TESTE")
    {
        await using var conexao = new NpgsqlConnection(ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("""
            insert into gestao."Plano" ("Id", "Produto", "Codigo", "Nome", "Situacao", "Limites", "CriadoEm", "AlteradoEm")
            values (gen_random_uuid(), @produto, @codigo, @codigo, 'Ativo', '{}'::jsonb, now(), now())
            on conflict ("Produto", "Codigo") do nothing;
            insert into gestao."PlanoModulo" ("PlanoId", "Modulo")
            select p."Id", m."Codigo" from gestao."Plano" p join gestao."Modulo" m on m."Produto" = p."Produto"
            where p."Produto" = @produto and p."Codigo" = @codigo
            on conflict do nothing;
            """, conexao);
        comando.Parameters.AddWithValue("produto", produto);
        comando.Parameters.AddWithValue("codigo", codigo);
        await comando.ExecuteNonQueryAsync();
        return codigo;
    }

    public async Task<T> ConsultarAsync<T>(string sql)
    {
        await using var conexao = new NpgsqlConnection(ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        return (T)(await comando.ExecuteScalarAsync())!;
    }

    /// <summary>Linhas de uma consulta direta ao banco de teste (spec 008: faturas e ciclos).</summary>
    public async Task<List<object?[]>> LinhasAsync(string sql)
    {
        await using var conexao = new NpgsqlConnection(ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        await using var leitor = await comando.ExecuteReaderAsync();
        var linhas = new List<object?[]>();
        while (await leitor.ReadAsync())
        {
            var valores = new object?[leitor.FieldCount];
            for (var i = 0; i < leitor.FieldCount; i++)
            {
                valores[i] = leitor.IsDBNull(i) ? null : leitor.GetFieldValue<object>(i) is DateTime data && leitor.GetDataTypeName(i) == "date"
                    ? DateOnly.FromDateTime(data)
                    : leitor.GetValue(i);
            }

            linhas.Add(valores);
        }

        return linhas;
    }
}

/// <summary>
/// O TestServer não tem IP de conexão: este filtro dá a cada request o IP do header <see cref="Cabecalho"/> (o "par TCP"
/// do teste) ou 127.0.0.1, para o limite por IP, o proxy confiável e o registro de autenticação terem o que ler.
/// </summary>
public sealed class IpDaConexaoDeTeste : Microsoft.AspNetCore.Hosting.IStartupFilter
{
    public const string Cabecalho = "X-Ip-Conexao-Teste";

    public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) => app =>
    {
        app.Use((contexto, proximo) =>
        {
            var ip = contexto.Request.Headers[Cabecalho].ToString();
            contexto.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(string.IsNullOrEmpty(ip) ? "127.0.0.1" : ip);
            return proximo(contexto);
        });
        next(app);
    };
}

[CollectionDefinition(Nome)]
public sealed class ColecaoBackoffice : ICollectionFixture<BackofficeFactory>
{
    public const string Nome = "Backoffice";
}
