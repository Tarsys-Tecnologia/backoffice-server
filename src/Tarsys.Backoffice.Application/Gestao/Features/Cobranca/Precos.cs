using System.Globalization;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

public sealed record ItemPrecoExtraDto(string Tipo, string Item, long PrecoUnitario);

public sealed record CatalogoExtrasDto(string Versao, IReadOnlyList<ItemPrecoExtraDto> Itens);

public sealed record ItemMensalidadeDto(string Tipo, string Descricao, int Quantidade, long PrecoUnitario, long Total);

public sealed record AvisoMensalidadeDto(string Codigo, string Item);

public sealed record MensalidadeDto(IReadOnlyList<ItemMensalidadeDto> Itens, long Total, IReadOnlyList<AvisoMensalidadeDto> Avisos, bool Isenta,
    DateOnly? ProximoVencimento);

/// <summary>Item do catálogo como veio na API (tipos crus, validados no validator).</summary>
public sealed record ItemPrecoExtraEntrada(string? Tipo, string? Item, long? PrecoUnitario);

/// <summary>Define ou remove (nulo) o preço mensal do plano (FR-001); vale para a próxima fatura de cada licença.</summary>
public sealed record DefinirPrecoPlanoCommand(Guid PlanoId, long? PrecoMensal, string Versao) : ICommand<Unit>;

/// <summary>Troca o catálogo de extras do produto inteiro (FR-002).</summary>
public sealed record SubstituirPrecosExtrasCommand(string Produto, IReadOnlyList<ItemPrecoExtraEntrada> Itens, string? Versao) : ICommand<Unit>;

public sealed record ObterPrecosExtrasQuery(string Produto) : IQuery<CatalogoExtrasDto>;

/// <summary>Prévia da mensalidade da licença (FR-003, FR-004).</summary>
public sealed record PreviaMensalidadeQuery(Guid LicencaId) : IQuery<MensalidadeDto>;

internal static class RegrasCobranca
{
    internal static readonly string[] Produtos = [ProdutoTarsys.Crm, ProdutoTarsys.TarsysBot];

    internal const string MensagemProduto = "Produto deve ser CRM ou TARSYSBOT.";

    internal static bool ProdutoValido(string? produto) => produto is not null && Produtos.Contains(produto, StringComparer.Ordinal);

    internal static bool VersaoValida(string? versao) => uint.TryParse(versao, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    internal static Error LicencaNaoEncontrada(Guid id) => new(Error.Codigos.NaoEncontrado, $"Licença {id} não encontrada.");

    internal static Error PlanoNaoEncontrado(Guid id) => new(Error.Codigos.NaoEncontrado, $"Plano {id} não encontrado.");

    internal static Error FaturaNaoEncontrada(Guid id) => new(Error.Codigos.NaoEncontrado, $"Fatura {id} não encontrada.");

    internal static Error SemPlano() => new(Error.Codigos.RegraNegocio, "A licença ainda não está ligada a um plano do catálogo.");

    /// <summary>A conta da mensalidade com o que vale agora: plano, sobrescrita, exceções ligadas e catálogo de extras.</summary>
    internal static async Task<Result<ResultadoMensalidade>> CalcularAsync(ICobrancaRepositorio repositorio, Licenca licenca, CancellationToken ct)
    {
        if (licenca.PlanoId is not { } planoId || await repositorio.LerPlanoAsync(planoId, ct).ConfigureAwait(false) is not { } plano)
        {
            return SemPlano();
        }

        var ligados = await repositorio.LigadosPorExcecaoAsync(licenca.EmpresaId, licenca.Produto, ct).ConfigureAwait(false);
        var precos = await repositorio.PrecosExtrasAsync(licenca.Produto, ct).ConfigureAwait(false);
        return Result<ResultadoMensalidade>.Success(Mensalidade.Calcular(plano, licenca.LimitesSobrescritos, ligados, [.. precos.Select(p => p.ComoItem())]));
    }
}

public sealed class DefinirPrecoPlanoValidator : AbstractValidator<DefinirPrecoPlanoCommand>
{
    public DefinirPrecoPlanoValidator()
    {
        RuleFor(x => x.PrecoMensal).GreaterThanOrEqualTo(0).When(x => x.PrecoMensal is not null)
            .WithMessage("O preço é em centavos e não pode ser negativo.");
        RuleFor(x => x.Versao).Must(RegrasCobranca.VersaoValida).WithMessage("Envie a versao que veio na leitura do plano.");
    }
}

public sealed class SubstituirPrecosExtrasValidator : AbstractValidator<SubstituirPrecosExtrasCommand>
{
    public SubstituirPrecosExtrasValidator()
    {
        RuleFor(x => x.Produto).Must(RegrasCobranca.ProdutoValido).WithMessage(RegrasCobranca.MensagemProduto);
        RuleFor(x => x.Itens).NotNull();
        RuleForEach(x => x.Itens).ChildRules(item =>
        {
            item.RuleFor(i => i.Tipo).Must(t => Enum.TryParse<TipoExtra>(t, ignoreCase: false, out _) && !int.TryParse(t, out _))
                .WithMessage("Tipo deve ser Limite ou Modulo.");
            item.RuleFor(i => i.Item).NotEmpty().WithMessage("Informe o limite ou o módulo.");
            item.RuleFor(i => i.PrecoUnitario).NotNull().WithMessage("Informe o preço em centavos.");
        }).OverridePropertyName("itens");
    }
}

public sealed class ObterPrecosExtrasValidator : AbstractValidator<ObterPrecosExtrasQuery>
{
    public ObterPrecosExtrasValidator() =>
        RuleFor(x => x.Produto).Must(RegrasCobranca.ProdutoValido).WithMessage(RegrasCobranca.MensagemProduto);
}

public sealed class DefinirPrecoPlanoHandler(ICobrancaRepositorio repositorio, TimeProvider relogio) : ICommandHandler<DefinirPrecoPlanoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(DefinirPrecoPlanoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterPlanoAsync(command.PlanoId, ct).ConfigureAwait(false) is not { } plano)
        {
            return RegrasCobranca.PlanoNaoEncontrado(command.PlanoId);
        }

