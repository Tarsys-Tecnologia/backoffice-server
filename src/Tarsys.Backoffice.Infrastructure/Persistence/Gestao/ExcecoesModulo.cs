using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Features.Modulos;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Exceções de módulo pelo contexto da Gestao (entra na transação do command, spec 007, R5).</summary>
public sealed class ExcecaoModuloRepositorio(GestaoDbContext contexto) : IExcecaoModuloRepositorio
{
    /// <summary>Índice único (empresa, módulo): duas definições juntas da mesma exceção viram CONFLITO.</summary>
    public const string IndiceEmpresaModulo = "IX_ModuloEmpresa_EmpresaId_Modulo";

    public Task<bool> EmpresaExisteAsync(Guid empresaId, CancellationToken ct) =>
        contexto.Set<Empresa>().AnyAsync(e => e.Id == empresaId, ct);

    public Task<Modulo?> ObterModuloAsync(string codigo, CancellationToken ct) =>
        contexto.Set<Modulo>().AsNoTracking().SingleOrDefaultAsync(m => m.Codigo == codigo, ct);

    public async Task<IReadOnlyList<Modulo>> ModulosDoProdutoAsync(string produto, CancellationToken ct) =>
        await contexto.Set<Modulo>().AsNoTracking().Where(m => m.Produto == produto).OrderBy(m => m.Ordem)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>?> ModulosDoPlanoAsync(Guid empresaId, string produto, CancellationToken ct)
    {
        var licenca = await contexto.Set<Licenca>().AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && l.Produto == produto && l.Status != StatusLicenca.Cancelada)
            .OrderByDescending(l => l.CriadaEm)
            .Select(l => new { l.PlanoId })
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (licenca is null)
        {
            return null;
        }

        // Licença sem plano (banco sem a migração de dados): todos os módulos do produto, como na configuração.
        return licenca.PlanoId is { } planoId
            ? await contexto.Set<PlanoModulo>().AsNoTracking().Where(m => m.PlanoId == planoId).Select(m => m.Modulo)
                .ToListAsync(ct).ConfigureAwait(false)
            : await contexto.Set<Modulo>().AsNoTracking().Where(m => m.Produto == produto).Select(m => m.Codigo)
                .ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<ModuloEmpresa?> ObterAsync(Guid empresaId, string modulo, CancellationToken ct) =>
        contexto.Set<ModuloEmpresa>().SingleOrDefaultAsync(e => e.EmpresaId == empresaId && e.Modulo == modulo, ct);

    public async Task<IReadOnlyList<(string Modulo, bool Ligado)>> DoProdutoAsync(Guid empresaId, string produto, CancellationToken ct)
    {
        var prefixo = await new EfetivoDaEmpresa(contexto).PrefixoDoProdutoAsync(produto, ct).ConfigureAwait(false);
        var linhas = await contexto.Set<ModuloEmpresa>().AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && e.Modulo.StartsWith(prefixo))
            .Select(e => new { e.Modulo, e.Ligado })
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. linhas.Select(l => (l.Modulo, l.Ligado))];
    }

    public void Adicionar(ModuloEmpresa excecao) => contexto.Set<ModuloEmpresa>().Add(excecao);

    public void Remover(ModuloEmpresa excecao) => contexto.Set<ModuloEmpresa>().Remove(excecao);
}
