using System.Globalization;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Application.Gestao.Licencas;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Licencas;

/// <summary>
/// Registra a licença de uma empresa num produto (US2 da spec 002) e grava o <c>TenantProvisionado</c> v2 para o produto
/// dela na mesma transação (spec 004, FR-007).
/// </summary>
public sealed record RegistrarLicencaCommand(
    Guid EmpresaId,
    string Produto,
    string Plano,
    string Status,
    DateTimeOffset ValidaDe,
    DateTimeOffset? ValidaAte,
    IReadOnlyDictionary<string, int>? Limites = null) : ICommand<Guid>;

/// <summary>Muda plano, fim da validade e sobrescrita de limites, conferindo a versão lida (research R4; spec 007, FR-007, FR-008).</summary>
public sealed record EditarLicencaCommand(Guid Id, string Plano, DateTimeOffset? ValidaAte, string Versao,
    IReadOnlyDictionary<string, int>? Limites = null) : ICommand<Unit>;

/// <summary>Ativar, suspender, reativar ou cancelar (research R3).</summary>
public sealed record MudarStatusLicencaCommand(Guid Id, string Acao) : ICommand<Unit>;

internal static class RegrasLicenca
{
    internal static readonly string[] StatusIniciais = [nameof(StatusLicenca.Trial), nameof(StatusLicenca.Ativa)];

    internal static readonly Dictionary<string, AcaoLicenca> Acoes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ativar"] = AcaoLicenca.Ativar,
        ["suspender"] = AcaoLicenca.Suspender,
        ["reativar"] = AcaoLicenca.Reativar,
        ["cancelar"] = AcaoLicenca.Cancelar,
    };

    internal static bool VersaoValida(string? versao) =>
        uint.TryParse(versao, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    internal static Error NaoEncontrada(Guid id) => new(Error.Codigos.NaoEncontrado, $"Licença {id} não encontrada.");

    internal static Error PlanoInexistente(string produto, string codigo) =>
        Error.Validacao(new Dictionary<string, string[]> { ["plano"] = [$"Plano {codigo} não existe no {produto}."] });

    /// <summary>Mudança aceita avisa o produto da licença; recusada não grava evento.</summary>
    internal static Result<Unit> Avisar(Result<Unit> resultado, Licenca licenca, AvisosProdutos avisos)
    {
        if (resultado.IsSuccess)
        {
            avisos.ConfiguracaoAlterada(licenca.EmpresaId, licenca.Produto);
        }

        return resultado;
    }
}

public sealed class RegistrarLicencaValidator : AbstractValidator<RegistrarLicencaCommand>
{
    public RegistrarLicencaValidator()
    {
        RuleFor(x => x.Produto).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Plano).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Status).Must(s => RegrasLicenca.StatusIniciais.Contains(s, StringComparer.Ordinal))
            .WithMessage("A licença nasce Trial ou Ativa.");
        RuleFor(x => x.ValidaAte).GreaterThan(x => x.ValidaDe).When(x => x.ValidaAte is not null)
            .WithMessage("O fim da validade precisa ser depois do início.");
    }
}

public sealed class EditarLicencaValidator : AbstractValidator<EditarLicencaCommand>
{
    public EditarLicencaValidator()
    {
        RuleFor(x => x.Plano).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Versao).Must(RegrasLicenca.VersaoValida).WithMessage("Envie a versao que veio na leitura da licença.");
    }
}

public sealed class MudarStatusLicencaValidator : AbstractValidator<MudarStatusLicencaCommand>
{
    public MudarStatusLicencaValidator() =>
        RuleFor(x => x.Acao).Must(a => a is not null && RegrasLicenca.Acoes.ContainsKey(a))
            .WithMessage("Ação deve ser ativar, suspender, reativar ou cancelar.");
}