        repositorio.DefinirVersaoEsperada(plano, uint.Parse(command.Versao, CultureInfo.InvariantCulture));
        return plano.DefinirPreco(command.PrecoMensal, relogio.GetUtcNow());
    }
}

/// <summary>Troca total do catálogo; a versão é o resumo do catálogo lido (R1). A trava evita duas trocas ao mesmo tempo.</summary>
public sealed class SubstituirPrecosExtrasHandler(ICobrancaRepositorio repositorio, TimeProvider relogio)
    : ICommandHandler<SubstituirPrecosExtrasCommand, Unit>
{
    public async Task<Result<Unit>> Handle(SubstituirPrecosExtrasCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var conflito = new Error(Error.Codigos.Conflito, "Os preços de extras mudaram desde a leitura; leia de novo e refaça a alteração.");
        if (!await repositorio.TravarEtapaAsync($"precos-extras:{command.Produto}", ct).ConfigureAwait(false))
        {
            return conflito;
        }

        var atuais = await repositorio.PrecosExtrasAsync(command.Produto, ct).ConfigureAwait(false);
        if ((atuais.Count > 0 || command.Versao is not null) && !string.Equals(command.Versao, PrecosExtras.Versao(atuais), StringComparison.Ordinal))
        {
            return conflito;
        }

        var itens = command.Itens.Select(i => new ItemPrecoExtra(Enum.Parse<TipoExtra>(i.Tipo!), i.Item!, i.PrecoUnitario!.Value)).ToList();
        var modulos = await repositorio.ModulosDoProdutoAsync(command.Produto, ct).ConfigureAwait(false);
        var novos = PrecosExtras.Substituir(command.Produto, itens, modulos, relogio.GetUtcNow());
        if (!novos.IsSuccess)
        {
            return novos.Error!;
        }

        repositorio.SubstituirPrecosExtras(atuais, novos.Value);
        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class ObterPrecosExtrasHandler(ICobrancaRepositorio repositorio) : IQueryHandler<ObterPrecosExtrasQuery, CatalogoExtrasDto>
{
    public async Task<Result<CatalogoExtrasDto>> Handle(ObterPrecosExtrasQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var precos = await repositorio.PrecosExtrasAsync(query.Produto, ct).ConfigureAwait(false);
        return Result<CatalogoExtrasDto>.Success(new CatalogoExtrasDto(PrecosExtras.Versao(precos),
            [.. precos.Select(p => new ItemPrecoExtraDto(p.Tipo.ToString(), p.Item, p.PrecoUnitario))]));
    }
}

public sealed class PreviaMensalidadeHandler(ICobrancaRepositorio repositorio, TimeProvider relogio) : IQueryHandler<PreviaMensalidadeQuery, MensalidadeDto>
{
    public async Task<Result<MensalidadeDto>> Handle(PreviaMensalidadeQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await repositorio.ObterLicencaAsync(query.LicencaId, ct).ConfigureAwait(false) is not { } licenca
            || await repositorio.LerEmpresaAsync(licenca.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return RegrasCobranca.LicencaNaoEncontrada(query.LicencaId);
        }

        var conta = await RegrasCobranca.CalcularAsync(repositorio, licenca, ct).ConfigureAwait(false);
        if (!conta.IsSuccess)
        {
            return conta.Error!;
        }

        var hoje = Ciclos.Hoje(relogio.GetUtcNow(), empresa.FusoHorario);
        return Result<MensalidadeDto>.Success(new MensalidadeDto(
            [.. conta.Value.Itens.Select(i => new ItemMensalidadeDto(i.Tipo.ToString(), i.Descricao, i.Quantidade, i.PrecoUnitario, i.Total))],
            conta.Value.Total,
            [.. conta.Value.Avisos.Select(a => new AvisoMensalidadeDto(a.Codigo, a.Item))],
            licenca.EstaIsenta(hoje),
            licenca.ProximoVencimento));
    }
}
