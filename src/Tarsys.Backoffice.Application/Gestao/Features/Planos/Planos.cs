using System.Globalization;
using System.Text.Json;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Planos;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Application.Gestao.Features.Planos;

public sealed record ModuloDto(string Codigo, string Nome, int Ordem);

/// <summary><c>PrecoMensal</c> em centavos; nulo = licenças do plano não geram fatura (spec 008, FR-001).</summary>
public sealed record PlanoResumoDto(Guid Id, string Produto, string Codigo, string Nome, string Situacao, int Licencas, long? PrecoMensal);

public sealed record ParametroDoPlanoDto(string Chave, JsonElement Valor);

public sealed record PlanoDetalheDto(
    Guid Id,
    string Produto,
    string Codigo,
    string Nome,
    string Situacao,
    int Licencas,
    string? Descricao,
    IReadOnlyList<string> Modulos,
    IReadOnlyDictionary<string, int> Limites,
    IReadOnlyList<ParametroDoPlanoDto> Parametros,
    string Versao,
    long? PrecoMensal);

/// <summary>Leitura dos planos e do catálogo de módulos por projeção (porta; AsNoTracking na Infrastructure).</summary>
public interface IConsultasPlanos
{
    Task<IReadOnlyList<PlanoResumoDto>> ListarAsync(string? produto, string? situacao, CancellationToken ct);

    Task<PlanoDetalheDto?> ObterAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<ModuloDto>> ModulosAsync(string produto, CancellationToken ct);
}

public sealed record CriarPlanoCommand(string Produto, string Codigo, string Nome, string? Descricao, IReadOnlyList<string> Modulos,
    IReadOnlyDictionary<string, int>? Limites) : ICommand<Guid>;

/// <summary>Edita nome, descrição, módulos e limites; vale na hora para as licenças do plano (Q3).</summary>
public sealed record EditarPlanoCommand(Guid Id, string Nome, string? Descricao, IReadOnlyList<string> Modulos,
    IReadOnlyDictionary<string, int>? Limites, string Versao) : ICommand<Unit>;

public sealed record MudarSituacaoPlanoCommand(Guid Id, string Acao) : ICommand<Unit>;

public sealed record ListarPlanosQuery(string? Produto, string? Situacao) : IQuery<IReadOnlyList<PlanoResumoDto>>;

public sealed record ObterPlanoQuery(Guid Id) : IQuery<PlanoDetalheDto>;

public sealed record ListarModulosQuery(string Produto) : IQuery<IReadOnlyList<ModuloDto>>;

internal static class RegrasPlano
{
    internal static readonly string[] Situacoes = [nameof(SituacaoPlano.Ativo), nameof(SituacaoPlano.Arquivado)];

    internal static readonly string[] Acoes = ["arquivar", "reativar"];

    internal const string MensagemProduto = "Produto desconhecido.";

    internal static bool VersaoValida(string? versao) =>
        uint.TryParse(versao, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    internal static Error NaoEncontrado(Guid id) => new(Error.Codigos.NaoEncontrado, $"Plano {id} não encontrado.");
}

public sealed class CriarPlanoValidator : AbstractValidator<CriarPlanoCommand>
{
    public CriarPlanoValidator()
    {
        RuleFor(x => x.Produto).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Codigo).NotEmpty();
        RuleFor(x => x.Nome).NotEmpty();
        RuleFor(x => x.Modulos).NotEmpty().WithMessage("Escolha os módulos do plano (pelo menos o CORE).");
    }
}

public sealed class EditarPlanoValidator : AbstractValidator<EditarPlanoCommand>
{
    public EditarPlanoValidator()
    {
        RuleFor(x => x.Nome).NotEmpty();
        RuleFor(x => x.Modulos).NotEmpty().WithMessage("Escolha os módulos do plano (pelo menos o CORE).");
        RuleFor(x => x.Versao).Must(RegrasPlano.VersaoValida).WithMessage("Envie a versao que veio na leitura do plano.");
    }
}

public sealed class MudarSituacaoPlanoValidator : AbstractValidator<MudarSituacaoPlanoCommand>
{
    public MudarSituacaoPlanoValidator() =>
        RuleFor(x => x.Acao).Must(a => a is not null && RegrasPlano.Acoes.Contains(a, StringComparer.OrdinalIgnoreCase))
            .WithMessage("Ação deve ser arquivar ou reativar.");
}

public sealed class ListarPlanosValidator : AbstractValidator<ListarPlanosQuery>
{
    public ListarPlanosValidator(ICatalogoProdutos catalogo)
    {
        RuleFor(x => x.Produto).MustAsync((p, ct) => catalogo.DeClienteAsync(p, ct)).When(x => x.Produto is not null)
            .WithMessage(RegrasPlano.MensagemProduto);
        RuleFor(x => x.Situacao).Must(s => RegrasPlano.Situacoes.Contains(s, StringComparer.Ordinal)).When(x => x.Situacao is not null)
            .WithMessage("Situação deve ser Ativo ou Arquivado.");
    }
}

