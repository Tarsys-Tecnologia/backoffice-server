using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;
using Tarsys.Backoffice.Application.Outbox;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Comum;

namespace Tarsys.Backoffice.Infrastructure.Outbox;

/// <summary>
/// Lista e reenvia itens <c>Falhou</c> da outbox (spec 004, US6, research R10). A lista nunca projeta o <c>Conteudo</c>.
/// O reenvio muda os registros rastreados no <see cref="ComumDbContext"/>, gravados na transação do caso de uso; o
/// <c>UltimoErro</c> fica até a próxima tentativa.
/// </summary>
public sealed class OutboxAdministracao(ComumDbContext contexto, TimeProvider relogio) : IOutboxAdministracao
{
    public async Task<PaginaDto<FalhaOutboxDto>> ListarFalhasAsync(string? destino, string? tipo, Guid? empresaId, int pagina,
        int tamanhoPagina, CancellationToken ct)
    {
        var falhas = contexto.Outbox.AsNoTracking().Where(o => o.Status == StatusOutbox.Falhou);
        if (destino is not null)
        {
            falhas = falhas.Where(o => o.Destino == destino);
        }

        if (tipo is not null)
        {
            falhas = falhas.Where(o => o.Tipo == tipo);
        }

        if (empresaId is not null)
        {
            falhas = falhas.Where(o => o.EmpresaId == empresaId);
        }

        var total = await falhas.CountAsync(ct).ConfigureAwait(false);
        var itens = await falhas
            .OrderBy(o => o.CriadoEm).ThenBy(o => o.Id)
            .Skip((pagina - 1) * tamanhoPagina).Take(tamanhoPagina)
            .Select(o => new FalhaOutboxDto(o.Id, o.Tipo, o.EventType, o.Versao, o.Destino, o.EmpresaId, o.CriadoEm, o.Tentativas, o.UltimoErro))
            .ToListAsync(ct).ConfigureAwait(false);
        return new PaginaDto<FalhaOutboxDto>(itens, total, pagina, tamanhoPagina);
    }

    public async Task<DesfechoReenvio> ReenviarAsync(Guid id, CancellationToken ct)
    {
        var item = await contexto.Outbox.SingleOrDefaultAsync(o => o.Id == id, ct).ConfigureAwait(false);
        if (item is null)
        {
            return DesfechoReenvio.NaoEncontrado;
        }

        if (item.Status != StatusOutbox.Falhou)
        {
            return DesfechoReenvio.NaoFalhou;
        }

        VoltarParaAFila(item, relogio.GetUtcNow());
        return DesfechoReenvio.Reenviado;
    }

    public async Task<int> ReenviarDestinoAsync(string destino, CancellationToken ct)
    {
        var itens = await contexto.Outbox.Where(o => o.Destino == destino && o.Status == StatusOutbox.Falhou).ToListAsync(ct).ConfigureAwait(false);
        var agora = relogio.GetUtcNow();
        foreach (var item in itens)
        {
            VoltarParaAFila(item, agora);
        }

        return itens.Count;
    }

    private static void VoltarParaAFila(OutboxMensagem item, DateTimeOffset agora)
    {
        item.Status = StatusOutbox.Pendente;
        item.Tentativas = 0;
        item.ProximaTentativaEm = agora;
        item.ProcessadoEm = null;
        item.BloqueadoAte = null;
        item.BloqueadoPor = null;
    }
}
