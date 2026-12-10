using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

/// <summary>
/// Resultado de uma etapa do processo diário (research R8): <c>Executou</c> falso = outra instância estava na etapa (trava
/// <c>pg_try_advisory_xact_lock</c>) e este ciclo pulou; <c>Quantidade</c> = itens tratados.
/// </summary>
public sealed record ResultadoEtapa(bool Executou, int Quantidade)
{
    public static readonly ResultadoEtapa Pulou = new(false, 0);
}

/// <summary>
/// Etapa 1 do processo diário (FR-006): gera as faturas cuja data de geração (vencimento − antecedência, no fuso da
/// empresa) já chegou. <c>Agora</c> vem de quem chama (o worker passa o relógio; o teste, a data que quer simular).
/// </summary>
public sealed record GerarFaturasDoDiaCommand(DateTimeOffset Agora) : ICommand<ResultadoEtapa>;

public sealed class GerarFaturasDoDiaHandler(ICobrancaRepositorio repositorio, Faturamento faturamento)
    : ICommandHandler<GerarFaturasDoDiaCommand, ResultadoEtapa>
{
    /// <summary>A antecedência vai até 28 dias; a margem cobre o fuso das empresas.</summary>
    private const int _janelaDias = 30;

    public async Task<Result<ResultadoEtapa>> Handle(GerarFaturasDoDiaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await repositorio.TravarEtapaAsync("cobranca:gerar", ct).ConfigureAwait(false))
        {
            return Result<ResultadoEtapa>.Success(ResultadoEtapa.Pulou);
        }

        var ate = DateOnly.FromDateTime(command.Agora.UtcDateTime).AddDays(_janelaDias);
        var geradas = 0;
        foreach (var id in await repositorio.LicencasComVencimentoAteAsync(ate, ct).ConfigureAwait(false))
        {
            if (await repositorio.ObterLicencaAsync(id, ct).ConfigureAwait(false) is { } licenca
                && await repositorio.LerEmpresaAsync(licenca.EmpresaId, ct).ConfigureAwait(false) is { } empresa
                && await faturamento.GerarDoCicloAsync(empresa, licenca, command.Agora, ct).ConfigureAwait(false))
            {
                geradas++;
            }
        }

        return Result<ResultadoEtapa>.Success(new ResultadoEtapa(true, geradas));
    }
}

/// <summary>Etapa 2 (FR-014): fatura Aberta com vencimento antes de hoje (no fuso da empresa) passa a Vencida.</summary>
public sealed record MarcarVencidasCommand(DateTimeOffset Agora) : ICommand<ResultadoEtapa>;

/// <summary>Etapa 3 (FR-014): lembrete em D+1 e em D+<c>cobranca.lembreteDias</c>, uma vez cada.</summary>
public sealed record EnviarLembretesCommand(DateTimeOffset Agora) : ICommand<ResultadoEtapa>;

/// <summary>Etapa 4 (FR-015): vencida além da tolerância suspende a licença Ativa com motivo Inadimplencia.</summary>
public sealed record SuspenderInadimplentesCommand(DateTimeOffset Agora) : ICommand<ResultadoEtapa>;

/// <summary>Percorre as faturas de uma situação, com a empresa (e o "hoje" no fuso dela) já lida, uma vez por empresa.</summary>
internal static class PercursoFaturas
{
    /// <summary>Margem sobre a data UTC para cobrir os fusos à frente de UTC; o filtro fino é pelo "hoje" de cada empresa.</summary>
    private const int _margemDias = 2;

    internal static async Task<int> ParaCadaAsync(ICobrancaRepositorio repositorio, SituacaoFatura situacao, DateTimeOffset agora,
        Func<Fatura, Empresa, DateOnly, Task<bool>> acao, CancellationToken ct)
    {
        var empresas = new Dictionary<Guid, Empresa?>();
        var tratadas = 0;
        var limite = DateOnly.FromDateTime(agora.UtcDateTime).AddDays(_margemDias);
        foreach (var id in await repositorio.FaturasAsync(situacao, limite, ct).ConfigureAwait(false))
        {
            if (await repositorio.ObterFaturaAsync(id, ct).ConfigureAwait(false) is not { } fatura || fatura.Situacao != situacao)
            {
                continue;
            }

            if (!empresas.TryGetValue(fatura.EmpresaId, out var empresa))
            {
                empresa = await repositorio.LerEmpresaAsync(fatura.EmpresaId, ct).ConfigureAwait(false);
                empresas[fatura.EmpresaId] = empresa;
            }

            if (empresa is not null && await acao(fatura, empresa, Ciclos.Hoje(agora, empresa.FusoHorario)).ConfigureAwait(false))
            {
                tratadas++;
            }
        }

        return tratadas;
    }
}

