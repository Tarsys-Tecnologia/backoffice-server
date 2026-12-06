using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>Leitura dos acessos de uma empresa, sem rastreamento (API do staff e área "Minha empresa").</summary>
public sealed class ConsultasAcessos(IdentidadeDbContext contexto) : IConsultasAcessos
{
    /// <summary>Com inicializador (não construtor) para o EF continuar traduzindo os filtros sobre a projeção.</summary>
    private sealed class Linha
    {
        public required Acesso Acesso { get; init; }

        public required Pessoa Pessoa { get; init; }
    }

    public async Task<IReadOnlyList<AcessoResumoDto>> ListarAsync(Guid empresaId, string? situacao, string? busca, CancellationToken ct)
    {
        var consulta = Filtrar(DaEmpresa(empresaId), situacao, busca);
        var linhas = await consulta.OrderBy(x => x.Pessoa.Nome).ToListAsync(ct).ConfigureAwait(false);
        return linhas.ConvertAll(x => new AcessoResumoDto(x.Acesso.Id, x.Pessoa.Nome, x.Acesso.Usuario, x.Pessoa.Email,
            x.Acesso.Cargo.ToString(), x.Acesso.Situacao.ToString(), x.Acesso.Produtos));
    }

    public async Task<(IReadOnlyList<AcessoItemDto> Itens, int Total)> ListarPaginaAsync(Guid empresaId, FiltroAcessos filtro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = Filtrar(DaEmpresa(empresaId), filtro.Situacao, filtro.Busca);
        var unidades = contexto.Set<AcessoUnidade>().AsNoTracking();
        if (filtro.UnidadeId is { } unidadeId)
        {
            consulta = consulta.Where(x => unidades.Any(u => u.AcessoId == x.Acesso.Id && u.UnidadeId == unidadeId));
        }

        // Alcance do Gerente no SQL (research R3): só Colaborador com ao menos uma unidade dele.
        if (filtro.SoColaboradoresDasUnidades is { } doGerente)
        {
            var lista = doGerente.ToList();
            consulta = consulta.Where(x => x.Acesso.Cargo == Cargo.Colaborador
                                           && unidades.Any(u => u.AcessoId == x.Acesso.Id && lista.Contains(u.UnidadeId)));
        }

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var linhas = await consulta.OrderBy(x => x.Pessoa.Nome).ThenBy(x => x.Acesso.Id)
            .Skip((filtro.Pagina - 1) * filtro.TamanhoPagina).Take(filtro.TamanhoPagina)
            .ToListAsync(ct).ConfigureAwait(false);
        return (linhas.ConvertAll(x => new AcessoItemDto(x.Acesso.Id, x.Pessoa.Nome, x.Acesso.Usuario, x.Pessoa.Email, x.Acesso.Cargo.ToString(),
            x.Acesso.Unidades, x.Acesso.Produtos, x.Acesso.Situacao.ToString(), x.Acesso.Versao.ToString(CultureInfo.InvariantCulture))), total);
    }

    public async Task<IReadOnlyDictionary<string, int>> ContarPorProdutoAsync(Guid empresaId, CancellationToken ct) =>
        await (from p in contexto.Set<AcessoProduto>().AsNoTracking()
               join a in contexto.Set<Acesso>().IgnoreAutoIncludes().AsNoTracking() on p.AcessoId equals a.Id
               where a.EmpresaId == empresaId && a.Situacao != SituacaoAcesso.Desativado
               group p by p.Produto into g
               select new { Produto = g.Key, Quantidade = g.Count() })
            .ToDictionaryAsync(x => x.Produto, x => x.Quantidade, StringComparer.Ordinal, ct).ConfigureAwait(false);

    public async Task<AcessoDetalheDto?> ObterAsync(Guid empresaId, Guid acessoId, DateTimeOffset agora, CancellationToken ct)
    {
        var linha = await DaEmpresa(empresaId).Where(x => x.Acesso.Id == acessoId).SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return linha is null
            ? null
            : new AcessoDetalheDto(linha.Acesso.Id, linha.Pessoa.Nome, linha.Acesso.Usuario, linha.Pessoa.Email, linha.Acesso.Cargo.ToString(),
                linha.Acesso.Situacao.ToString(), linha.Acesso.Produtos, linha.Acesso.Unidades, linha.Pessoa.DoisFatoresLigado,
                linha.Pessoa.Bloqueada(agora), linha.Pessoa.SenhaProvisoriaAte, linha.Acesso.Versao.ToString(CultureInfo.InvariantCulture));
    }

    private IQueryable<Linha> DaEmpresa(Guid empresaId) =>
        from a in contexto.Set<Acesso>().AsNoTracking()
        join p in contexto.Set<Pessoa>().AsNoTracking() on a.PessoaId equals p.Id
        where a.EmpresaId == empresaId
        select new Linha { Acesso = a, Pessoa = p };

    private static IQueryable<Linha> Filtrar(IQueryable<Linha> consulta, string? situacao, string? busca)
    {
        if (Enum.TryParse<SituacaoAcesso>(situacao, out var filtro))
        {
            consulta = consulta.Where(x => x.Acesso.Situacao == filtro);
        }

        if (busca is not null)
        {
            var padrao = $"%{busca.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal)}%";
            consulta = consulta.Where(x => EF.Functions.ILike(x.Pessoa.Nome, padrao, "\\") || EF.Functions.ILike(x.Acesso.Usuario, padrao, "\\"));
        }

        return consulta;
    }
}
