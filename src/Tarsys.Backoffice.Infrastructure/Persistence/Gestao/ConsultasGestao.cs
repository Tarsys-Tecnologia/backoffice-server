using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.CriarEmpresa;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>Leituras da Gestao: projeção direta para DTO, sem rastreamento (research R12 da 002).</summary>
public sealed class ConsultasGestao(GestaoDbContext contexto) : IConsultasGestao
{
    public async Task<PaginaDto<EmpresaResumoDto>> ListarEmpresasAsync(string? busca, string? status, int pagina, int tamanhoPagina,
        CancellationToken ct)
    {
        var empresas = contexto.Set<Empresa>().AsNoTracking();
        if (busca is not null)
        {
            var padrao = $"%{EscaparLike(busca)}%";
            empresas = empresas.Where(e => EF.Functions.ILike(e.Codigo, padrao, "\\") || EF.Functions.ILike(e.Nome, padrao, "\\"));
        }

        if (status is not null)
        {
            var situacao = Enum.Parse<StatusEmpresa>(status);
            empresas = empresas.Where(e => e.Status == situacao);
        }

        var total = await empresas.CountAsync(ct).ConfigureAwait(false);
        var itens = await empresas
            .OrderBy(e => e.Nome).ThenBy(e => e.Codigo)
            .Skip((pagina - 1) * tamanhoPagina).Take(tamanhoPagina)
            .Select(e => new
            {
                e.Id,
                e.Codigo,
                e.Nome,
                e.NomeFantasia,
                e.Status,
                UnidadesAtivas = e.Unidades.Count(u => u.Ativa),
            })
            .ToListAsync(ct).ConfigureAwait(false);

        return new PaginaDto<EmpresaResumoDto>(
            itens.ConvertAll(e => new EmpresaResumoDto(e.Id, e.Codigo, e.Nome, e.NomeFantasia, e.Status.ToString(), e.UnidadesAtivas)),
            total, pagina, tamanhoPagina);
    }

    public async Task<EmpresaDetalheDto?> ObterEmpresaAsync(Guid id, CancellationToken ct)
    {
        var empresa = await contexto.Set<Empresa>().AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new
            {
                e.Id,
                e.Codigo,
                e.Nome,
                e.NomeFantasia,
                e.Documento,
                e.ContatoNome,
                e.ContatoEmail,
                e.ContatoTelefone,
                e.FusoHorario,
                e.Segmento,
                e.Status,
                e.CriadaEm,
                e.Versao,
                Unidades = e.Unidades.OrderBy(u => u.CriadaEm).ThenBy(u => u.Nome)
                    .Select(u => new UnidadeDto(u.Id, u.Nome, u.Ativa)).ToList(),
            })
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return null;
        }

        var licencas = await (
                from l in contexto.Set<Licenca>().AsNoTracking()
                where l.EmpresaId == id
                join p in contexto.Set<Plano>().AsNoTracking() on l.PlanoId equals p.Id into planos
                from p in planos.DefaultIfEmpty()
                orderby l.Produto, l.CriadaEm descending
                select new
                {
                    l.Id,
                    l.Produto,
                    l.Plano,
                    l.Status,
                    l.ValidaDe,
                    l.ValidaAte,
                    l.Versao,
                    l.PlanoId,
                    l.LimitesSobrescritos,
                    l.ProximoVencimento,
                    l.Isenta,
                    l.IsentaAte,
                    l.MotivoSuspensao,
                    PlanoNome = p == null ? null : p.Nome,
                    LimitesDoPlano = p == null ? null : p.Limites,
                })
            .ToListAsync(ct).ConfigureAwait(false);

        return new EmpresaDetalheDto(
            empresa.Id, empresa.Codigo, empresa.Nome, empresa.NomeFantasia, empresa.Documento,
            new ContatoDto(empresa.ContatoNome, empresa.ContatoEmail, empresa.ContatoTelefone),
            empresa.FusoHorario, empresa.Segmento, empresa.Status.ToString(), empresa.CriadaEm, empresa.Unidades,
            licencas.ConvertAll(l => new LicencaDto(l.Id, l.Produto, l.Plano, l.Status.ToString(), l.ValidaDe, l.ValidaAte, Texto(l.Versao),
                l.PlanoId, l.PlanoNome, l.LimitesSobrescritos,
                CatalogoLimites.Efetivos(l.LimitesDoPlano ?? new SortedDictionary<string, int>(StringComparer.Ordinal), l.LimitesSobrescritos),
                l.ProximoVencimento, l.Isenta, l.IsentaAte, l.MotivoSuspensao?.ToString())),
            Texto(empresa.Versao));
    }

    public async Task<IReadOnlyList<ProdutoDto>> ListarProdutosAsync(CancellationToken ct) =>
        await contexto.Set<ProdutoTarsys>().AsNoTracking()
            .OrderBy(p => p.Codigo)
            .Select(p => new ProdutoDto(p.Codigo, p.Nome, p.Licenciavel))
            .ToListAsync(ct).ConfigureAwait(false);

    private static string Texto(uint versao) => versao.ToString(CultureInfo.InvariantCulture);

    /// <summary>A busca é texto, não padrão: <c>%</c>, <c>_</c> e <c>\</c> valem como eles mesmos.</summary>
    private static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);
}
