using System.Text.Json;
using Tarsys.Backoffice.Application.Abstractions;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Comum;

/// <summary>
/// Registro explícito em <c>comum.Auditoria</c> pelo <see cref="ComumDbContext"/>, que está na transação do caso de uso
/// (spec 004, research R10). Mesmo formato das linhas do <c>AuditoriaInterceptor</c>.
/// </summary>
public sealed class Auditoria(ComumDbContext contexto, IUsuarioAtual usuario, ICorrelacao correlacao, TimeProvider relogio) : IAuditoria
{
    public void Registrar(string entidade, string entidadeId, string acao, object? detalhe, Guid? empresaId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entidade);
        ArgumentException.ThrowIfNullOrWhiteSpace(entidadeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(acao);
        contexto.Auditoria.Add(new RegistroAuditoria
        {
            OcorreuEm = relogio.GetUtcNow(),
            EmpresaId = empresaId ?? usuario.EmpresaId,
            UsuarioId = usuario.AcessoId,
            UsuarioNome = usuario.Nome,
            Entidade = entidade,
            EntidadeId = entidadeId,
            Acao = acao,
            Depois = detalhe is null ? null : JsonSerializer.Serialize(detalhe),
            CorrelationId = correlacao.Id,
        });
    }
}
