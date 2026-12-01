using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Escrita do agregado Empresa pelo contexto da Gestao (entra na transação do command).</summary>
public sealed class EmpresaRepositorio(GestaoDbContext contexto) : IEmpresaRepositorio
{
    public Task<bool> CodigoExisteAsync(string codigo, CancellationToken ct) =>
        contexto.Set<Empresa>().AnyAsync(e => e.Codigo == codigo, ct);

    public Task<Empresa?> ObterAsync(Guid id, CancellationToken ct) =>
        contexto.Set<Empresa>().Include(e => e.Unidades).SingleOrDefaultAsync(e => e.Id == id, ct);

    public void Adicionar(Empresa empresa) => contexto.Set<Empresa>().Add(empresa);

    public void DefinirVersaoEsperada(Empresa empresa, uint versao) =>
        contexto.Entry(empresa).Property(e => e.Versao).OriginalValue = versao;
}
