using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>Destinatários dos avisos de cobrança (spec 008, research R14): Administradores ativos com e-mail.</summary>
public sealed class ContatosDaEmpresa(IdentidadeDbContext contexto) : IContatosDaEmpresa
{
    public async Task<IReadOnlyList<DestinatarioEmail>> AdministradoresAsync(Guid empresaId, CancellationToken ct)
    {
        var linhas = await (from a in contexto.Set<Acesso>().AsNoTracking()
                            join p in contexto.Set<Pessoa>().AsNoTracking() on a.PessoaId equals p.Id
                            where a.EmpresaId == empresaId && a.Cargo == Cargo.Administrador && a.Situacao == SituacaoAcesso.Ativo
                                && p.Email != null
                            orderby p.Nome
                            select new { p.Email, p.Nome })
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. linhas.DistinctBy(l => l.Email!.ToUpperInvariant()).Select(l => new DestinatarioEmail(l.Email!, l.Nome))];
    }

    public Task<bool> AdministradorAtivoAsync(Guid empresaId, Guid acessoId, CancellationToken ct) =>
        contexto.Set<Acesso>().AnyAsync(a => a.Id == acessoId && a.EmpresaId == empresaId && a.Cargo == Cargo.Administrador
            && a.Situacao == SituacaoAcesso.Ativo, ct);

    public Task<string?> EmailDoAcessoAsync(Guid acessoId, CancellationToken ct) =>
        (from a in contexto.Set<Acesso>().AsNoTracking()
         join p in contexto.Set<Pessoa>().AsNoTracking() on a.PessoaId equals p.Id
         where a.Id == acessoId
         select p.Email).SingleOrDefaultAsync(ct);
}