public sealed class ListarModulosValidator : AbstractValidator<ListarModulosQuery>
{
    public ListarModulosValidator(ICatalogoProdutos catalogo) =>
        RuleFor(x => x.Produto).MustAsync((p, ct) => catalogo.DeClienteAsync(p, ct)).WithMessage(RegrasPlano.MensagemProduto);
}

public sealed class CriarPlanoHandler(IPlanoRepositorio repositorio, TimeProvider relogio) : ICommandHandler<CriarPlanoCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CriarPlanoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterProdutoAsync(command.Produto, ct).ConfigureAwait(false) is not { } produto)
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["produto"] = [RegrasPlano.MensagemProduto] });
        }

        var modulosDoProduto = await repositorio.ModulosDoProdutoAsync(produto.Codigo, ct).ConfigureAwait(false);
        var plano = Plano.Criar(produto, command.Codigo, command.Nome, command.Descricao, command.Modulos, modulosDoProduto,
            command.Limites, relogio.GetUtcNow());
        if (!plano.IsSuccess)
        {
            return plano.Error!;
        }

        // O índice único (Produto, Codigo) cobre a corrida; aqui fica a mensagem do caso comum.
        if (await repositorio.CodigoExisteAsync(produto.Codigo, command.Codigo, ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.Conflito, $"Já existe o plano {command.Codigo} no {produto.Codigo}.");
        }

        repositorio.Adicionar(plano.Value);
        return Result<Guid>.Success(plano.Value.Id);
    }
}

/// <summary>Módulos ou limites mudaram: avisa as empresas do plano (R10); só nome ou descrição não avisa ninguém.</summary>
public sealed class EditarPlanoHandler(IPlanoRepositorio repositorio, AvisosProdutos avisos, TimeProvider relogio)
    : ICommandHandler<EditarPlanoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EditarPlanoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterAsync(command.Id, ct).ConfigureAwait(false) is not { } plano)
        {
            return RegrasPlano.NaoEncontrado(command.Id);
        }

        repositorio.DefinirVersaoEsperada(plano, uint.Parse(command.Versao, CultureInfo.InvariantCulture));
        var modulosDoProduto = await repositorio.ModulosDoProdutoAsync(plano.Produto, ct).ConfigureAwait(false);
        if (await repositorio.ObterProdutoAsync(plano.Produto, ct).ConfigureAwait(false) is not { } produto)
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["produto"] = [RegrasPlano.MensagemProduto] });
        }

        var editado = plano.Editar(produto, command.Nome, command.Descricao, command.Modulos, modulosDoProduto, command.Limites, relogio.GetUtcNow());
        if (!editado.IsSuccess)
        {
            return editado.Error!;
        }

        if (editado.Value)
        {
            await avisos.PlanoAlteradoAsync(plano.Id, plano.Produto, ct).ConfigureAwait(false);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class MudarSituacaoPlanoHandler(IPlanoRepositorio repositorio, TimeProvider relogio) : ICommandHandler<MudarSituacaoPlanoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(MudarSituacaoPlanoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterAsync(command.Id, ct).ConfigureAwait(false) is not { } plano)
        {
            return RegrasPlano.NaoEncontrado(command.Id);
        }

        var agora = relogio.GetUtcNow();
        return string.Equals(command.Acao, "arquivar", StringComparison.OrdinalIgnoreCase) ? plano.Arquivar(agora) : plano.Reativar(agora);
    }
}

public sealed class ListarPlanosHandler(IConsultasPlanos consultas) : IQueryHandler<ListarPlanosQuery, IReadOnlyList<PlanoResumoDto>>
{
    public async Task<Result<IReadOnlyList<PlanoResumoDto>>> Handle(ListarPlanosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Result<IReadOnlyList<PlanoResumoDto>>.Success(
            await consultas.ListarAsync(query.Produto, query.Situacao, ct).ConfigureAwait(false));
    }
}

public sealed class ObterPlanoHandler(IConsultasPlanos consultas) : IQueryHandler<ObterPlanoQuery, PlanoDetalheDto>
{
    public async Task<Result<PlanoDetalheDto>> Handle(ObterPlanoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await consultas.ObterAsync(query.Id, ct).ConfigureAwait(false) is { } plano
            ? Result<PlanoDetalheDto>.Success(plano)
            : RegrasPlano.NaoEncontrado(query.Id);
    }
}

public sealed class ListarModulosHandler(IConsultasPlanos consultas) : IQueryHandler<ListarModulosQuery, IReadOnlyList<ModuloDto>>
{
    public async Task<Result<IReadOnlyList<ModuloDto>>> Handle(ListarModulosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Result<IReadOnlyList<ModuloDto>>.Success(await consultas.ModulosAsync(query.Produto, ct).ConfigureAwait(false));
    }
}
