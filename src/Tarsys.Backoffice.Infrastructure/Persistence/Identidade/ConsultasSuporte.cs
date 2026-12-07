using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Identidade.Features.Suporte;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>Leitura das sessões de suporte, sem rastreamento, com a situação traduzida em SQL (spec 006, research R8).</summary>
public sealed class ConsultasSuporte(IdentidadeDbContext contexto) : IConsultasSuporte
{
    public async Task<(IReadOnlyList<SessaoSuporte> Itens, int Total)> ListarAsync(FiltroSessoesSuporte filtro, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = contexto.Set<SessaoSuporte>().AsNoTracking();
        if (filtro.EmpresaId is { } empresa)
        {
            consulta = consulta.Where(s => s.EmpresaId == empresa);
        }

        if (filtro.StaffId is { } staff)
        {
            consulta = consulta.Where(s => s.StaffAcessoId == staff);
        }

        if (filtro.Produto is { } produto)
        {
            consulta = consulta.Where(s => s.Produto == produto);
        }

        consulta = filtro.Situacao switch
        {
            SituacaoSessaoSuporte.Ativa => consulta.Where(s => s.EncerradaEm == null && s.FimPrevisto > agora),
            SituacaoSessaoSuporte.Expirada => consulta.Where(s => s.EncerradaEm == null && s.FimPrevisto <= agora),
            SituacaoSessaoSuporte.Encerrada => consulta.Where(s => s.EncerradaEm != null),
            _ => consulta,
        };

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var itens = await consulta.OrderByDescending(s => s.IniciadaEm).ThenByDescending(s => s.Id)
            .Skip((filtro.Pagina - 1) * filtro.TamanhoPagina).Take(filtro.TamanhoPagina)
            .ToListAsync(ct).ConfigureAwait(false);
        return (itens, total);
    }

    public Task<SessaoSuporte?> ObterAsync(Guid id, CancellationToken ct) =>
        contexto.Set<SessaoSuporte>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
}
