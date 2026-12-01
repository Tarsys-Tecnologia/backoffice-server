using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Parametros;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;

/// <summary>
/// Define o valor de um parâmetro para uma empresa (FR-019, FR-020). <see cref="Valor"/> é JSON (ex.: <c>"45"</c>, <c>"true"</c>).
/// Sem endpoint na 001: o endpoint do staff entra na 002 ou na 007, exigindo cargo StaffTarsys para os <c>auth.*</c> (Art. IV).
/// </summary>
public sealed record DefinirValorParametroCommand(string Chave, Guid EmpresaId, string Valor) : ICommand<Unit>;

public sealed class DefinirValorParametroValidator : AbstractValidator<DefinirValorParametroCommand>
{
    public DefinirValorParametroValidator()
    {
        RuleFor(x => x.Chave).NotEmpty().MaximumLength(150);
        RuleFor(x => x.EmpresaId).NotEmpty();
        RuleFor(x => x.Valor).NotEmpty();
    }
}

public sealed class DefinirValorParametroHandler(IParametroRepositorio repositorio, TimeProvider relogio)
    : ICommandHandler<DefinirValorParametroCommand, Unit>
{
    public async Task<Result<Unit>> Handle(DefinirValorParametroCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var definicao = await repositorio.ObterDefinicaoAsync(command.Chave, ct).ConfigureAwait(false);
        if (definicao is null)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Parâmetro {command.Chave} não existe.");
        }

        var agora = relogio.GetUtcNow();
        var existente = await repositorio.ObterValorEmpresaAsync(definicao.Id, command.EmpresaId, ct).ConfigureAwait(false);
        if (existente is not null)
        {
            return existente.Alterar(definicao, command.Valor, agora) is { } erro ? erro : Result<Unit>.Success(Unit.Value);
        }

        var novo = ParametroValor.Criar(definicao, EscopoParametro.Empresa, command.EmpresaId, command.Valor, agora);
        if (!novo.IsSuccess)
        {
            return novo.Error!;
        }

        repositorio.Adicionar(novo.Value);
        return Result<Unit>.Success(Unit.Value);
    }
}
