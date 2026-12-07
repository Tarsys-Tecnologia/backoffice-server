using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Parametros;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;

/// <summary>
/// Define o valor de um parâmetro para uma empresa (FR-019, FR-020). <see cref="Valor"/> é JSON (ex.: <c>"45"</c>, <c>"true"</c>).
/// É o caso Empresa de <c>PUT /api/v1/parametros/{chave}/valores/empresas/{empresaId}</c> (spec 007, R7), só do staff.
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

/// <summary>Parâmetro de módulo de produto licenciado grava <c>ConfiguracaoTenantAlterada</c> (spec 004, US4, research R12).</summary>
public sealed class DefinirValorParametroHandler(IParametroRepositorio repositorio, AvisosProdutos avisos, TimeProvider relogio)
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

        if (!await repositorio.EmpresaExisteAsync(command.EmpresaId, ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Empresa {command.EmpresaId} não encontrada.");
        }

        var agora = relogio.GetUtcNow();
        var existente = await repositorio.ObterValorEmpresaAsync(definicao.Id, command.EmpresaId, ct).ConfigureAwait(false);
        if (existente is not null)
        {
            if (existente.Alterar(definicao, command.Valor, agora) is { } erro)
            {
                return erro;
            }
        }
        else
        {
            var novo = ParametroValor.Criar(definicao, EscopoParametro.Empresa, command.EmpresaId, command.Valor, agora);
            if (!novo.IsSuccess)
            {
                return novo.Error!;
            }

            repositorio.Adicionar(novo.Value);
        }

        await avisos.ParametroAlteradoAsync(command.EmpresaId, definicao.Modulo, ct).ConfigureAwait(false);
        return Result<Unit>.Success(Unit.Value);
    }
}
