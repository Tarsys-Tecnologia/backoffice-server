using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Leitura das definições e dos valores resolvidos para o staff (spec 007, US5), sem rastreio.</summary>
public sealed class ConsultasParametros(GestaoDbContext contexto) : IConsultasParametros
{
    public async Task<IReadOnlyList<DefinicaoDto>> ListarAsync(string? prefixoModulo, string? modulo, CancellationToken ct)
    {
        var definicoes = contexto.Set<ParametroDefinicao>().AsNoTracking();
        if (prefixoModulo is not null)
        {
            definicoes = definicoes.Where(d => d.Modulo.StartsWith(prefixoModulo));
        }

        if (modulo is not null)
        {
            definicoes = definicoes.Where(d => d.Modulo == modulo);
        }

        var lista = await definicoes.ToListAsync(ct).ConfigureAwait(false);
        return [.. lista.OrderBy(d => d.Chave, StringComparer.Ordinal).Select(Dto)];
    }

    public async Task<DefinicaoDetalheDto?> ObterAsync(string chave, CancellationToken ct)
    {
        var definicao = await contexto.Set<ParametroDefinicao>().AsNoTracking().SingleOrDefaultAsync(d => d.Chave == chave, ct)
            .ConfigureAwait(false);
        if (definicao is null)
        {
            return null;
        }

        var valores = contexto.Set<ParametroValor>().AsNoTracking().Where(v => v.DefinicaoId == definicao.Id);
        var noPlano = await (
                from v in valores
                join p in contexto.Set<Plano>().AsNoTracking() on v.EscopoId equals p.Id
                where v.Escopo == EscopoParametro.Plano
                select new { v.EscopoId, p.Codigo, v.Valor })
            .ToListAsync(ct).ConfigureAwait(false);
        var naEmpresa = await (
                from v in valores
                join e in contexto.Set<Empresa>().AsNoTracking() on v.EscopoId equals e.Id
                where v.Escopo == EscopoParametro.Empresa
                select new { v.EscopoId, e.Codigo, v.Valor })
            .ToListAsync(ct).ConfigureAwait(false);
        var d = Dto(definicao);
        return new DefinicaoDetalheDto(d.Chave, d.Tipo, d.Modulo, d.ValorPadrao, d.EscoposPermitidos, d.Descricao, d.Minimo, d.Maximo,
            d.ValoresPermitidos, d.SomenteStaff,
            [
                .. noPlano.OrderBy(v => v.Codigo, StringComparer.Ordinal)
                    .Select(v => new ValorDefinicaoDto(nameof(EscopoParametro.Plano), v.EscopoId, v.Codigo, Json(v.Valor))),
                .. naEmpresa.OrderBy(v => v.Codigo, StringComparer.Ordinal)
                    .Select(v => new ValorDefinicaoDto(nameof(EscopoParametro.Empresa), v.EscopoId, v.Codigo, Json(v.Valor))),
            ]);
    }

    public async Task<IReadOnlyList<ParametroResolvidoDto>?> DaEmpresaAsync(Guid empresaId, string produto, string prefixoModulo, CancellationToken ct)
    {
        if (!await contexto.Set<Empresa>().AnyAsync(e => e.Id == empresaId, ct).ConfigureAwait(false))
        {
            return null;
        }

        // A mesma licença que a configuração escolhe (spec 004, FR-005): a vigente, senão a cancelada mais recente.
        var planoId = await contexto.Set<Licenca>().AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && l.Produto == produto)
            .OrderBy(l => l.Status == StatusLicenca.Cancelada).ThenByDescending(l => l.CriadaEm).ThenByDescending(l => l.Id)
            .Select(l => l.PlanoId)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var resolvidos = await new EfetivoDaEmpresa(contexto).ParametrosAsync(empresaId, planoId, prefixoModulo, ct).ConfigureAwait(false);
        return [.. resolvidos.Select(r => new ParametroResolvidoDto(r.Definicao.Chave, Tipo(r.Definicao.Tipo), r.Definicao.Modulo,
            Json(r.Resolvido.Valor), r.Resolvido.Origem.ToString(), [.. r.Definicao.EscoposPermitidos.Select(e => e.ToString())]))];
    }

    private static DefinicaoDto Dto(ParametroDefinicao d) => new(
        d.Chave,
        Tipo(d.Tipo),
        d.Modulo,
        Json(d.ValorPadrao),
        [.. d.EscoposPermitidos.Select(e => e.ToString())],
        d.Descricao,
        d.Minimo,
        d.Maximo,
        d.ValoresPermitidos is null ? null : JsonSerializer.Deserialize<string[]>(d.ValoresPermitidos),
        d.SomenteStaff);

    private static string Tipo(TipoParametro tipo) => tipo.ToString().ToLowerInvariant();

    private static JsonElement Json(string valor)
    {
        using var documento = JsonDocument.Parse(valor);
        return documento.RootElement.Clone();
    }
}
