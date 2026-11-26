using Tarsys.Backoffice.Application.Abstractions;

namespace Tarsys.Backoffice.Infrastructure.Seguranca;

/// <summary>
/// Usuário atual sem token: o próprio sistema (FR-009). A partir da feature 003 a API registra uma implementação
/// que lê as claims do token (<c>sub</c>, <c>tenant_id</c>, <c>name</c>) e usa esta como fallback.
/// </summary>
public sealed class UsuarioSistema : IUsuarioAtual
{
    public const string NomeSistema = "sistema";

    public Guid? AcessoId => null;

    public Guid? EmpresaId => null;

    public string Nome => NomeSistema;
}

/// <summary>Correlação fora de um request HTTP (jobs, worker): um id novo por escopo.</summary>
public sealed class CorrelacaoDeJob : ICorrelacao
{
    public string Id { get; } = Guid.CreateVersion7().ToString("N");
}
