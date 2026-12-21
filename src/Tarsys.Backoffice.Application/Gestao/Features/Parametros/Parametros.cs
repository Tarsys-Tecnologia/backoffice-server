using System.Text.Json;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Parametros;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.Application.Gestao.Features.Parametros;

/// <summary>Definição como o staff lê (spec 007, FR-013). <c>Tipo</c> em minúsculas, como no banco e no contrato.</summary>
public sealed record DefinicaoDto(string Chave, string Tipo, string Modulo, JsonElement ValorPadrao, IReadOnlyList<string> EscoposPermitidos,
    string Descricao, decimal? Minimo, decimal? Maximo, IReadOnlyList<string>? ValoresPermitidos, bool SomenteStaff);

/// <summary>Valor gravado num plano ou numa empresa; <c>Nome</c> = código do plano ou da empresa.</summary>
public sealed record ValorDefinicaoDto(string Escopo, Guid EscopoId, string Nome, JsonElement Valor);

public sealed record DefinicaoDetalheDto(string Chave, string Tipo, string Modulo, JsonElement ValorPadrao, IReadOnlyList<string> EscoposPermitidos,
    string Descricao, decimal? Minimo, decimal? Maximo, IReadOnlyList<string>? ValoresPermitidos, bool SomenteStaff,
    IReadOnlyList<ValorDefinicaoDto> Valores);

/// <summary>Valor resolvido para a empresa e de onde veio: Empresa, Plano ou Sistema (FR-016).</summary>
public sealed record ParametroResolvidoDto(string Chave, string Tipo, string Modulo, JsonElement Valor, string Origem,
    IReadOnlyList<string> EscoposPermitidos);

/// <summary>Leituras dos parâmetros por projeção (porta; implementação na Infrastructure).</summary>
public interface IConsultasParametros
{
    /// <summary><paramref name="prefixoModulo"/> nulo = todas as definições.</summary>
    Task<IReadOnlyList<DefinicaoDto>> ListarAsync(string? prefixoModulo, string? modulo, CancellationToken ct);

    Task<DefinicaoDetalheDto?> ObterAsync(string chave, CancellationToken ct);

    /// <summary>Nulo se a empresa não existe. Plano = o da licença que a configuração usa (a vigente, senão a cancelada mais recente).</summary>
    Task<IReadOnlyList<ParametroResolvidoDto>?> DaEmpresaAsync(Guid empresaId, string produto, string prefixoModulo, CancellationToken ct);
}

public sealed record CriarDefinicaoParametroCommand(string Chave, string Tipo, string Modulo, string ValorPadrao, IReadOnlyList<string> Escopos,
    string Descricao, decimal? Minimo, decimal? Maximo, IReadOnlyList<string>? ValoresPermitidos) : ICommand<string>;

/// <summary>Tipo e módulo vêm no corpo e precisam ser os atuais (imutáveis, FR-013).</summary>
public sealed record EditarDefinicaoParametroCommand(string Chave, string Tipo, string Modulo, string ValorPadrao, IReadOnlyList<string> Escopos,
    string Descricao, decimal? Minimo, decimal? Maximo, IReadOnlyList<string>? ValoresPermitidos) : ICommand<Unit>;

/// <summary>Valor do parâmetro no plano (FR-015); o caso Empresa é o <c>DefinirValorParametroCommand</c> da 001.</summary>
public sealed record DefinirValorParametroPlanoCommand(string Chave, Guid PlanoId, string Valor) : ICommand<Unit>;

public enum EscopoValor
{
    Plano,
    Empresa,
}

/// <summary>Remove o valor do plano ou da empresa; idempotente (204 também sem valor, e sem evento).</summary>
public sealed record RemoverValorParametroCommand(string Chave, EscopoValor Escopo, Guid EscopoId) : ICommand<Unit>;

public sealed record ListarDefinicoesQuery(string? Produto, string? Modulo) : IQuery<IReadOnlyList<DefinicaoDto>>;

public sealed record ObterDefinicaoQuery(string Chave) : IQuery<DefinicaoDetalheDto>;

public sealed record ParametrosDaEmpresaQuery(Guid EmpresaId, string Produto) : IQuery<IReadOnlyList<ParametroResolvidoDto>>;

