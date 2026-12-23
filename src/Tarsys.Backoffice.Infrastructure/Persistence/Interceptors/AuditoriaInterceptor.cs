using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Grava <c>comum.Auditoria</c> para toda entidade criada, alterada ou removida, no mesmo SaveChanges e na mesma
/// transação do caso de uso (FR-008, research R5). Campos marcados com <see cref="AuditoriaExtensions.Sensivel{T}"/>
/// ficam fora do antes e do depois. Sem alteração, nada é gravado.
/// </summary>
public sealed class AuditoriaInterceptor(IUsuarioAtual usuario, ICorrelacao correlacao, TimeProvider relogio)
    : SaveChangesInterceptor
{
    public const string AnotacaoSensivel = "Tarsys:Sensivel";

    /// <summary>Entidade fora da auditoria (sessões, códigos, tokens e registro de autenticação; spec 003).</summary>
    public const string AnotacaoSemAuditoria = "Tarsys:SemAuditoria";

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Registrar(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Registrar(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Registrar(DbContext? contexto)
    {
        if (contexto is null)
        {
            return;
        }

        var registros = CriarRegistros(contexto);
        if (registros.Count > 0)
        {
            contexto.Set<RegistroAuditoria>().AddRange(registros);
        }
    }

    /// <summary>Monta as linhas de auditoria das entidades alteradas (público para teste unitário).</summary>
    public IReadOnlyList<RegistroAuditoria> CriarRegistros(DbContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        contexto.ChangeTracker.DetectChanges();
        var agora = relogio.GetUtcNow();

        return contexto.ChangeTracker.Entries()
            .Where(e => e.Entity is not RegistroAuditoria and not OutboxMensagem
                        && e.Metadata.FindAnnotation(AnotacaoSemAuditoria)?.Value is not true
                        && e.Entity.GetType().Namespace?.StartsWith("OpenIddict", StringComparison.Ordinal) != true
                        && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => e.State != EntityState.Modified || e.Properties.Any(p => p.IsModified))
            .Select(e => new RegistroAuditoria
            {
                OcorreuEm = agora,
                EmpresaId = EmpresaAfetada(e),
                UsuarioId = usuario.AcessoId,
                UsuarioNome = usuario.Nome,
                Entidade = NomeDaEntidade(e),
                EntidadeId = Chave(e),
                Acao = e.State switch
                {
                    EntityState.Added => "Criado",
                    EntityState.Deleted => "Removido",
                    _ => "Alterado",
                },
                Antes = e.State == EntityState.Added ? null : Serializar(e, original: true),
                Depois = e.State == EntityState.Deleted ? null : Serializar(e, original: false),
                CorrelationId = correlacao.Id,
            })
            .ToList();
    }

    /// <summary>A própria empresa, ou a da propriedade EmpresaId da entidade; senão a de quem fez.</summary>
    private Guid? EmpresaAfetada(EntityEntry entrada) =>
        entrada.Entity is Empresa empresa
            ? empresa.Id
            : entrada.Metadata.FindProperty("EmpresaId") is { } propriedade && entrada.Property(propriedade.Name).CurrentValue is Guid id
                ? id
                : usuario.EmpresaId;

    private static string NomeDaEntidade(EntityEntry entrada)
    {
        var tipo = entrada.Entity.GetType();
        const string prefixo = "Tarsys.Backoffice.Domain.";
        if (tipo.Namespace?.StartsWith(prefixo, StringComparison.Ordinal) == true)
        {
            var modulo = tipo.Namespace[prefixo.Length..].Split('.')[0];
            return $"{modulo}.{tipo.Name}";
        }

        return tipo.Name;
    }

    private static string Chave(EntityEntry entrada) =>
        string.Join('|', entrada.Metadata.FindPrimaryKey()!.Properties
            .Select(p => Convert.ToString(entrada.Property(p.Name).CurrentValue, System.Globalization.CultureInfo.InvariantCulture)));

    private static string Serializar(EntityEntry entrada, bool original)
    {
        var valores = entrada.Properties
            .Where(p => p.Metadata.FindAnnotation(AnotacaoSensivel)?.Value is not true)
            .ToDictionary(p => p.Metadata.Name, p => original ? p.OriginalValue : p.CurrentValue);
        return JsonSerializer.Serialize(valores);
    }
}

public static class AuditoriaExtensions
{
    /// <summary>Marca o campo como sensível: ele nunca entra no antes/depois da auditoria (Art. XI).</summary>
    public static PropertyBuilder<T> Sensivel<T>(this PropertyBuilder<T> propriedade)
    {
        ArgumentNullException.ThrowIfNull(propriedade);
        return propriedade.HasAnnotation(AuditoriaInterceptor.AnotacaoSensivel, true);
    }

    /// <summary>Tira a entidade da auditoria (dados de sessão e de segredo; nunca para entidade de negócio).</summary>
    public static EntityTypeBuilder<T> SemAuditoria<T>(this EntityTypeBuilder<T> entidade) where T : class
    {
        ArgumentNullException.ThrowIfNull(entidade);
        return entidade.HasAnnotation(AuditoriaInterceptor.AnotacaoSemAuditoria, true);
    }
}
