using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Empresas.Unidades;

/// <summary>Inclui unidade ativa na empresa (US3, FR-005).</summary>
public sealed record IncluirUnidadeCommand(Guid EmpresaId, string Nome) : ICommand<Guid>;

public sealed record RenomearUnidadeCommand(Guid EmpresaId, Guid UnidadeId, string Nome) : ICommand<Unit>;

public enum AcaoUnidade
{
    Desativar,
    Reativar,
}

/// <summary>Desativa ou reativa; a empresa sempre fica com ao menos uma unidade ativa.</summary>
public sealed record MudarUnidadeCommand(Guid EmpresaId, Guid UnidadeId, AcaoUnidade Acao) : ICommand<Unit>;

internal static class Unidades
{
    internal static Error EmpresaNaoEncontrada(Guid id) => new(Error.Codigos.NaoEncontrado, $"Empresa {id} não encontrada.");

    /// <summary>Sucesso avisa cada produto licenciado (spec 004, US4); erro não grava evento.</summary>
    internal static async Task<Result<Unit>> ResultadoAsync(Error? erro, Guid empresaId, AvisosProdutos avisos, CancellationToken ct)
    {
        if (erro is not null)
        {
            return erro;
        }

        await avisos.ConfiguracaoAlteradaAsync(empresaId, ct).ConfigureAwait(false);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>
    /// <c>MaxUnidades</c> ao criar ou reativar (spec 007, FR-020, Q6): vale o menor entre as licenças não canceladas; nenhuma com
    /// limite = sem limite. A empresa já vem travada (<c>FOR UPDATE</c> no repositório), então duas inclusões não passam juntas.
    /// </summary>
    internal static async Task<Error?> ConferirVagaAsync(Empresa empresa, IGestaoConsulta gestao, IRegistroCasoDeUso registro, CancellationToken ct)
    {
        var limites = await gestao.LimitesAsync(empresa.Id, ct).ConfigureAwait(false);
        var maximos = limites.Values.Select(l => l.MaxUnidades).OfType<int>().ToList();
        if (maximos.Count == 0)
        {
            return null;
        }

        var maximo = maximos.Min();
        var ativas = empresa.Unidades.Count(u => u.Ativa);
        if (ativas + 1 <= maximo)
        {
            return null;
        }

        registro.LimiteAtingido(empresa.Id, "MaxUnidades", "unidades", maximo, ativas);
        var mensagem = $"A licença permite {maximo} unidade(s) ativa(s). Desative uma unidade ou peça um limite maior.";
        return new Error(Error.Codigos.LimiteLicencaAtingido, mensagem)
        {
            Campos = new Dictionary<string, string[]> { ["unidades"] = [mensagem] },
        };
    }
}

public sealed class IncluirUnidadeValidator : AbstractValidator<IncluirUnidadeCommand>
{
    public IncluirUnidadeValidator() => RuleFor(x => x.Nome).NotEmpty().MaximumLength(100);
}

public sealed class RenomearUnidadeValidator : AbstractValidator<RenomearUnidadeCommand>
{
    public RenomearUnidadeValidator() => RuleFor(x => x.Nome).NotEmpty().MaximumLength(100);
}

public sealed class IncluirUnidadeHandler(
    IEmpresaRepositorio repositorio,
    AvisosProdutos avisos,
    IGestaoConsulta gestao,
    IRegistroCasoDeUso registro,
    TimeProvider relogio) : ICommandHandler<IncluirUnidadeCommand, Guid>
{
    public async Task<Result<Guid>> Handle(IncluirUnidadeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterAsync(command.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Unidades.EmpresaNaoEncontrada(command.EmpresaId);
        }

        if (await Unidades.ConferirVagaAsync(empresa, gestao, registro, ct).ConfigureAwait(false) is { } semVaga)
        {
            return semVaga;
        }

        var unidade = empresa.IncluirUnidade(command.Nome, relogio.GetUtcNow());
        if (!unidade.IsSuccess)
        {
            return unidade.Error!;
        }

        await avisos.ConfiguracaoAlteradaAsync(empresa.Id, ct).ConfigureAwait(false);
        return Result<Guid>.Success(unidade.Value.Id);
    }
}

public sealed class RenomearUnidadeHandler(IEmpresaRepositorio repositorio, AvisosProdutos avisos) : ICommandHandler<RenomearUnidadeCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RenomearUnidadeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await repositorio.ObterAsync(command.EmpresaId, ct).ConfigureAwait(false) is { } empresa
            ? await Unidades.ResultadoAsync(empresa.RenomearUnidade(command.UnidadeId, command.Nome), empresa.Id, avisos, ct).ConfigureAwait(false)
            : Unidades.EmpresaNaoEncontrada(command.EmpresaId);
    }
}

public sealed class MudarUnidadeHandler(IEmpresaRepositorio repositorio, AvisosProdutos avisos, IGestaoConsulta gestao, IRegistroCasoDeUso registro)
    : ICommandHandler<MudarUnidadeCommand, Unit>
{
    public async Task<Result<Unit>> Handle(MudarUnidadeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterAsync(command.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Unidades.EmpresaNaoEncontrada(command.EmpresaId);
        }

        // Reativar uma unidade desativada ocupa vaga (spec 007, FR-020).
        if (command.Acao == AcaoUnidade.Reativar
            && empresa.Unidades.Any(u => u.Id == command.UnidadeId && !u.Ativa)
            && await Unidades.ConferirVagaAsync(empresa, gestao, registro, ct).ConfigureAwait(false) is { } semVaga)
        {
            return semVaga;
        }

        var erro = command.Acao == AcaoUnidade.Desativar
            ? empresa.DesativarUnidade(command.UnidadeId)
            : empresa.ReativarUnidade(command.UnidadeId);
        return await Unidades.ResultadoAsync(erro, empresa.Id, avisos, ct).ConfigureAwait(false);
    }
}
