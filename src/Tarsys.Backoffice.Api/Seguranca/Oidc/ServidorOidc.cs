using OpenIddict.Abstractions;
using Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

namespace Tarsys.Backoffice.Api.Seguranca.Oidc;

/// <summary>Escopos da 003 (contracts/oidc.md).</summary>
public static class EscoposOidc
{
    public const string Crm = "crm";
    public const string Bot = "bot";
    public const string Backoffice = "backoffice";
    public const string BackofficeAcessos = "backoffice.acessos";

    /// <summary>Faturas da empresa na área "Minha empresa" (spec 008, research R11).</summary>
    public const string BackofficeFinanceiro = "backoffice.financeiro";
    public const string BackofficeConfiguracao = "backoffice.configuracao";
}

/// <summary>
/// Servidor OIDC (OpenIddict, research R3 da spec 003): Authorization Code + PKCE (só S256), refresh rotativo e client
/// credentials; access token JWT assinado e não criptografado (ADR-0004); authorize, token e logout em passthrough.
/// </summary>
public static class ServidorOidc
{
    public static IServiceCollection AddServidorOidc(this IServiceCollection services, IConfiguration configuracao, IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var emissor = configuracao["Oidc:Emissor"]
                      ?? throw new InvalidOperationException("Defina Oidc:Emissor (ex.: https://login.tarsys.com.br/).");
        var assinatura = Certificados.Lista(configuracao.GetSection("Oidc:Certificados:Assinatura"));
        var criptografia = Certificados.Lista(configuracao.GetSection("Oidc:Certificados:Criptografia"));
        if ((assinatura.Count == 0 || criptografia.Count == 0) && Certificados.ExigeCertificados(ambiente))
        {
            throw new InvalidOperationException(
                "Defina Oidc:Certificados:Assinatura e Oidc:Certificados:Criptografia (PFX em base64 e senha) em Staging e Production.");
        }

        var escoposDosClientes = configuracao.GetSection("Oidc:Clientes").GetChildren()
            .SelectMany(c => c.GetSection("Escopos").Get<string[]>() ?? []).Distinct(StringComparer.Ordinal).ToArray();

        services.AddOpenIddict()
            .AddCore(o => o.UseEntityFrameworkCore().UseDbContext<IdentidadeDbContext>().ReplaceDefaultEntities<Guid>())
            .AddServer(o =>
            {
                o.SetIssuer(new Uri(emissor));
                o.SetAuthorizationEndpointUris("connect/authorize")
                    .SetTokenEndpointUris("connect/token")
                    .SetEndSessionEndpointUris("connect/logout")
                    .SetRevocationEndpointUris("connect/revoke");
                o.AllowAuthorizationCodeFlow().AllowRefreshTokenFlow().AllowClientCredentialsFlow();
                o.RequireProofKeyForCodeExchange();
                o.Configure(opcoes =>
                {
                    opcoes.CodeChallengeMethods.Clear();
                    opcoes.CodeChallengeMethods.Add(OpenIddictConstants.CodeChallengeMethods.Sha256);
                });
                o.RegisterScopes(OpenIddictConstants.Scopes.OpenId, OpenIddictConstants.Scopes.OfflineAccess,
                    EscoposOidc.Crm, EscoposOidc.Bot, EscoposOidc.Backoffice, EscoposOidc.BackofficeAcessos, EscoposOidc.BackofficeFinanceiro,
                    EscoposOidc.BackofficeConfiguracao);
                // Escopo de produto novo (ex.: o front de um produto lançado pelo catálogo) vem da configuração dos clientes.
                o.RegisterScopes([.. escoposDosClientes]);
                o.DisableAccessTokenEncryption();
                // Refresh rotativo: reuso de um já usado revoga a família (FR-020), mas só depois de 30 s. Na janela, o app que perdeu
                // a resposta da renovação (rede ruim no campo) repete o token antigo e segue logado (spec 011).
                o.SetRefreshTokenReuseLeeway(TimeSpan.FromSeconds(30));

                if (assinatura.Count > 0)
                {
                    foreach (var certificado in assinatura)
                    {
                        o.AddSigningCertificate(certificado);
                    }
                }
                else
                {
                    o.AddEphemeralSigningKey();
                }

                if (criptografia.Count > 0)
                {
                    foreach (var certificado in criptografia)
                    {
                        o.AddEncryptionCertificate(certificado);
                    }
                }
                else
                {
                    o.AddEphemeralEncryptionKey();
                }

                var aspNetCore = o.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough()
                    .EnableEndSessionEndpointPassthrough();
                if (!Certificados.ExigeCertificados(ambiente))
                {
                    // Development e Testes rodam em HTTP local; em Staging/Production o TLS termina no proxy (research R8).
                    aspNetCore.DisableTransportSecurityRequirement();
                }
            })
            .AddValidation(o =>
            {
                // A API do staff aceita os tokens que este mesmo servidor emitiu (research R10).
                o.UseLocalServer();
                o.UseAspNetCore();
            });

        return services;
    }
}
