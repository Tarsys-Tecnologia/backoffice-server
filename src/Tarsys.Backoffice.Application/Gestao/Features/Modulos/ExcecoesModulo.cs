using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Features.Planos;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Modulos;

/// <summary>Escrita e leitura das exceções de módulo (porta; implementação na Infrastructure, spec 007, R5).</summary>
public interface IExcecaoModuloRepositorio
{
    Task<bool> EmpresaExisteAsync(Guid empresaId, CancellationToken ct);

    Task<Modulo?> ObterModuloAsync(string codigo, CancellationToken ct);

    /// <summary>Módulos do catálogo do produto, na ordem do catálogo.</summary>
    Task<IReadOnlyList<Modulo>> ModulosDoProdutoAsync(string produto, CancellationToken ct);

    /// <summary>Módulos do plano da licença não cancelada mais recente do produto; nulo se a empresa não tem licença não cancelada dele.</summary>
    Task<IReadOnlyList<string>?> ModulosDoPlanoAsync(Guid empresaId, string produto, CancellationToken ct);

    /// <summary>A exceção rastreada, para alterar ou remover.</summary>
    Task<ModuloEmpresa?> ObterAsync(Guid empresaId, string modulo, CancellationToken ct);

    /// <summary>Exceções da empresa nos módulos do produto, sem rastreio.</summary>
    Task<IReadOnlyList<(string Modulo, bool Ligado)>> DoProdutoAsync(Guid empresaId, string produto, CancellationToken ct);

    void Adicionar(ModuloEmpresa excecao);

    void Remover(ModuloEmpresa excecao);
}

/// <summary>Módulo do produto na empresa: situação efetiva e de onde ela vem (spec 007, FR-012).</summary>
public sealed record ModuloEmpresaDto(string Codigo, string Nome, bool Ligado, string Origem);

/// <summary>Cria ou substitui a exceção (FR-011); evento só se o efetivo mudou (R10).</summary>
public sealed record DefinirExcecaoModuloCommand(Guid EmpresaId, string Modulo, bool? Ligado) : ICommand<Unit>;

/// <summary>Remove a exceção; vale de novo o plano. Idempotente.</summary>
public sealed record RemoverExcecaoModuloCommand(Guid EmpresaId, string Modulo) : ICommand<Unit>;

public sealed record ListarModulosEmpresaQuery(Guid EmpresaId, string Produto) : IQuery<IReadOnlyList<ModuloEmpresaDto>>;

internal static class RegrasExcecao
{
    internal static Error EmpresaNaoEncontrada(Guid id) => new(Error.Codigos.NaoEncontrado, $"Empresa {id} não encontrada.");

    internal static Error SemLicenca(string produto) =>
        new(Error.Codigos.RegraNegocio, $"A empresa não tem licença ativa do {produto}; a exceção de módulo vale por cima do plano dela.");

    /// <summary>Plano, ForaDoPlano, LigadoPorExcecao ou DesligadoPorExcecao (contrato da 007).</summary>
    internal static string Origem(bool noPlano, bool? excecao) => excecao switch
    {
        true => "LigadoPorExcecao",
        false => "DesligadoPorExcecao",
        null => noPlano ? "Plano" : "ForaDoPlano",
    };
}

public sealed class DefinirExcecaoModuloValidator : AbstractValidator<DefinirExcecaoModuloCommand>
{
    public DefinirExcecaoModuloValidator()
    {
        RuleFor(x => x.Modulo).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Ligado).NotNull();
    }
}

public sealed class RemoverExcecaoModuloValidator : AbstractValidator<RemoverExcecaoModuloCommand>
{
    public RemoverExcecaoModuloValidator() => RuleFor(x => x.Modulo).NotEmpty().MaximumLength(50);
}

public sealed class ListarModulosEmpresaValidator : AbstractValidator<ListarModulosEmpresaQuery>
{
    public ListarModulosEmpresaValidator(ICatalogoProdutos catalogo) =>
        RuleFor(x => x.Produto).MustAsync((p, ct) => catalogo.DeClienteAsync(p, ct)).WithMessage(RegrasPlano.MensagemProduto);
}