internal static class RegrasParametro
{
    internal static readonly string[] Tipos = ["bool", "int", "decimal", "string", "enum", "json"];

    internal static readonly string[] Escopos = [.. Enum.GetNames<EscopoParametro>()];

    internal static Error ProdutoDesconhecido() =>
        Error.Validacao(new Dictionary<string, string[]> { ["produto"] = ["Produto desconhecido."] });

    internal static Error DefinicaoNaoEncontrada(string chave) => new(Error.Codigos.NaoEncontrado, $"Parâmetro {chave} não existe.");

    internal static TipoParametro Tipo(string tipo) => Enum.Parse<TipoParametro>(tipo, ignoreCase: true);

    internal static List<EscopoParametro> ParaEscopos(IEnumerable<string> escopos) => [.. escopos.Select(Enum.Parse<EscopoParametro>)];

    internal static string? Lista(IReadOnlyList<string>? valores) => valores is null ? null : JsonSerializer.Serialize(valores);

    internal static IRuleBuilderOptions<T, string> ValorJson<T>(this IRuleBuilder<T, string> regra) =>
        regra.NotEmpty().WithMessage("Informe o valor no tipo da definição.");
}

public sealed class CriarDefinicaoParametroValidator : AbstractValidator<CriarDefinicaoParametroCommand>
{
    public CriarDefinicaoParametroValidator()
    {
        RuleFor(x => x.Chave).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Modulo).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Tipo).Must(t => RegrasParametro.Tipos.Contains(t, StringComparer.Ordinal))
            .WithMessage($"Tipo deve ser um de: {string.Join(", ", RegrasParametro.Tipos)}.");
        RuleFor(x => x.ValorPadrao).ValorJson();
        RuleFor(x => x.Escopos).NotEmpty();
        RuleForEach(x => x.Escopos).Must(e => RegrasParametro.Escopos.Contains(e, StringComparer.Ordinal))
            .WithMessage("Escopos aceitos: Sistema, Plano, Empresa, Unidade.");
    }
}

public sealed class EditarDefinicaoParametroValidator : AbstractValidator<EditarDefinicaoParametroCommand>
{
    public EditarDefinicaoParametroValidator()
    {
        RuleFor(x => x.Tipo).NotEmpty();
        RuleFor(x => x.Modulo).NotEmpty();
        RuleFor(x => x.ValorPadrao).ValorJson();
        RuleFor(x => x.Escopos).NotEmpty();
        RuleForEach(x => x.Escopos).Must(e => RegrasParametro.Escopos.Contains(e, StringComparer.Ordinal))
            .WithMessage("Escopos aceitos: Sistema, Plano, Empresa, Unidade.");
    }
}

public sealed class DefinirValorParametroPlanoValidator : AbstractValidator<DefinirValorParametroPlanoCommand>
{
    public DefinirValorParametroPlanoValidator()
    {
        RuleFor(x => x.Chave).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Valor).ValorJson();
    }
}

public sealed class ListarDefinicoesValidator : AbstractValidator<ListarDefinicoesQuery>
{
    public ListarDefinicoesValidator(ICatalogoProdutos catalogo) =>
        RuleFor(x => x.Produto).MustAsync((p, ct) => p is null ? Task.FromResult(true) : catalogo.ExisteAsync(p, ct))
            .WithMessage("Produto desconhecido.");
}

public sealed class ParametrosDaEmpresaValidator : AbstractValidator<ParametrosDaEmpresaQuery>
{
    public ParametrosDaEmpresaValidator(ICatalogoProdutos catalogo) =>
        RuleFor(x => x.Produto).MustAsync((p, ct) => catalogo.ExisteAsync(p, ct)).WithMessage("Produto desconhecido.");
}

