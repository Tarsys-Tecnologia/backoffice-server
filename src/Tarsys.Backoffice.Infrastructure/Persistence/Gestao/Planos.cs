using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Features.Planos;
using Tarsys.Backoffice.Application.Gestao.Planos;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Escrita do agregado Plano pelo contexto da Gestao (entra na transação do command, spec 007).</summary>
public sealed class PlanoRepositorio(GestaoDbContext contexto) : IPlanoRepositorio
{
    public Task<Plano?> ObterAsync(Guid id, CancellationToken ct) =>
        contexto.Set<Plano>().Include("_modulos").SingleOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> CodigoExisteAsync(string produto, string codigo, CancellationToken ct) =>
        contexto.Set<Plano>().AnyAsync(p => p.Produto == produto && p.Codigo == codigo, ct);

    public Task<ProdutoTarsys?> ObterProdutoAsync(string codigo, CancellationToken ct) =>
        contexto.Set<ProdutoTarsys>().AsNoTracking().SingleOrDefaultAsync(p => p.Codigo == codigo, ct);

    public async Task<IReadOnlyList<string>> ModulosDoProdutoAsync(string produto, CancellationToken ct) =>
        await contexto.Set<Modulo>().AsNoTracking().Where(m => m.Produto == produto).OrderBy(m => m.Ordem)
            .Select(m => m.Codigo).ToListAsync(ct).ConfigureAwait(false);

    public void Adicionar(Plano plano) => contexto.Set<Plano>().Add(plano);

    public void DefinirVersaoEsperada(Plano plano, uint versao) =>
        contexto.Entry(plano).Property(p => p.Versao).OriginalValue = versao;
}

/// <summary>Leitura dos planos por projeção, sem rastreio (spec 007, US1).</summary>
public sealed class ConsultasPlanos(GestaoDbContext contexto) : IConsultasPlanos
{
    public async Task<IReadOnlyList<PlanoResumoDto>> ListarAsync(string? produto, string? situacao, CancellationToken ct)
    {
        var planos = contexto.Set<Plano>().AsNoTracking();
        if (produto is not null)
        {
            planos = planos.Where(p => p.Produto == produto);
        }

        if (situacao is not null)
        {
            var filtro = Enum.Parse<SituacaoPlano>(situacao);
            planos = planos.Where(p => p.Situacao == filtro);
        }

        var licencas = contexto.Set<Licenca>().AsNoTracking().Where(l => l.Status != StatusLicenca.Cancelada);
        var linhas = await planos.OrderBy(p => p.Produto).ThenBy(p => p.Codigo)
            .Select(p => new { p.Id, p.Produto, p.Codigo, p.Nome, p.Situacao, Licencas = licencas.Count(l => l.PlanoId == p.Id), p.PrecoMensal })
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. linhas.Select(p => new PlanoResumoDto(p.Id, p.Produto, p.Codigo, p.Nome, p.Situacao.ToString(), p.Licencas, p.PrecoMensal))];
    }

    public async Task<PlanoDetalheDto?> ObterAsync(Guid id, CancellationToken ct)
    {
        var plano = await contexto.Set<Plano>().AsNoTracking().Include("_modulos").SingleOrDefaultAsync(p => p.Id == id, ct).ConfigureAwait(false);
        if (plano is null)
        {
            return null;
        }

        var licencas = await contexto.Set<Licenca>().AsNoTracking()
            .CountAsync(l => l.PlanoId == id && l.Status != StatusLicenca.Cancelada, ct).ConfigureAwait(false);
        var parametros = await (
                from valor in contexto.Set<ParametroValor>().AsNoTracking()
                join definicao in contexto.Set<ParametroDefinicao>().AsNoTracking() on valor.DefinicaoId equals definicao.Id
                where valor.Escopo == EscopoParametro.Plano && valor.EscopoId == id
                orderby definicao.Chave
                select new { definicao.Chave, valor.Valor })
            .ToListAsync(ct).ConfigureAwait(false);
        return new PlanoDetalheDto(plano.Id, plano.Produto, plano.Codigo, plano.Nome, plano.Situacao.ToString(), licencas, plano.Descricao,
            plano.Modulos, plano.Limites,
            [.. parametros.Select(p => new ParametroDoPlanoDto(p.Chave, JsonDocument.Parse(p.Valor).RootElement.Clone()))],
            plano.Versao.ToString(System.Globalization.CultureInfo.InvariantCulture), plano.PrecoMensal);
    }

    public async Task<IReadOnlyList<ModuloDto>> ModulosAsync(string produto, CancellationToken ct) =>
        await contexto.Set<Modulo>().AsNoTracking().Where(m => m.Produto == produto).OrderBy(m => m.Ordem)
            .Select(m => new ModuloDto(m.Codigo, m.Nome, m.Ordem)).ToListAsync(ct).ConfigureAwait(false);
}
