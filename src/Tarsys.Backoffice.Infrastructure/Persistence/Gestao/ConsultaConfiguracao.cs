using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Gestao.Features.Configuracao;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Gestao;

/// <summary>
/// Monta a configuração da empresa para um produto (spec 004, research R3, R5, R12; spec 007, R11) por projeções sem
/// rastreamento: módulos e limites efetivos do plano da licença escolhida. A ordem é feita em memória, ordinal, para o ETag
/// não depender da collation do banco.
/// </summary>
public sealed class ConsultaConfiguracao(GestaoDbContext contexto) : IConsultaConfiguracao
{

    public async Task<ConteudoConfiguracao?> ObterAsync(Guid tenantId, string produto, CancellationToken ct)
    {
        var empresa = await contexto.Set<Empresa>().AsNoTracking()
            .Where(e => e.Id == tenantId)
            .Select(e => new
            {
                e.Codigo,
                e.Nome,
                e.FusoHorario,
                e.Status,
                Unidades = e.Unidades.Select(u => new UnidadeConfiguracaoDto(u.Id, u.Nome, u.Ativa)).ToList(),
            })
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return null;
        }

        // A vigente (não cancelada) vence; só com canceladas, vale a mais recente (FR-005).
        var licenca = await contexto.Set<Licenca>().AsNoTracking()
            .Where(l => l.EmpresaId == tenantId && l.Produto == produto)
            .OrderBy(l => l.Status == StatusLicenca.Cancelada).ThenByDescending(l => l.CriadaEm).ThenByDescending(l => l.Id)
            .Select(l => new { Dto = new LicencaConfiguracaoDto(l.Status.ToString(), l.Plano, l.ValidaDe, l.ValidaAte), l.PlanoId, l.LimitesSobrescritos })
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (licenca is null)
        {
            return null;
        }

        var efetivo = new EfetivoDaEmpresa(contexto);

        return new ConteudoConfiguracao(
            tenantId,
            produto,
            new EmpresaConfiguracaoDto(empresa.Codigo, empresa.Nome, empresa.FusoHorario, empresa.Status == StatusEmpresa.Ativa),
            licenca.Dto,
            await efetivo.ModulosAsync(tenantId, licenca.PlanoId, produto, ct).ConfigureAwait(false),
            await efetivo.LimitesAsync(licenca.PlanoId, licenca.LimitesSobrescritos, ct).ConfigureAwait(false),
            await ParametrosAsync(tenantId, produto, ct).ConfigureAwait(false),
            [.. empresa.Unidades.OrderBy(u => u.Nome, StringComparer.Ordinal).ThenBy(u => u.Id)]);
    }

    /// <summary>Prefixo dos módulos do produto (catálogo da research R5).</summary>
    public static string PrefixoModulo(string produto) => Plano.PrefixoModulo(produto);

    /// <summary>Definições de módulo do produto com o valor resolvido: Empresa → Sistema (research R12).</summary>
    private async Task<IReadOnlyList<ParametroConfiguracaoDto>> ParametrosAsync(Guid tenantId, string produto, CancellationToken ct)
    {
        var prefixo = PrefixoModulo(produto);
        var definicoes = await contexto.Set<ParametroDefinicao>().AsNoTracking()
            .Where(d => d.Modulo.StartsWith(prefixo))
            .ToListAsync(ct).ConfigureAwait(false);
        if (definicoes.Count == 0)
        {
            return [];
        }

        var ids = definicoes.Select(d => d.Id).ToList();
        var valores = await contexto.Set<ParametroValor>().AsNoTracking()
            .Where(v => v.Escopo == EscopoParametro.Empresa && v.EscopoId == tenantId && ids.Contains(v.DefinicaoId))
            .ToDictionaryAsync(v => v.DefinicaoId, v => v.Valor, ct).ConfigureAwait(false);

        return [.. definicoes
            .OrderBy(d => d.Chave, StringComparer.Ordinal)
            .Select(d => new ParametroConfiguracaoDto(
                d.Chave,
                Json(valores.GetValueOrDefault(d.Id) ?? d.ValorPadrao),
                [.. d.EscoposPermitidos.Select(NomeNoContrato)]))];
    }

    private static string NomeNoContrato(EscopoParametro escopo) =>
        escopo == EscopoParametro.Empresa ? "Tenant" : escopo.ToString();

    private static JsonElement Json(string valor)
    {
        using var documento = JsonDocument.Parse(valor);
        return documento.RootElement.Clone();
    }
}
