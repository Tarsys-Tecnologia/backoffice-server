namespace Tarsys.Backoffice.Application.Contratos;

/// <summary>
/// O que o módulo Identidade lê do módulo Gestao (research R11 da spec 003, Art. III). Fica fora dos dois módulos para
/// que nenhum dependa do outro; a implementação está na Infrastructure, sobre o contexto da Gestao.
/// </summary>
public interface IGestaoConsulta
{
    /// <summary>Id fixo da empresa TARSYS (seed da 002): o staff é um acesso dela.</summary>
    public static readonly Guid IdEmpresaTarsys = Guid.Parse("0193a100-0000-7000-8000-000000000001");

    /// <summary>Procura pelo código em qualquer caixa e sem espaços nas pontas.</summary>
    Task<EmpresaConsulta?> ObterEmpresaPorCodigoAsync(string codigo, CancellationToken ct);

    Task<EmpresaConsulta?> ObterEmpresaAsync(Guid empresaId, CancellationToken ct);

    /// <summary>Várias empresas de uma vez, para as listas (spec 006, research R8). Ids sem empresa não aparecem.</summary>
    Task<IReadOnlyList<EmpresaConsulta>> EmpresasAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    Task<IReadOnlyList<Guid>> UnidadesAtivasAsync(Guid empresaId, CancellationToken ct);

    /// <summary>Todas as unidades da empresa, ativas ou não, na ordem de criação e de nome (spec 005, FR-016).</summary>
    Task<IReadOnlyList<UnidadeConsulta>> UnidadesAsync(Guid empresaId, CancellationToken ct);

    Task<IReadOnlyList<LicencaConsulta>> LicencasNaoCanceladasAsync(Guid empresaId, CancellationToken ct);

    Task<LicencaConsulta?> LicencaNaoCanceladaAsync(Guid empresaId, string produto, CancellationToken ct);

    /// <summary>
    /// Limites efetivos (sobrescrita, senão o plano) das licenças não canceladas, por produto (spec 007, R8). Produto sem
    /// licença não aparece; limite nulo = sem limite.
    /// </summary>
    Task<IReadOnlyDictionary<string, LimitesConsulta>> LimitesAsync(Guid empresaId, CancellationToken ct);

    /// <summary>
    /// Aviso de cobrança por produto (spec 008, FR-022): há fatura Vencida e, pela mais antiga, a data da suspensão
    /// (vencimento + tolerância + 1). Produto sem fatura vencida não aparece. Sem valores: o Gerente também vê.
    /// </summary>
    Task<IReadOnlyDictionary<string, DateOnly>> SuspensoesPrevistasAsync(Guid empresaId, CancellationToken ct);
}

/// <summary>Limites aplicados pelo Backoffice (spec 007, FR-019, FR-020); nulo = sem limite.</summary>
public sealed record LimitesConsulta(int? MaxUsuarios, int? MaxUnidades);

public sealed record EmpresaConsulta(Guid Id, string Codigo, string Nome, bool Ativa);

/// <summary>Licença vigente (não cancelada) de um produto. <c>Status</c>: Trial, Ativa ou Suspensa.</summary>
public sealed record LicencaConsulta(string Produto, string Status, DateTimeOffset? ValidaAte);

public sealed record UnidadeConsulta(Guid Id, string Nome, bool Ativa);