public sealed class DefinirExcecaoModuloHandler(IExcecaoModuloRepositorio repositorio, AvisosProdutos avisos, TimeProvider relogio)
    : ICommandHandler<DefinirExcecaoModuloCommand, Unit>
{
    public async Task<Result<Unit>> Handle(DefinirExcecaoModuloCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await repositorio.EmpresaExisteAsync(command.EmpresaId, ct).ConfigureAwait(false))
        {
            return RegrasExcecao.EmpresaNaoEncontrada(command.EmpresaId);
        }

        if (await repositorio.ObterModuloAsync(command.Modulo, ct).ConfigureAwait(false) is not { } modulo)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Módulo {command.Modulo} não encontrado.");
        }

        if (await repositorio.ModulosDoPlanoAsync(command.EmpresaId, modulo.Produto, ct).ConfigureAwait(false) is not { } doPlano)
        {
            return RegrasExcecao.SemLicenca(modulo.Produto);
        }

        var ligado = command.Ligado ?? false; // o validator garante o valor
        var agora = relogio.GetUtcNow();
        var existente = await repositorio.ObterAsync(command.EmpresaId, modulo.Codigo, ct).ConfigureAwait(false);
        var antes = existente?.Ligado ?? doPlano.Contains(modulo.Codigo, StringComparer.Ordinal);
        if (existente is null)
        {
            var nova = ModuloEmpresa.Definir(command.EmpresaId, modulo.Codigo, ligado, agora);
            if (!nova.IsSuccess)
            {
                return nova.Error!;
            }

            repositorio.Adicionar(nova.Value);
        }
        else if (existente.Alterar(ligado, agora) is { IsSuccess: false } recusa)
        {
            return recusa.Error!;
        }

        if (antes != ligado)
        {
            avisos.ConfiguracaoAlterada(command.EmpresaId, modulo.Produto);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class RemoverExcecaoModuloHandler(IExcecaoModuloRepositorio repositorio, AvisosProdutos avisos)
    : ICommandHandler<RemoverExcecaoModuloCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RemoverExcecaoModuloCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await repositorio.EmpresaExisteAsync(command.EmpresaId, ct).ConfigureAwait(false))
        {
            return RegrasExcecao.EmpresaNaoEncontrada(command.EmpresaId);
        }

        if (await repositorio.ObterAsync(command.EmpresaId, command.Modulo, ct).ConfigureAwait(false) is not { } excecao
            || await repositorio.ObterModuloAsync(excecao.Modulo, ct).ConfigureAwait(false) is not { } modulo)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        repositorio.Remover(excecao);
        // Sem licença não cancelada, o produto não lê a configuração dela: remove sem avisar.
        if (await repositorio.ModulosDoPlanoAsync(command.EmpresaId, modulo.Produto, ct).ConfigureAwait(false) is { } doPlano
            && doPlano.Contains(modulo.Codigo, StringComparer.Ordinal) != excecao.Ligado)
        {
            avisos.ConfiguracaoAlterada(command.EmpresaId, modulo.Produto);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class ListarModulosEmpresaHandler(IExcecaoModuloRepositorio repositorio)
    : IQueryHandler<ListarModulosEmpresaQuery, IReadOnlyList<ModuloEmpresaDto>>
{
    public async Task<Result<IReadOnlyList<ModuloEmpresaDto>>> Handle(ListarModulosEmpresaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await repositorio.EmpresaExisteAsync(query.EmpresaId, ct).ConfigureAwait(false))
        {
            return RegrasExcecao.EmpresaNaoEncontrada(query.EmpresaId);
        }

        if (await repositorio.ModulosDoPlanoAsync(query.EmpresaId, query.Produto, ct).ConfigureAwait(false) is not { } doPlano)
        {
            return RegrasExcecao.SemLicenca(query.Produto);
        }

        var excecoes = (await repositorio.DoProdutoAsync(query.EmpresaId, query.Produto, ct).ConfigureAwait(false))
            .ToDictionary(e => e.Modulo, e => e.Ligado, StringComparer.Ordinal);
        var efetivos = ModulosEfetivos.Calcular(doPlano, excecoes.Select(e => (e.Key, e.Value))).ToHashSet(StringComparer.Ordinal);
        var modulos = await repositorio.ModulosDoProdutoAsync(query.Produto, ct).ConfigureAwait(false);
        return Result<IReadOnlyList<ModuloEmpresaDto>>.Success([.. modulos.Select(m => new ModuloEmpresaDto(
            m.Codigo,
            m.Nome,
            efetivos.Contains(m.Codigo),
            RegrasExcecao.Origem(doPlano.Contains(m.Codigo, StringComparer.Ordinal), excecoes.TryGetValue(m.Codigo, out var ligado) ? ligado : null)))]);
    }
}
