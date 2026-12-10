using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

/// <summary>
/// Liga a cobrança de uma licença Ativa anterior à 008 (research R17): grava o ciclo com o primeiro vencimento escolhido pelo
/// staff; a primeira fatura nasce na data de geração, pelo processo diário.
/// </summary>
public sealed record IniciarCobrancaCommand(Guid LicencaId, DateOnly? PrimeiroVencimento) : ICommand<Unit>;

public sealed class IniciarCobrancaValidator : AbstractValidator<IniciarCobrancaCommand>
{
    public IniciarCobrancaValidator() =>
        RuleFor(x => x.PrimeiroVencimento).NotNull().WithMessage("Informe a data do primeiro vencimento.");
}

public sealed class IniciarCobrancaHandler(ICobrancaRepositorio repositorio, Faturamento faturamento, TimeProvider relogio)
    : ICommandHandler<IniciarCobrancaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(IniciarCobrancaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterLicencaAsync(command.LicencaId, ct).ConfigureAwait(false) is not { } licenca
            || await repositorio.LerEmpresaAsync(licenca.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return RegrasCobranca.LicencaNaoEncontrada(command.LicencaId);
        }

        var primeiro = command.PrimeiroVencimento!.Value;
        var hoje = Ciclos.Hoje(relogio.GetUtcNow(), empresa.FusoHorario);
        if (primeiro < hoje)
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["primeiroVencimento"] = ["O primeiro vencimento não pode ser no passado."] });
        }

        if (licenca.Status != StatusLicenca.Ativa || licenca.DiaVencimento is not null)
        {
            return new Error(Error.Codigos.Conflito, "A cobrança só começa numa licença Ativa que ainda não tem ciclo.");
        }

        if (await faturamento.MensalidadeAsync(licenca, ct).ConfigureAwait(false) is not { } conta)
        {
            return RegrasCobranca.SemPlano();
        }

        if (!conta.Cobravel)
        {
            return new Error(Error.Codigos.RegraNegocio, "A mensalidade desta licença é zero: defina o preço do plano antes.");
        }

        if (licenca.EstaIsenta(hoje))
        {
            return new Error(Error.Codigos.RegraNegocio, "A licença está isenta de cobrança.");
        }

        return Faturamento.ConferirDocumento(empresa) is { } semDocumento ? semDocumento : licenca.IniciarCiclo(primeiro.Day, primeiro);
    }
}
