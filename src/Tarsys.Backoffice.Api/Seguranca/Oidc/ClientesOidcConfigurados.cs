using Microsoft.AspNetCore.Cors.Infrastructure;
using OpenIddict.Abstractions;
using Tarsys.Backoffice.Api.Middlewares;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Tarsys.Backoffice.Api.Seguranca.Oidc;

/// <summary>Um cliente OIDC por ambiente (seção <c>Oidc:Clientes:&lt;id&gt;</c>, contracts/oidc.md).</summary>
public sealed class ClienteOidcOpcoes
{
    public string Tipo { get; set; } = "publico";
    public string[] RedirectUris { get; set; } = [];
    public string[] PostLogoutRedirectUris { get; set; } = [];
    public string[] Origens { get; set; } = [];
    public string[] Escopos { get; set; } = [];
    public string? Segredo { get; set; }

    /// <summary>Código do produto no catálogo; obrigatório para os fronts e serviços de produto (não para backoffice-web e conta-web).</summary>
    public string? Produto { get; set; }

    public bool Confidencial => string.Equals(Tipo, "confidencial", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Cadastra (ou atualiza) os clientes da configuração na subida (research R3): nada de URL de ambiente no código e
/// nenhum cliente fora da configuração.
/// </summary>
public sealed partial class CadastroClientesOidc(IServiceProvider services, IConfiguration configuracao, ILogger<CadastroClientesOidc> logger)
    : IHostedService, IDisposable
{
    private static readonly TimeSpan _intervaloNovaTentativa = TimeSpan.FromSeconds(30);
    private readonly CancellationTokenSource _parada = new();
    private Task? _novasTentativas;

    /// <summary>
    /// Cadastra na subida. Se o banco não responde, a API sobe assim mesmo (o liveness não depende do banco, spec 001) e
    /// o cadastro é tentado de novo em segundo plano até conseguir.
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CadastrarAsync(cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Qualquer falha de banco na subida vira nova tentativa, nunca derruba a API.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogFalhou(logger, ex);
            _novasTentativas = TentarDeNovoAsync(_parada.Token);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _parada.CancelAsync().ConfigureAwait(false);
        if (_novasTentativas is not null)
        {
            await _novasTentativas.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <summary>
    /// Como o <see cref="BackgroundService"/>: só cancela, sem descartar a fonte. O host pode chamar
    /// <see cref="StopAsync"/> depois do descarte (o <c>WebApplicationFactory</c> faz isso), e uma fonte descartada
    /// lançaria <see cref="ObjectDisposedException"/>. Sem timer, a fonte não segura recurso nenhum.
    /// </summary>
    public void Dispose() => _parada.Cancel();

    private async Task TentarDeNovoAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(_intervaloNovaTentativa, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            try
            {
                await CadastrarAsync(ct).ConfigureAwait(false);
                return;
            }
#pragma warning disable CA1031
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                LogFalhou(logger, ex);
            }
        }
    }

    private async Task CadastrarAsync(CancellationToken ct)
    {
        await using var escopo = services.CreateAsyncScope();
        var aplicacoes = escopo.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        foreach (var (id, opcoes) in Lidos(configuracao))
        {
            var descritor = Descritor(id, opcoes);
            if (await aplicacoes.FindByClientIdAsync(id, ct).ConfigureAwait(false) is { } existente)
            {
                await aplicacoes.UpdateAsync(existente, descritor, ct).ConfigureAwait(false);
            }
            else
            {
                await aplicacoes.CreateAsync(descritor, ct).ConfigureAwait(false);
            }
        }

        await ConferirProdutosAsync(escopo.ServiceProvider.GetRequiredService<ICatalogoProdutos>(), ct).ConfigureAwait(false);
    }

    private async Task ConferirProdutosAsync(ICatalogoProdutos catalogo, CancellationToken ct)
    {
        foreach (var (id, opcoes) in Lidos(configuracao))
        {
            if (!string.IsNullOrWhiteSpace(opcoes.Produto))
            {
                if (!await catalogo.DeClienteAsync(opcoes.Produto, ct).ConfigureAwait(false))
                {
                    LogProdutoInexistente(logger, id, opcoes.Produto);
                }
            }
            else if (id is not (ClientesOidc.Backoffice or ClientesOidc.Conta))
            {
                LogSemProduto(logger, id);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cliente OIDC {Cliente} declara o produto {Produto}, que não existe ou não é licenciável: o login dele será recusado.")]
    private static partial void LogProdutoInexistente(ILogger logger, string cliente, string produto);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cliente OIDC {Cliente} sem Produto: o login dele será recusado.")]
    private static partial void LogSemProduto(ILogger logger, string cliente);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Clientes OIDC: cadastro falhou; nova tentativa em 30 s")]
    private static partial void LogFalhou(ILogger logger, Exception ex);

    public static IEnumerable<(string Id, ClienteOidcOpcoes Opcoes)> Lidos(IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        return configuracao.GetSection("Oidc:Clientes").GetChildren()
            .Select(s => (s.Key, s.Get<ClienteOidcOpcoes>() ?? new ClienteOidcOpcoes()));
    }

    private static OpenIddictApplicationDescriptor Descritor(string id, ClienteOidcOpcoes opcoes)
    {
        var confidencial = opcoes.Confidencial;
        var descritor = new OpenIddictApplicationDescriptor
        {
            ClientId = id,
            DisplayName = id,
            ClientType = confidencial ? ClientTypes.Confidential : ClientTypes.Public,
            ClientSecret = confidencial ? opcoes.Segredo : null,
        };
        descritor.Permissions.Add(Permissions.Endpoints.Token);
        descritor.Permissions.Add(Permissions.Endpoints.Revocation);
        if (confidencial)
        {
            descritor.Permissions.Add(Permissions.GrantTypes.ClientCredentials);
        }
        else
        {
            descritor.Permissions.Add(Permissions.Endpoints.Authorization);
            descritor.Permissions.Add(Permissions.Endpoints.EndSession);
            descritor.Permissions.Add(Permissions.GrantTypes.AuthorizationCode);
            descritor.Permissions.Add(Permissions.GrantTypes.RefreshToken);
            descritor.Permissions.Add(Permissions.ResponseTypes.Code);
            descritor.Requirements.Add(Requirements.Features.ProofKeyForCodeExchange);
        }

        foreach (var escopo in opcoes.Escopos)
        {
            descritor.Permissions.Add(Permissions.Prefixes.Scope + escopo);
        }

        foreach (var uri in opcoes.RedirectUris)
        {
            descritor.RedirectUris.Add(new Uri(uri));
        }

        foreach (var uri in opcoes.PostLogoutRedirectUris)
        {
            descritor.PostLogoutRedirectUris.Add(new Uri(uri));
        }

        return descritor;
    }
}

/// <summary>
/// CORS por caminho (spec FR-022): <c>/connect/token</c> e <c>/connect/revoke</c> só para as origens dos clientes OIDC;
/// o resto da API pela política <c>Cors:Origens</c> (spec 002).
/// </summary>
public sealed class PoliticaCors(IConfiguration configuracao, IHostEnvironment ambiente) : ICorsPolicyProvider
{
    // API de autenticação (FR-011a): só em Staging, com credenciais (o cookie da sessão) e o header do CSRF.
    private readonly CorsPolicy? _autenticacao = ambiente.IsStaging()
        ? new CorsPolicyBuilder()
            .WithOrigins(configuracao.GetSection("Cors:Origens").Get<string[]>() ?? [])
            .WithMethods("GET", "POST")
            .WithHeaders("Content-Type", SessaoLoginCookie.CabecalhoCsrf, CorrelacaoMiddleware.Header)
            .WithExposedHeaders(CorrelacaoMiddleware.Header, "Retry-After")
            .AllowCredentials()
            .SetPreflightMaxAge(TimeSpan.FromHours(1))
            .Build()
        : null;

    private readonly CorsPolicy _api = new CorsPolicyBuilder()
        .WithOrigins(configuracao.GetSection("Cors:Origens").Get<string[]>() ?? [])
        .WithMethods("GET", "POST", "PUT", "DELETE")
        .WithHeaders("Content-Type", AcessoStaff.Cabecalho, CorrelacaoMiddleware.Header, "Authorization")
        .WithExposedHeaders("Location", CorrelacaoMiddleware.Header)
        .SetPreflightMaxAge(TimeSpan.FromHours(1))
        .Build();

    private readonly CorsPolicy _token = new CorsPolicyBuilder()
        .WithOrigins(CadastroClientesOidc.Lidos(configuracao).SelectMany(c => c.Opcoes.Origens).Distinct().ToArray())
        .WithMethods("POST")
        .WithHeaders("Content-Type", "Authorization")
        .Build();

    /// <inheritdoc />
    public Task<CorsPolicy?> GetPolicyAsync(HttpContext context, string? policyName)
    {
        ArgumentNullException.ThrowIfNull(context);
        var caminho = context.Request.Path;
        if (caminho.StartsWithSegments("/api/v1/autenticacao"))
        {
            return Task.FromResult(_autenticacao);
        }

        return Task.FromResult<CorsPolicy?>(caminho.StartsWithSegments("/connect/token") || caminho.StartsWithSegments("/connect/revoke")
            ? _token
            : _api);
    }
}
