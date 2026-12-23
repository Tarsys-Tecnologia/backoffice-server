using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Produtos;

/// <summary>Cria um produto de cliente (sempre licenciável); devolve o código.</summary>
public sealed record CriarProdutoCommand(string Codigo, string Nome, string PrefixoModulo) : ICommand<string>;

public sealed record RenomearProdutoCommand(string Codigo, string Nome) : ICommand<Unit>;

/// <summary>Cria um módulo num produto licenciável; devolve o código. Não entra em nenhum plano.</summary>
public sealed record CriarModuloCommand(string Produto, string Codigo, string Nome, int Ordem) : ICommand<string>;

public sealed record EditarModuloCommand(string Produto, string Codigo, string Nome, int Ordem) : ICommand<Unit>;

public sealed record ListarProdutosQuery : IQuery<IReadOnlyList<ProdutoCatalogo>>;

// Formato do código, nome e ordem são validados no domínio (Modulo.Criar/Editar); aqui só a presença.
public sealed class CriarModuloValidator : AbstractValidator<CriarModuloCommand>
{
    public CriarModuloValidator()
    {
        RuleFor(x => x.Codigo).NotEmpty();
        RuleFor(x => x.Nome).NotEmpty();
    }
}

public sealed class EditarModuloValidator : AbstractValidator<EditarModuloCommand>
{
    public EditarModuloValidator() => RuleFor(x => x.Nome).NotEmpty();
}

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

        // Os índices únicos (código e prefixo) cobrem a corrida; aqui fica a mensagem do caso comum.
        if (await repositorio.CodigoOuPrefixoExisteAsync(command.Codigo, command.PrefixoModulo, ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.Conflito, "Já existe um produto com este código ou com este prefixo de módulo.");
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

/// <summary>Define o perfil de sessão do produto; campo nulo herda o padrão do Sistema.</summary>
public sealed record DefinirSessaoProdutoCommand(
    string Codigo,
    int? TokenAcessoMinutos,
    int? ColaboradorOciosoMinutos,
    int? ColaboradorMaximoHoras,
    int? PrivilegiadaOciosoMinutos,
    int? PrivilegiadaMaximoHoras) : ICommand<Unit>;

public sealed class DefinirSessaoProdutoHandler(IProdutoRepositorio repositorio, IParametros parametros)
    : ICommandHandler<DefinirSessaoProdutoCommand, Unit>
{
    private const string OciosoAcimaDoMaximo = "O ocioso não pode passar do máximo da sessão.";

    public async Task<Result<Unit>> Handle(DefinirSessaoProdutoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterParaEditarAsync(command.Codigo, ct).ConfigureAwait(false) is not { } produto)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Produto {command.Codigo} não encontrado.");
        }

        // Ordem: 404 → licenciável e faixas (422/400) → ocioso × máximo efetivos → só então muta a entidade rastreada.
        var perfil = new PerfilSessao(command.TokenAcessoMinutos, command.ColaboradorOciosoMinutos,
            command.ColaboradorMaximoHoras, command.PrivilegiadaOciosoMinutos, command.PrivilegiadaMaximoHoras);
        var valido = produto.ValidarSessao(perfil);
        if (!valido.IsSuccess)
        {
            return valido;
        }

        var erros = new Dictionary<string, string[]>();
        if (await OciosoPassaDoMaximoAsync(command.ColaboradorOciosoMinutos, command.ColaboradorMaximoHoras,
                ParametrosAuth.ColaboradorOciosoMinutos, ParametrosAuth.ColaboradorMaximoHoras, ct).ConfigureAwait(false))
        {
            erros["colaboradorOciosoMinutos"] = [OciosoAcimaDoMaximo];
        }

        if (await OciosoPassaDoMaximoAsync(command.PrivilegiadaOciosoMinutos, command.PrivilegiadaMaximoHoras,
                ParametrosAuth.PrivilegiadaOciosoMinutos, ParametrosAuth.PrivilegiadaMaximoHoras, ct).ConfigureAwait(false))
        {
            erros["privilegiadaOciosoMinutos"] = [OciosoAcimaDoMaximo];
        }

        if (erros.Count > 0)
        {
            return Error.Validacao(erros);
        }

        return produto.DefinirSessao(perfil);
    }

    private async Task<bool> OciosoPassaDoMaximoAsync(int? ociosoMinutos, int? maximoHoras, string chaveOcioso, string chaveMaximo, CancellationToken ct)
    {
        var ocioso = ociosoMinutos ?? await parametros.ObterAsync<int>(chaveOcioso, null, ct).ConfigureAwait(false);
        var maximo = maximoHoras ?? await parametros.ObterAsync<int>(chaveMaximo, null, ct).ConfigureAwait(false);
        return ocioso > maximo * 60;
    }
}

public sealed class CriarModuloHandler(IProdutoRepositorio repositorio) : ICommandHandler<CriarModuloCommand, string>
{
    public async Task<Result<string>> Handle(CriarModuloCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterParaEditarAsync(command.Produto, ct).ConfigureAwait(false) is not { } produto)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Produto {command.Produto} não encontrado.");
        }

        var modulo = Modulo.Criar(produto, command.Codigo, command.Nome, command.Ordem);
        if (!modulo.IsSuccess)
        {
            return modulo.Error!;
        }

        // Os índices únicos (código e ordem no produto) cobrem a corrida; aqui fica a mensagem do caso comum.
        if (await repositorio.ModuloExisteAsync(command.Codigo, ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.Conflito, "Já existe um módulo com este código.");
        }

        repositorio.AdicionarModulo(modulo.Value);
        return Result<string>.Success(modulo.Value.Codigo);
    }
}

public sealed class EditarModuloHandler(IProdutoRepositorio repositorio) : ICommandHandler<EditarModuloCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EditarModuloCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await repositorio.ObterModuloParaEditarAsync(command.Codigo, ct).ConfigureAwait(false) is { } modulo
            && modulo.Produto == command.Produto
            ? modulo.Editar(command.Nome, command.Ordem)
            : new Error(Error.Codigos.NaoEncontrado, $"Módulo {command.Codigo} não encontrado no produto {command.Produto}.");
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
