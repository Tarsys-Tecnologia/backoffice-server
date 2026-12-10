using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;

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