public sealed class CriarDefinicaoParametroHandler(IParametroRepositorio repositorio, AvisosProdutos avisos, ICatalogoProdutos catalogo)
    : ICommandHandler<CriarDefinicaoParametroCommand, string>
{
    public async Task<Result<string>> Handle(CriarDefinicaoParametroCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        // Módulo de produto inexistente é erro de entrada; módulo de fora dos produtos é a regra do domínio (422).
        var dono = await catalogo.DoModuloAsync(command.Modulo, ct).ConfigureAwait(false);
        if (dono is not null && await repositorio.ObterModuloAsync(command.Modulo, ct).ConfigureAwait(false) is null)
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["modulo"] = [$"Módulo {command.Modulo} não existe."] });
        }

        var definicao = ParametroDefinicao.CriarDeProduto(command.Chave, RegrasParametro.Tipo(command.Tipo), command.ValorPadrao,
            command.Modulo, dono?.PrefixoModulo, RegrasParametro.ParaEscopos(command.Escopos), command.Descricao, command.Minimo,
            command.Maximo, RegrasParametro.Lista(command.ValoresPermitidos));
        if (!definicao.IsSuccess)
        {
            return definicao.Error!;
        }

        if (await repositorio.ChaveExisteAsync(command.Chave, ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.Conflito, $"Já existe o parâmetro {command.Chave}.");
        }

        repositorio.AdicionarDefinicao(definicao.Value);
        await avisos.DefinicaoAlteradaAsync(definicao.Value.Id, definicao.Value.Modulo, criadaOuEscopos: true, padraoMudou: false, ct)
            .ConfigureAwait(false);
        return Result<string>.Success(definicao.Value.Chave);
    }
}

