using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Planos;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

namespace Tarsys.Backoffice.Infrastructure.Parametros;

/// <summary>Resolve o valor de um parâmetro: o da empresa, se houver; senão o padrão do Sistema (FR-019).</summary>
public sealed class Parametros(GestaoDbContext contexto) : IParametros
{
    public async Task<T> ObterAsync<T>(string chave, Guid? empresaId, CancellationToken ct)
    {
        var definicao = await contexto.Set<ParametroDefinicao>().AsNoTracking()
            .Where(d => d.Chave == chave)
            .Select(d => new { d.Id, d.ValorPadrao })
            .SingleOrDefaultAsync(ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Parâmetro '{chave}' não existe no catálogo.");

        string? valorEmpresa = null;
        if (empresaId is { } empresa)
        {
            valorEmpresa = await contexto.Set<ParametroValor>().AsNoTracking()
                .Where(v => v.DefinicaoId == definicao.Id && v.Escopo == EscopoParametro.Empresa && v.EscopoId == empresa)
                .Select(v => v.Valor)
                .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        }

        return JsonSerializer.Deserialize<T>(valorEmpresa ?? definicao.ValorPadrao)!;
    }
}

/// <summary>Escrita de parâmetros pelo contexto da Gestao (entra na transação do command).</summary>
public sealed class ParametroRepositorio(GestaoDbContext contexto) : IParametroRepositorio
{
    public Task<ParametroDefinicao?> ObterDefinicaoAsync(string chave, CancellationToken ct) =>
        contexto.Set<ParametroDefinicao>().AsNoTracking().SingleOrDefaultAsync(d => d.Chave == chave, ct);

    public Task<ParametroDefinicao?> ObterDefinicaoParaEditarAsync(string chave, CancellationToken ct) =>
        contexto.Set<ParametroDefinicao>().SingleOrDefaultAsync(d => d.Chave == chave, ct);

    public Task<bool> ChaveExisteAsync(string chave, CancellationToken ct) =>
        contexto.Set<ParametroDefinicao>().AnyAsync(d => d.Chave == chave, ct);

    public Task<Modulo?> ObterModuloAsync(string codigo, CancellationToken ct) =>
        contexto.Set<Modulo>().AsNoTracking().SingleOrDefaultAsync(m => m.Codigo == codigo, ct);

    public Task<bool> EmpresaExisteAsync(Guid empresaId, CancellationToken ct) =>
        contexto.Set<Empresa>().AnyAsync(e => e.Id == empresaId, ct);

    public Task<string?> ProdutoDoPlanoAsync(Guid planoId, CancellationToken ct) =>
        contexto.Set<Plano>().AsNoTracking().Where(p => p.Id == planoId).Select(p => p.Produto).SingleOrDefaultAsync(ct);

    public Task<ParametroValor?> ObterValorAsync(Guid definicaoId, EscopoParametro escopo, Guid escopoId, CancellationToken ct) =>
        contexto.Set<ParametroValor>().SingleOrDefaultAsync(v => v.DefinicaoId == definicaoId && v.Escopo == escopo && v.EscopoId == escopoId, ct);

    public async Task<IReadOnlyCollection<ValorGravado>> ValoresGravadosAsync(Guid definicaoId, CancellationToken ct)
    {
        var valores = contexto.Set<ParametroValor>().AsNoTracking().Where(v => v.DefinicaoId == definicaoId);
        var noPlano = await (
                from v in valores
                join p in contexto.Set<Plano>().AsNoTracking() on v.EscopoId equals p.Id
                where v.Escopo == EscopoParametro.Plano
                select new { p.Codigo, v.Valor })
            .ToListAsync(ct).ConfigureAwait(false);
        var naEmpresa = await (
                from v in valores
                join e in contexto.Set<Empresa>().AsNoTracking() on v.EscopoId equals e.Id
                where v.Escopo == EscopoParametro.Empresa
                select new { e.Codigo, v.Valor })
            .ToListAsync(ct).ConfigureAwait(false);
        return [
            .. noPlano.Select(v => new ValorGravado(EscopoParametro.Plano, v.Codigo, v.Valor)),
            .. naEmpresa.Select(v => new ValorGravado(EscopoParametro.Empresa, v.Codigo, v.Valor)),
        ];
    }

    public void AdicionarDefinicao(ParametroDefinicao definicao) => contexto.Set<ParametroDefinicao>().Add(definicao);

    public void Remover(ParametroValor valor) => contexto.Set<ParametroValor>().Remove(valor);

    public Task<ParametroValor?> ObterValorEmpresaAsync(Guid definicaoId, Guid empresaId, CancellationToken ct) =>
        contexto.Set<ParametroValor>().SingleOrDefaultAsync(
            v => v.DefinicaoId == definicaoId && v.Escopo == EscopoParametro.Empresa && v.EscopoId == empresaId, ct);

    public void Adicionar(ParametroValor valor) => contexto.Set<ParametroValor>().Add(valor);
}
