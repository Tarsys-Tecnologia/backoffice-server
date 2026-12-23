using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using Tarsys.Backoffice.Application.Identidade.Features.Integracao;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>
/// Clientes OIDC das credenciais de integração (spec 009). Os gerenciadores do OpenIddict gravam pelo
/// <see cref="IdentidadeDbContext"/>, que está na transação do command: um rollback desfaz o cliente e o escopo.
/// </summary>
public sealed class ClientesIntegracaoOidc(IOpenIddictApplicationManager aplicacoes, IOpenIddictScopeManager escopos, IdentidadeDbContext contexto)
    : IClientesIntegracao
{
    public async Task CriarAsync(string clientId, string segredo, string escopo, CancellationToken ct)
    {
        await GarantirEscopoAsync(escopo, ct).ConfigureAwait(false);
        var descritor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            DisplayName = clientId,
            ClientType = ClientTypes.Confidential,
            // Em texto: o OpenIddict grava só o hash.
            ClientSecret = segredo,
        };
        descritor.Permissions.Add(Permissions.Endpoints.Token);
        descritor.Permissions.Add(Permissions.GrantTypes.ClientCredentials);
        descritor.Permissions.Add(Permissions.Prefixes.Scope + escopo);
        await aplicacoes.CreateAsync(descritor, ct).ConfigureAwait(false);
    }

    public async Task TrocarSegredoAsync(string clientId, string segredo, CancellationToken ct)
    {
        var aplicacao = await Obter(clientId, ct).ConfigureAwait(false);
        var descritor = new OpenIddictApplicationDescriptor();
        await aplicacoes.PopulateAsync(descritor, aplicacao, ct).ConfigureAwait(false);
        descritor.ClientSecret = segredo;
        // Mesmo caminho do cadastro dos clientes da configuração: segredo diferente do guardado é refeito em hash.
        await aplicacoes.UpdateAsync(aplicacao, descritor, ct).ConfigureAwait(false);
    }

    public async Task RemoverAsync(string clientId, CancellationToken ct)
    {
        if (await aplicacoes.FindByClientIdAsync(clientId, ct).ConfigureAwait(false) is { } aplicacao)
        {
            await aplicacoes.DeleteAsync(aplicacao, ct).ConfigureAwait(false);
        }
    }

    private async Task<object> Obter(string clientId, CancellationToken ct) =>
        await aplicacoes.FindByClientIdAsync(clientId, ct).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"Cliente OIDC {clientId} da credencial ativa não existe no OpenIddict.");

    /// <summary>Escopo cadastrado no banco na primeira credencial do produto (produto novo não depende de reiniciar a API).</summary>
    private async Task GarantirEscopoAsync(string escopo, CancellationToken ct)
    {
        if (await escopos.FindByNameAsync(escopo, ct).ConfigureAwait(false) is not null)
        {
            return;
        }

        try
        {
            await escopos.CreateAsync(new OpenIddictScopeDescriptor { Name = escopo, DisplayName = escopo }, ct).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Criação simultânea: o escopo já existe. O SaveChanges desfez até o savepoint dele; o escopo recusado sai do
            // rastreamento para não ser gravado de novo no fim do command.
            foreach (var entrada in contexto.ChangeTracker.Entries<OpenIddictEntityFrameworkCoreScope<Guid>>()
                         .Where(e => e.State == EntityState.Added).ToList())
            {
                entrada.State = EntityState.Detached;
            }
        }
    }
}
