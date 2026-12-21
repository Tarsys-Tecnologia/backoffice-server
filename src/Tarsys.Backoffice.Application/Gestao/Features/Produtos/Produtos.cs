using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Produtos;

/// <summary>Cria um produto de cliente (sempre licenciável); devolve o código.</summary>
public sealed record CriarProdutoCommand(string Codigo, string Nome, string PrefixoModulo) : ICommand<string>;

public sealed record RenomearProdutoCommand(string Codigo, string Nome) : ICommand<Unit>;

public sealed record ListarProdutosQuery : IQuery<IReadOnlyList<ProdutoCatalogo>>;

// Formato e tamanhos são validados no domínio (ProdutoTarsys.Criar/Renomear); aqui só a presença.
public sealed class CriarProdutoValidator : AbstractValidator<CriarProdutoCommand>
{
    public CriarProdutoValidator()
    {
        RuleFor(x => x.Codigo).NotEmpty();
        RuleFor(x => x.Nome).NotEmpty();
        RuleFor(x => x.PrefixoModulo).NotEmpty();
    }
}

public sealed class RenomearProdutoValidator : AbstractValidator<RenomearProdutoCommand>
{
    public RenomearProdutoValidator() => RuleFor(x => x.Nome).NotEmpty();
}

public sealed class CriarProdutoHandler(IProdutoRepositorio repositorio) : ICommandHandler<CriarProdutoCommand, string>
{
    public async Task<Result<string>> Handle(CriarProdutoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var produto = ProdutoTarsys.Criar(command.Codigo, command.Nome, command.PrefixoModulo);
        if (!produto.IsSuccess)
        {
            return produto.Error!;
        }

        // Os índices únicos (código e prefixo) cobrem a corrida; aqui ficam a mensagem do caso comum e a sobreposição de prefixos.
        if (await repositorio.CodigoOuPrefixoExisteAsync(command.Codigo, command.PrefixoModulo, ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.Conflito, "Já existe um produto com este código ou com um prefixo igual ou sobreposto ao informado.");
        }

        repositorio.Adicionar(produto.Value);
        return Result<string>.Success(produto.Value.Codigo);
    }
}

public sealed class RenomearProdutoHandler(IProdutoRepositorio repositorio) : ICommandHandler<RenomearProdutoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RenomearProdutoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await repositorio.ObterParaEditarAsync(command.Codigo, ct).ConfigureAwait(false) is { } produto
            ? produto.Renomear(command.Nome)
            : new Error(Error.Codigos.NaoEncontrado, $"Produto {command.Codigo} não encontrado.");
    }
}

public sealed class ListarProdutosHandler(ICatalogoProdutos catalogo) : IQueryHandler<ListarProdutosQuery, IReadOnlyList<ProdutoCatalogo>>
{
    public async Task<Result<IReadOnlyList<ProdutoCatalogo>>> Handle(ListarProdutosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Result<IReadOnlyList<ProdutoCatalogo>>.Success(await catalogo.ListarAsync(ct).ConfigureAwait(false));
    }
}