public sealed class MarcarVencidasHandler(ICobrancaRepositorio repositorio) : ICommandHandler<MarcarVencidasCommand, ResultadoEtapa>
{
    public async Task<Result<ResultadoEtapa>> Handle(MarcarVencidasCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await repositorio.TravarEtapaAsync("cobranca:vencidas", ct).ConfigureAwait(false))
        {
            return Result<ResultadoEtapa>.Success(ResultadoEtapa.Pulou);
        }

        var marcadas = await PercursoFaturas.ParaCadaAsync(repositorio, SituacaoFatura.Aberta, command.Agora,
            (fatura, _, hoje) => Task.FromResult(fatura.MarcarVencida(hoje)), ct).ConfigureAwait(false);
        return Result<ResultadoEtapa>.Success(new ResultadoEtapa(true, marcadas));
    }
}

public sealed class EnviarLembretesHandler(ICobrancaRepositorio repositorio, Faturamento faturamento)
    : ICommandHandler<EnviarLembretesCommand, ResultadoEtapa>
{
    public async Task<Result<ResultadoEtapa>> Handle(EnviarLembretesCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await repositorio.TravarEtapaAsync("cobranca:lembretes", ct).ConfigureAwait(false))
        {
            return Result<ResultadoEtapa>.Success(ResultadoEtapa.Pulou);
        }

        var enviados = await PercursoFaturas.ParaCadaAsync(repositorio, SituacaoFatura.Vencida, command.Agora, async (fatura, empresa, hoje) =>
        {
            var dias = await faturamento.ParametroAsync(Faturamento.LembreteDias, empresa.Id, ct).ConfigureAwait(false);
            // O segundo lembrete cobre o primeiro: quem só roda em D+N não recebe os dois no mesmo dia.
            var enviar = hoje >= fatura.Vencimento.AddDays(dias)
                ? fatura.MarcarLembrete(Lembrete.Dias) | fatura.MarcarLembrete(Lembrete.Vencida)
                : hoje >= fatura.Vencimento.AddDays(1) && fatura.MarcarLembrete(Lembrete.Vencida);
            if (!enviar)
            {
                return false;
            }

            var tolerancia = await faturamento.ParametroAsync(Faturamento.Tolerancia, empresa.Id, ct).ConfigureAwait(false);
            await faturamento.AvisarAsync(empresa, para => ModelosEmailCobranca.Lembrete(para, empresa.Nome, fatura.Produto, fatura.Total,
                fatura.Vencimento, Inadimplencia.SuspensaoPrevistaEm(fatura.Vencimento, tolerancia), faturamento.UrlFaturas), ct).ConfigureAwait(false);
            return true;
        }, ct).ConfigureAwait(false);
        return Result<ResultadoEtapa>.Success(new ResultadoEtapa(true, enviados));
    }
}

/// <summary>
/// Mesmo caminho da suspensão do staff (FR-015): evento <c>ConfiguracaoTenantAlterada</c> pelo <see cref="AvisosProdutos"/> e
/// auditoria automática, sem usuário (ação do sistema). Já suspensa, cancelada ou trial não muda.
/// </summary>
public sealed class SuspenderInadimplentesHandler(ICobrancaRepositorio repositorio, Faturamento faturamento, AvisosProdutos avisos)
    : ICommandHandler<SuspenderInadimplentesCommand, ResultadoEtapa>
{
    public async Task<Result<ResultadoEtapa>> Handle(SuspenderInadimplentesCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await repositorio.TravarEtapaAsync("cobranca:suspender", ct).ConfigureAwait(false))
        {
            return Result<ResultadoEtapa>.Success(ResultadoEtapa.Pulou);
        }

        var suspensas = await PercursoFaturas.ParaCadaAsync(repositorio, SituacaoFatura.Vencida, command.Agora, async (fatura, empresa, hoje) =>
        {
            var tolerancia = await faturamento.ParametroAsync(Faturamento.Tolerancia, empresa.Id, ct).ConfigureAwait(false);
            if (!Inadimplencia.DeveSuspender(fatura.Vencimento, hoje, tolerancia)
                || await repositorio.ObterLicencaAsync(fatura.LicencaId, ct).ConfigureAwait(false) is not { Status: StatusLicenca.Ativa } licenca
                || !licenca.SuspenderPorInadimplencia(command.Agora).IsSuccess)
            {
                return false;
            }

            avisos.ConfiguracaoAlterada(licenca.EmpresaId, licenca.Produto);
            await faturamento.AvisarAsync(empresa, para => ModelosEmailCobranca.Suspensa(para, empresa.Nome, licenca.Produto, fatura.Total,
                faturamento.UrlFaturas), ct).ConfigureAwait(false);
            return true;
        }, ct).ConfigureAwait(false);
        return Result<ResultadoEtapa>.Success(new ResultadoEtapa(true, suspensas));
    }
}