/// <summary>Licença criada Ativa com mensalidade &gt; 0 exige documento e gera a primeira fatura (spec 008, FR-005, FR-027).</summary>
public sealed class RegistrarLicencaHandler(ILicencaRepositorio repositorio, AvisosProdutos avisos, Faturamento faturamento, TimeProvider relogio)
    : ICommandHandler<RegistrarLicencaCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RegistrarLicencaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterEmpresaAsync(command.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Empresa {command.EmpresaId} não encontrada.");
        }

        if (empresa.Status == StatusEmpresa.Desativada)
        {
            return new Error(Error.Codigos.RegraNegocio, "A empresa está desativada. Reative antes de registrar licença.");
        }

        var produto = await repositorio.ObterProdutoAsync(command.Produto, ct).ConfigureAwait(false);
        if (produto is null)
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["produto"] = ["Produto desconhecido. Use CRM ou TARSYSBOT."] });
        }

        // Produto não vendido não tem plano: a recusa vem antes de procurar o plano.
        if (!produto.Licenciavel)
        {
            return new Error(Error.Codigos.RegraNegocio, $"O produto {produto.Codigo} não é vendido; não recebe licença.");
        }

        if (await repositorio.ObterPlanoAsync(produto.Codigo, command.Plano.Trim(), ct).ConfigureAwait(false) is not { } plano)
        {
            return RegrasLicenca.PlanoInexistente(produto.Codigo, command.Plano.Trim());
        }

        var agora = relogio.GetUtcNow();
        var licenca = Licenca.Registrar(command.EmpresaId, produto, plano, Enum.Parse<StatusLicenca>(command.Status),
            command.ValidaDe, command.ValidaAte, command.Limites, agora);
        if (!licenca.IsSuccess)
        {
            return licenca.Error!;
        }

        if (licenca.Value.Status == StatusLicenca.Ativa
            && await faturamento.AtivacaoPagaAsync(empresa, licenca.Value, agora, ct).ConfigureAwait(false) is { IsSuccess: false } cobranca)
        {
            return cobranca.Error!;
        }

        // Uma vigente por produto: garantida pelo índice IX_Licenca_Vigente, traduzido para CONFLITO (research R2, R3).
        repositorio.Adicionar(licenca.Value);
        await avisos.ProvisionarAsync(empresa, licenca.Value, ct).ConfigureAwait(false);
        return Result<Guid>.Success(licenca.Value.Id);
    }
}

/// <summary>Grava <c>ConfiguracaoTenantAlterada</c> só para o produto da licença (spec 004, US4).</summary>
public sealed class EditarLicencaHandler(ILicencaRepositorio repositorio, AvisosProdutos avisos, TimeProvider relogio)
    : ICommandHandler<EditarLicencaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EditarLicencaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var licenca = await repositorio.ObterAsync(command.Id, ct).ConfigureAwait(false);
        if (licenca is null)
        {
            return RegrasLicenca.NaoEncontrada(command.Id);
        }

        if (await repositorio.ObterPlanoAsync(licenca.Produto, command.Plano.Trim(), ct).ConfigureAwait(false) is not { } plano)
        {
            return RegrasLicenca.PlanoInexistente(licenca.Produto, command.Plano.Trim());
        }

        repositorio.DefinirVersaoEsperada(licenca, uint.Parse(command.Versao, NumberStyles.None, CultureInfo.InvariantCulture));
        return RegrasLicenca.Avisar(licenca.Editar(plano, command.ValidaAte, command.Limites, relogio.GetUtcNow()), licenca, avisos);
    }
}

/// <summary>
/// Grava <c>ConfiguracaoTenantAlterada</c> só para o produto da licença, inclusive no cancelamento (spec 004, US4). Spec 008:
/// ativar com mensalidade &gt; 0 começa a cobrança (FR-005); reativar não cobra os meses suspensos (Q6).
/// </summary>
public sealed class MudarStatusLicencaHandler(ILicencaRepositorio repositorio, ICobrancaRepositorio cobranca, AvisosProdutos avisos,
    Faturamento faturamento, TimeProvider relogio)
    : ICommandHandler<MudarStatusLicencaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(MudarStatusLicencaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var licenca = await repositorio.ObterAsync(command.Id, ct).ConfigureAwait(false);
        if (licenca is null)
        {
            return RegrasLicenca.NaoEncontrada(command.Id);
        }

        var agora = relogio.GetUtcNow();
        var acao = RegrasLicenca.Acoes[command.Acao];
        var aplicado = licenca.Aplicar(acao, agora);
        if (aplicado.IsSuccess && acao is AcaoLicenca.Ativar or AcaoLicenca.Reativar
            && await cobranca.LerEmpresaAsync(licenca.EmpresaId, ct).ConfigureAwait(false) is { } empresa)
        {
            if (acao == AcaoLicenca.Reativar)
            {
                licenca.ReajustarCiclo(Ciclos.Hoje(agora, empresa.FusoHorario));
            }
            else if (await faturamento.AtivacaoPagaAsync(empresa, licenca, agora, ct).ConfigureAwait(false) is { IsSuccess: false } paga)
            {
                return paga.Error!;
            }
        }

        return RegrasLicenca.Avisar(aplicado, licenca, avisos);
    }
}