public sealed class EditarDefinicaoParametroHandler(IParametroRepositorio repositorio, AvisosProdutos avisos)
    : ICommandHandler<EditarDefinicaoParametroCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EditarDefinicaoParametroCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterDefinicaoParaEditarAsync(command.Chave, ct).ConfigureAwait(false) is not { } definicao)
        {
            return RegrasParametro.DefinicaoNaoEncontrada(command.Chave);
        }

        var erros = new Dictionary<string, string[]>();
        if (!string.Equals(command.Tipo, definicao.Tipo.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            erros["tipo"] = [$"O tipo não muda: continua {definicao.Tipo.ToString().ToLowerInvariant()}."];
        }

        if (!string.Equals(command.Modulo, definicao.Modulo, StringComparison.Ordinal))
        {
            erros["modulo"] = [$"O módulo não muda: continua {definicao.Modulo}."];
        }

        if (erros.Count > 0)
        {
            return Error.Validacao(erros);
        }

        var valores = await repositorio.ValoresGravadosAsync(definicao.Id, ct).ConfigureAwait(false);
        var mudanca = definicao.Editar(command.Descricao, command.ValorPadrao, command.Minimo, command.Maximo,
            RegrasParametro.Lista(command.ValoresPermitidos), RegrasParametro.ParaEscopos(command.Escopos), valores);
        if (!mudanca.IsSuccess)
        {
            return mudanca.Error!;
        }

        await avisos.DefinicaoAlteradaAsync(definicao.Id, definicao.Modulo, mudanca.Value.EscoposMudaram, mudanca.Value.PadraoMudou, ct)
            .ConfigureAwait(false);
        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class DefinirValorParametroPlanoHandler(IParametroRepositorio repositorio, AvisosProdutos avisos, TimeProvider relogio)
    : ICommandHandler<DefinirValorParametroPlanoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(DefinirValorParametroPlanoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterDefinicaoAsync(command.Chave, ct).ConfigureAwait(false) is not { } definicao)
        {
            return RegrasParametro.DefinicaoNaoEncontrada(command.Chave);
        }

        if (await repositorio.ProdutoDoPlanoAsync(command.PlanoId, ct).ConfigureAwait(false) is not { } produtoDoPlano)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Plano {command.PlanoId} não encontrado.");
        }

        if (!definicao.PermiteEscopo(EscopoParametro.Plano))
        {
            return new Error(Error.Codigos.RegraNegocio, $"{definicao.Chave} não aceita valor no plano.");
        }

        if (await avisos.ProdutoDoModuloAsync(definicao.Modulo, ct).ConfigureAwait(false) != produtoDoPlano)
        {
            return new Error(Error.Codigos.RegraNegocio, $"{definicao.Chave} é de outro produto; o plano é do {produtoDoPlano}.");
        }

        var agora = relogio.GetUtcNow();
        if (await repositorio.ObterValorAsync(definicao.Id, EscopoParametro.Plano, command.PlanoId, ct).ConfigureAwait(false) is { } existente)
        {
            if (existente.Alterar(definicao, command.Valor, agora) is { } erro)
            {
                return erro;
            }
        }
        else
        {
            var novo = ParametroValor.Criar(definicao, EscopoParametro.Plano, command.PlanoId, command.Valor, agora);
            if (!novo.IsSuccess)
            {
                return novo.Error!;
            }

            repositorio.Adicionar(novo.Value);
        }

        await avisos.ValorDoPlanoAlteradoAsync(command.PlanoId, definicao.Id, definicao.Modulo, ct).ConfigureAwait(false);
        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class RemoverValorParametroHandler(IParametroRepositorio repositorio, AvisosProdutos avisos)
    : ICommandHandler<RemoverValorParametroCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RemoverValorParametroCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterDefinicaoAsync(command.Chave, ct).ConfigureAwait(false) is not { } definicao)
        {
            return RegrasParametro.DefinicaoNaoEncontrada(command.Chave);
        }

        var existe = command.Escopo == EscopoValor.Plano
            ? await repositorio.ProdutoDoPlanoAsync(command.EscopoId, ct).ConfigureAwait(false) is not null
            : await repositorio.EmpresaExisteAsync(command.EscopoId, ct).ConfigureAwait(false);
        if (!existe)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"{command.Escopo} {command.EscopoId} não encontrado.");
        }

        var escopo = command.Escopo == EscopoValor.Plano ? EscopoParametro.Plano : EscopoParametro.Empresa;
        if (await repositorio.ObterValorAsync(definicao.Id, escopo, command.EscopoId, ct).ConfigureAwait(false) is not { } valor)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        repositorio.Remover(valor);
        if (command.Escopo == EscopoValor.Plano)
        {
            await avisos.ValorDoPlanoAlteradoAsync(command.EscopoId, definicao.Id, definicao.Modulo, ct).ConfigureAwait(false);
        }
        else
        {
            await avisos.ParametroAlteradoAsync(command.EscopoId, definicao.Modulo, ct).ConfigureAwait(false);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class ListarDefinicoesHandler(IConsultasParametros consultas, ICatalogoProdutos catalogo) : IQueryHandler<ListarDefinicoesQuery, IReadOnlyList<DefinicaoDto>>
{
    public async Task<Result<IReadOnlyList<DefinicaoDto>>> Handle(ListarDefinicoesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        string? prefixo = null;
        if (query.Produto is { } codigo)
        {
            if (await catalogo.ObterAsync(codigo, ct).ConfigureAwait(false) is not { } produto)
            {
                return RegrasParametro.ProdutoDesconhecido();
            }

            prefixo = produto.PrefixoModulo;
        }

        return Result<IReadOnlyList<DefinicaoDto>>.Success(await consultas.ListarAsync(prefixo, query.Modulo, ct).ConfigureAwait(false));
    }
}

public sealed class ObterDefinicaoHandler(IConsultasParametros consultas) : IQueryHandler<ObterDefinicaoQuery, DefinicaoDetalheDto>
{
    public async Task<Result<DefinicaoDetalheDto>> Handle(ObterDefinicaoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await consultas.ObterAsync(query.Chave, ct).ConfigureAwait(false) is { } detalhe
            ? Result<DefinicaoDetalheDto>.Success(detalhe)
            : RegrasParametro.DefinicaoNaoEncontrada(query.Chave);
    }
}

public sealed class ParametrosDaEmpresaHandler(IConsultasParametros consultas, ICatalogoProdutos catalogo)
    : IQueryHandler<ParametrosDaEmpresaQuery, IReadOnlyList<ParametroResolvidoDto>>
{
    public async Task<Result<IReadOnlyList<ParametroResolvidoDto>>> Handle(ParametrosDaEmpresaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await catalogo.ObterAsync(query.Produto, ct).ConfigureAwait(false) is not { } produto)
        {
            return RegrasParametro.ProdutoDesconhecido();
        }

        return await consultas.DaEmpresaAsync(query.EmpresaId, query.Produto, produto.PrefixoModulo, ct)
                .ConfigureAwait(false) is { } parametros
            ? Result<IReadOnlyList<ParametroResolvidoDto>>.Success(parametros)
            : new Error(Error.Codigos.NaoEncontrado, $"Empresa {query.EmpresaId} não encontrada.");
    }
}
