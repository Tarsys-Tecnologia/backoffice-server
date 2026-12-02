using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>
/// Derruba as sessões de um acesso (spec FR-024): encerra as sessões de login (menos a de quem pediu) e revoga as
/// autorizações e os tokens OIDC do <c>sub</c>, para nenhuma renovação passar.
/// </summary>
public sealed class RevogacaoSessoes(
    IdentidadeDbContext contexto,
    IOpenIddictAuthorizationManager autorizacoes,
    IOpenIddictTokenManager tokens,
    TimeProvider relogio) : IRevogacaoSessoes
{
    public async Task RevogarAsync(Guid acessoId, Guid? exceto, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var abertas = await contexto.Set<SessaoLogin>()
            .Where(s => s.AcessoId == acessoId && s.EncerradaEm == null && s.Id != exceto)
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var sessao in abertas)
        {
            sessao.Encerrar(agora);
        }

        var sub = acessoId.ToString();
        await autorizacoes.RevokeAsync(sub, client: null, status: null, type: null, ct).ConfigureAwait(false);
        await tokens.RevokeAsync(sub, client: null, status: null, type: null, ct).ConfigureAwait(false);
    }
}
