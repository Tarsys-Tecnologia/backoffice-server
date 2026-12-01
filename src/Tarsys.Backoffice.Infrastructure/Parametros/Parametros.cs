using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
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

    public Task<ParametroValor?> ObterValorEmpresaAsync(Guid definicaoId, Guid empresaId, CancellationToken ct) =>
        contexto.Set<ParametroValor>().SingleOrDefaultAsync(
            v => v.DefinicaoId == definicaoId && v.Escopo == EscopoParametro.Empresa && v.EscopoId == empresaId, ct);

    public void Adicionar(ParametroValor valor) => contexto.Set<ParametroValor>().Add(valor);
}
