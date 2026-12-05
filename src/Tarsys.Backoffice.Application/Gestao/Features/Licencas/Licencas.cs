using System.Globalization;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Licencas;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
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
    DateTimeOffset? ValidaAte) : ICommand<Guid>;

/// <summary>Muda plano e fim da validade, conferindo a versão lida (research R4).</summary>
public sealed record EditarLicencaCommand(Guid Id, string Plano, DateTimeOffset? ValidaAte, string Versao) : ICommand<Unit>;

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

public sealed class RegistrarLicencaHandler(ILicencaRepositorio repositorio, AvisosProdutos avisos, TimeProvider relogio)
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

        var licenca = Licenca.Registrar(command.EmpresaId, produto, command.Plano, Enum.Parse<StatusLicenca>(command.Status),
            command.ValidaDe, command.ValidaAte, relogio.GetUtcNow());
        if (!licenca.IsSuccess)
        {
            return licenca.Error!;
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

        repositorio.DefinirVersaoEsperada(licenca, uint.Parse(command.Versao, NumberStyles.None, CultureInfo.InvariantCulture));
        return RegrasLicenca.Avisar(licenca.Editar(command.Plano, command.ValidaAte, relogio.GetUtcNow()), licenca, avisos);
    }
}

/// <summary>Grava <c>ConfiguracaoTenantAlterada</c> só para o produto da licença, inclusive no cancelamento (spec 004, US4).</summary>
public sealed class MudarStatusLicencaHandler(ILicencaRepositorio repositorio, AvisosProdutos avisos, TimeProvider relogio)
    : ICommandHandler<MudarStatusLicencaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(MudarStatusLicencaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var licenca = await repositorio.ObterAsync(command.Id, ct).ConfigureAwait(false);
        return licenca is null
            ? RegrasLicenca.NaoEncontrada(command.Id)
            : RegrasLicenca.Avisar(licenca.Aplicar(RegrasLicenca.Acoes[command.Acao], relogio.GetUtcNow()), licenca, avisos);
    }
}
