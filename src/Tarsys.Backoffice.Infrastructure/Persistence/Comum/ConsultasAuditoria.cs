using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Comum.Auditoria;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Comum;

/// <summary>Leitura de <c>comum.Auditoria</c> (spec 009). A lista nunca carrega <c>Antes</c>/<c>Depois</c>.</summary>
public sealed class ConsultasAuditoria(ComumDbContext contexto) : IConsultasAuditoria
{
    public async Task<PaginaDto<AuditoriaItemDto>> ListarAsync(ListarAuditoriaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var registros = contexto.Auditoria.AsNoTracking();
        if (query.EmpresaId is not null)
        {
            registros = registros.Where(r => r.EmpresaId == query.EmpresaId);
        }

        if (!string.IsNullOrWhiteSpace(query.Entidade))
        {
            registros = registros.Where(r => r.Entidade == query.Entidade);
        }

        if (!string.IsNullOrWhiteSpace(query.EntidadeId))
        {
            registros = registros.Where(r => r.EntidadeId == query.EntidadeId);
        }

        if (query.UsuarioId is not null)
        {
            registros = registros.Where(r => r.UsuarioId == query.UsuarioId);
        }

        if (query.De is not null)
        {
            registros = registros.Where(r => r.OcorreuEm >= query.De);
        }

        if (query.Ate is not null)
        {
            registros = registros.Where(r => r.OcorreuEm <= query.Ate);
        }

        var total = await registros.CountAsync(ct).ConfigureAwait(false);
        var itens = await registros
            .OrderByDescending(r => r.OcorreuEm).ThenByDescending(r => r.Id)
            .Skip((query.Pagina - 1) * query.Tamanho).Take(query.Tamanho)
            .Select(r => new AuditoriaItemDto(r.Id, r.OcorreuEm, r.EmpresaId, r.UsuarioId, r.UsuarioNome, r.Entidade, r.EntidadeId, r.Acao,
                r.CorrelationId))
            .ToListAsync(ct).ConfigureAwait(false);
        return new PaginaDto<AuditoriaItemDto>(itens, total, query.Pagina, query.Tamanho);
    }

    public Task<AuditoriaDetalheDto?> ObterAsync(Guid id, CancellationToken ct) =>
        contexto.Auditoria.AsNoTracking().Where(r => r.Id == id)
            .Select(r => new AuditoriaDetalheDto(r.Id, r.OcorreuEm, r.EmpresaId, r.UsuarioId, r.UsuarioNome, r.Entidade, r.EntidadeId, r.Acao,
                r.CorrelationId, r.Antes, r.Depois, r.Ator))
            .FirstOrDefaultAsync(ct);
}
