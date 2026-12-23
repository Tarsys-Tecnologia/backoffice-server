using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Identidade.Features.Integracao;
using Tarsys.Backoffice.Domain.Identidade.Integracao;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>Credenciais de integração pelo contexto do Identidade (spec 009; entra na transação do command).</summary>
public sealed class CredenciaisIntegracaoRepositorio(IdentidadeDbContext contexto) : ICredenciaisIntegracaoRepositorio
{
    public void Adicionar(CredencialIntegracao c) => contexto.Set<CredencialIntegracao>().Add(c);

    public Task<CredencialIntegracao?> ObterAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        contexto.Set<CredencialIntegracao>().SingleOrDefaultAsync(c => c.Id == id && c.EmpresaId == empresaId, ct);

    public async Task<IReadOnlyList<CredencialIntegracao>> ListarAsync(Guid empresaId, CancellationToken ct) =>
        await contexto.Set<CredencialIntegracao>().AsNoTracking()
            .Where(c => c.EmpresaId == empresaId)
            .OrderByDescending(c => c.CriadaEm).ThenByDescending(c => c.Id)
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<CredencialIntegracao?> ObterPorClientIdAsync(string clientId, CancellationToken ct) =>
        contexto.Set<CredencialIntegracao>().SingleOrDefaultAsync(c => c.ClientId == clientId, ct);
}
