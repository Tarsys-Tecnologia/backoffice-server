using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;

namespace Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

/// <summary>
/// O que o gateway disse de uma cobrança, já consultado nele (o corpo do aviso nunca é a prova, R7). Cobrança desconhecida
/// não faz nada.
/// </summary>
public sealed record RegistrarPagamentoGatewayCommand(SituacaoCobrancaGateway Situacao) : ICommand<Unit>;

/// <summary>Etapa 5 do processo diário (FR-012): consulta as cobranças pendentes e registra o que o aviso não trouxe.</summary>
public sealed record ConciliarCobrancasCommand(DateTimeOffset Agora) : ICommand<ResultadoEtapa>;

public sealed class RegistrarPagamentoGatewayHandler(ICobrancaRepositorio repositorio, IGatewayPagamento gateway, Faturamento faturamento,
    TimeProvider relogio) : ICommandHandler<RegistrarPagamentoGatewayCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RegistrarPagamentoGatewayCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.FaturaDaCobrancaAsync(gateway.Provedor, command.Situacao.IdExterno, ct).ConfigureAwait(false) is { } fatura)
        {
            await faturamento.AplicarSituacaoGatewayAsync(fatura, gateway.Provedor, command.Situacao, relogio.GetUtcNow(), ct).ConfigureAwait(false);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}

/// <summary>Uma falha do gateway numa cobrança não derruba o ciclo: ela fica para a próxima rodada.</summary>
public sealed class ConciliarCobrancasHandler(ICobrancaRepositorio repositorio, IGatewayPagamento gateway, Faturamento faturamento)
    : ICommandHandler<ConciliarCobrancasCommand, ResultadoEtapa>
{
    /// <summary>Teto de faturas consultadas por ciclo, para não estourar a cota do gateway.</summary>
    private const int _maximoPorCiclo = 200;

    public async Task<Result<ResultadoEtapa>> Handle(ConciliarCobrancasCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await repositorio.TravarEtapaAsync("cobranca:conciliar", ct).ConfigureAwait(false))
        {
            return Result<ResultadoEtapa>.Success(ResultadoEtapa.Pulou);
        }

        var consultadas = 0;
        foreach (var id in await repositorio.FaturasComCobrancaPendenteAsync(_maximoPorCiclo, ct).ConfigureAwait(false))
        {
            if (await repositorio.ObterFaturaAsync(id, ct).ConfigureAwait(false) is not { } fatura)
            {
                continue;
            }

            foreach (var cobranca in fatura.Cobrancas.Where(c => c.Situacao == SituacaoCobranca.Pendente).ToList())
            {
                var situacao = await gateway.ConsultarAsync(cobranca.IdExterno, ct).ConfigureAwait(false);
                if (situacao is { IsSuccess: true, Value: { } atual })
                {
                    consultadas++;
                    await faturamento.AplicarSituacaoGatewayAsync(fatura, gateway.Provedor, atual, command.Agora, ct).ConfigureAwait(false);
                }
            }

            fatura.ExpirarCobrancas(command.Agora);
        }

        return Result<ResultadoEtapa>.Success(new ResultadoEtapa(true, consultadas));
    }
}
