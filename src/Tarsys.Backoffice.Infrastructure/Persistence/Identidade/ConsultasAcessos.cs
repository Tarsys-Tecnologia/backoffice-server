using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>Leitura dos acessos de uma empresa, sem rastreamento (API do staff).</summary>
public sealed class ConsultasAcessos(IdentidadeDbContext contexto) : IConsultasAcessos
{
    public async Task<IReadOnlyList<AcessoResumoDto>> ListarAsync(Guid empresaId, string? situacao, string? busca, CancellationToken ct)
    {
        var consulta = from a in contexto.Set<Acesso>().AsNoTracking()
                       join p in contexto.Set<Pessoa>().AsNoTracking() on a.PessoaId equals p.Id
                       where a.EmpresaId == empresaId
                       select new { Acesso = a, Pessoa = p };
        if (Enum.TryParse<SituacaoAcesso>(situacao, out var filtro))
        {
            consulta = consulta.Where(x => x.Acesso.Situacao == filtro);
        }

        if (busca is not null)
        {
            var padrao = $"%{busca.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal)}%";
            consulta = consulta.Where(x => EF.Functions.ILike(x.Pessoa.Nome, padrao, "\\") || EF.Functions.ILike(x.Acesso.Usuario, padrao, "\\"));
        }

        var linhas = await consulta.OrderBy(x => x.Pessoa.Nome).ToListAsync(ct).ConfigureAwait(false);
        return linhas.ConvertAll(x => new AcessoResumoDto(x.Acesso.Id, x.Pessoa.Nome, x.Acesso.Usuario, x.Pessoa.Email,
            x.Acesso.Cargo.ToString(), x.Acesso.Situacao.ToString(), x.Acesso.Produtos));
    }

    public async Task<AcessoDetalheDto?> ObterAsync(Guid empresaId, Guid acessoId, DateTimeOffset agora, CancellationToken ct)
    {
        var linha = await (from a in contexto.Set<Acesso>().AsNoTracking()
                           join p in contexto.Set<Pessoa>().AsNoTracking() on a.PessoaId equals p.Id
                           where a.Id == acessoId && a.EmpresaId == empresaId
                           select new { Acesso = a, Pessoa = p }).SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return linha is null
            ? null
            : new AcessoDetalheDto(linha.Acesso.Id, linha.Pessoa.Nome, linha.Acesso.Usuario, linha.Pessoa.Email, linha.Acesso.Cargo.ToString(),
                linha.Acesso.Situacao.ToString(), linha.Acesso.Produtos, linha.Acesso.Unidades, linha.Pessoa.DoisFatoresLigado,
                linha.Pessoa.Bloqueada(agora), linha.Pessoa.SenhaProvisoriaAte, linha.Acesso.Versao.ToString(CultureInfo.InvariantCulture));
    }
}
