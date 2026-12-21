using System.Globalization;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;

namespace Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

public sealed record FaturaResumoDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaCodigo,
    Guid LicencaId,
    string Produto,
    DateOnly CicloInicio,
    DateOnly CicloFim,
    DateOnly Vencimento,
    string Situacao,
    long Total,
    bool Conferir,
    DateOnly? SuspensaoPrevistaEm);

public sealed record PaginaFaturasDto(IReadOnlyList<FaturaResumoDto> Itens, int Total);

public sealed record CobrancaDto(Guid Id, string Provedor, string IdExterno, string Situacao, DateTimeOffset ExpiraEm);

public sealed record PagamentoDto(string Forma, long Valor, DateTimeOffset PagoEm, string? Observacao);

/// <summary>Detalhe da fatura para o staff (FR-018), com cobranças, pagamentos e motivos.</summary>
public sealed record FaturaDetalheDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaCodigo,
    Guid LicencaId,
    string Produto,
    DateOnly CicloInicio,
    DateOnly CicloFim,
    DateOnly Vencimento,
    string Situacao,
    long Total,
    bool Conferir,
    DateOnly? SuspensaoPrevistaEm,
    DateOnly VencimentoOriginal,
    IReadOnlyList<ItemMensalidadeDto> Itens,
    IReadOnlyList<CobrancaDto> Cobrancas,
    IReadOnlyList<PagamentoDto> Pagamentos,
    string? MotivoConferencia,
    string? MotivoCancelamento,
    string? MotivoProrrogacao,
    DateTimeOffset? PagaEm,
    string Versao);

/// <summary>Fatura vista pelo Administrador do cliente (FR-021): sem cobranças, pagamentos nem observações internas.</summary>
public sealed record FaturaClienteDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaCodigo,
    Guid LicencaId,
    string Produto,
    DateOnly CicloInicio,
    DateOnly CicloFim,
    DateOnly Vencimento,
    string Situacao,
    long Total,
    bool Conferir,
    DateOnly? SuspensaoPrevistaEm,
    IReadOnlyList<ItemMensalidadeDto> Itens,
    DateTimeOffset? PagaEm);

public sealed record FiltroFaturas(Guid? EmpresaId, string? Produto, string? Situacao, bool? Conferir, DateOnly? VencimentoDe, DateOnly? VencimentoAte,
    int Pagina, int Tamanho);

/// <summary>Leitura das faturas por projeção (porta; AsNoTracking na Infrastructure). <c>SuspensaoPrevistaEm</c> vem nulo daqui.</summary>
public interface IConsultasCobranca
{
    Task<PaginaFaturasDto> ListarAsync(FiltroFaturas filtro, CancellationToken ct);

    Task<FaturaDetalheDto?> ObterAsync(Guid id, CancellationToken ct);
}

internal static class SuspensaoPrevista
{
    /// <summary>Data da suspensão das faturas em aberto (vencimento + tolerância da empresa + 1, FR-015).</summary>
    internal static async Task<IReadOnlyList<FaturaResumoDto>> PreencherAsync(IReadOnlyList<FaturaResumoDto> faturas, Faturamento faturamento,
        CancellationToken ct)
    {
        var tolerancias = new Dictionary<Guid, int>();
        var resultado = new List<FaturaResumoDto>(faturas.Count);
        foreach (var fatura in faturas)
        {
            resultado.Add(fatura with { SuspensaoPrevistaEm = await CalcularAsync(fatura.EmpresaId, fatura.Situacao, fatura.Vencimento) });
        }

        return resultado;

        async Task<DateOnly?> CalcularAsync(Guid empresaId, string situacao, DateOnly vencimento)
        {
            if (situacao is not (nameof(SituacaoFatura.Aberta) or nameof(SituacaoFatura.Vencida)))
            {
                return null;
            }

            if (!tolerancias.TryGetValue(empresaId, out var tolerancia))
            {
                tolerancia = await faturamento.ParametroAsync(Faturamento.Tolerancia, empresaId, ct).ConfigureAwait(false);
                tolerancias[empresaId] = tolerancia;
            }

            return Inadimplencia.SuspensaoPrevistaEm(vencimento, tolerancia);
        }
    }

    internal static async Task<DateOnly?> DaFaturaAsync(Guid empresaId, string situacao, DateOnly vencimento, Faturamento faturamento,
        CancellationToken ct) =>
        situacao is nameof(SituacaoFatura.Aberta) or nameof(SituacaoFatura.Vencida)
            ? Inadimplencia.SuspensaoPrevistaEm(vencimento, await faturamento.ParametroAsync(Faturamento.Tolerancia, empresaId, ct).ConfigureAwait(false))
            : null;
}

/// <summary>Faturas para o staff (FR-018), mais antigas no fim: ordem por vencimento decrescente.</summary>
public sealed record ListarFaturasQuery(Guid? EmpresaId, string? Produto, string? Situacao, bool? Conferir, DateOnly? VencimentoDe,
    DateOnly? VencimentoAte, int Pagina = 1, int Tamanho = 20) : IQuery<PaginaFaturasDto>;

public sealed record ObterFaturaQuery(Guid FaturaId) : IQuery<FaturaDetalheDto>;

/// <summary>Baixa manual (FR-019): pago fora do gateway; cancela a cobrança Pix pendente e pode reativar a licença.</summary>
public sealed record BaixarFaturaCommand(Guid FaturaId, DateTimeOffset? PagoEm, string? Observacao, string? Versao) : ICommand<Unit>;

public sealed record ProrrogarFaturaCommand(Guid FaturaId, DateOnly? Vencimento, string? Motivo, string? Versao) : ICommand<Unit>;

public sealed record CancelarFaturaCommand(Guid FaturaId, string? Motivo, string? Versao) : ICommand<Unit>;

/// <summary>Isenção da licença (FR-020): enquanto vale, o processo diário não gera fatura (o ciclo anda).</summary>
public sealed record IsentarLicencaCommand(Guid LicencaId, string? Motivo, DateOnly? Ate) : ICommand<Unit>;

public sealed record RemoverIsencaoCommand(Guid LicencaId) : ICommand<Unit>;

public sealed class ListarFaturasValidator : AbstractValidator<ListarFaturasQuery>
{
    public ListarFaturasValidator(ICatalogoProdutos catalogo)
    {
        RuleFor(x => x.Situacao).Must(s => Enum.GetNames<SituacaoFatura>().Contains(s, StringComparer.Ordinal)).When(x => x.Situacao is not null)
            .WithMessage("Situação deve ser Aberta, Vencida, Paga ou Cancelada.");
        RuleFor(x => x.Produto).MustAsync((p, ct) => catalogo.DeClienteAsync(p, ct)).When(x => x.Produto is not null)
            .WithMessage(RegrasCobranca.MensagemProduto);
        RuleFor(x => x.VencimentoAte).GreaterThanOrEqualTo(x => x.VencimentoDe).When(x => x.VencimentoDe is not null && x.VencimentoAte is not null)
            .WithMessage("O fim do período vem depois do início.");
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Tamanho).InclusiveBetween(1, 100);
    }
}

internal static class RegrasFaturas
{
    internal const string MensagemVersao = "Envie a versao que veio na leitura da fatura.";

    internal static uint Versao(string? versao) => uint.Parse(versao!, NumberStyles.None, CultureInfo.InvariantCulture);
}

public sealed class BaixarFaturaValidator : AbstractValidator<BaixarFaturaCommand>
{
    public BaixarFaturaValidator()
    {
        RuleFor(x => x.PagoEm).NotNull().WithMessage("Informe quando foi pago.");
        RuleFor(x => x.Observacao).NotEmpty().MinimumLength(3).MaximumLength(500).WithMessage("Escreva como foi pago (3 a 500 caracteres).");
        RuleFor(x => x.Versao).Must(RegrasCobranca.VersaoValida).WithMessage(RegrasFaturas.MensagemVersao);
    }
}

public sealed class ProrrogarFaturaValidator : AbstractValidator<ProrrogarFaturaCommand>
{
    public ProrrogarFaturaValidator()
    {
        RuleFor(x => x.Vencimento).NotNull().WithMessage("Informe o novo vencimento.");
        RuleFor(x => x.Motivo).NotEmpty().MinimumLength(3).MaximumLength(200).WithMessage("Escreva o motivo (3 a 200 caracteres).");
        RuleFor(x => x.Versao).Must(RegrasCobranca.VersaoValida).WithMessage(RegrasFaturas.MensagemVersao);
    }
}

public sealed class CancelarFaturaValidator : AbstractValidator<CancelarFaturaCommand>
{
    public CancelarFaturaValidator()
    {
        RuleFor(x => x.Motivo).NotEmpty().MinimumLength(3).MaximumLength(200).WithMessage("Escreva o motivo (3 a 200 caracteres).");
        RuleFor(x => x.Versao).Must(RegrasCobranca.VersaoValida).WithMessage(RegrasFaturas.MensagemVersao);
    }
}

public sealed class IsentarLicencaValidator : AbstractValidator<IsentarLicencaCommand>
{
    public IsentarLicencaValidator() =>
        RuleFor(x => x.Motivo).NotEmpty().MinimumLength(3).MaximumLength(200).WithMessage("Escreva o motivo da isenção (3 a 200 caracteres).");
}

public sealed class ListarFaturasHandler(IConsultasCobranca consultas, Faturamento faturamento) : IQueryHandler<ListarFaturasQuery, PaginaFaturasDto>
{
    public async Task<Result<PaginaFaturasDto>> Handle(ListarFaturasQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var pagina = await consultas.ListarAsync(new FiltroFaturas(query.EmpresaId, query.Produto, query.Situacao, query.Conferir, query.VencimentoDe,
            query.VencimentoAte, query.Pagina, query.Tamanho), ct).ConfigureAwait(false);
        return Result<PaginaFaturasDto>.Success(pagina with { Itens = await SuspensaoPrevista.PreencherAsync(pagina.Itens, faturamento, ct).ConfigureAwait(false) });
    }
}

public sealed class ObterFaturaHandler(IConsultasCobranca consultas, Faturamento faturamento) : IQueryHandler<ObterFaturaQuery, FaturaDetalheDto>
{
    public async Task<Result<FaturaDetalheDto>> Handle(ObterFaturaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await consultas.ObterAsync(query.FaturaId, ct).ConfigureAwait(false) is not { } f)
        {
            return RegrasCobranca.FaturaNaoEncontrada(query.FaturaId);
        }

        return Result<FaturaDetalheDto>.Success(f with
        {
            SuspensaoPrevistaEm = await SuspensaoPrevista.DaFaturaAsync(f.EmpresaId, f.Situacao, f.Vencimento, faturamento, ct).ConfigureAwait(false),
        });
    }
}

public sealed class BaixarFaturaHandler(ICobrancaRepositorio repositorio, IGatewayPagamento gateway, Faturamento faturamento, IUsuarioAtual usuario,
    TimeProvider relogio) : ICommandHandler<BaixarFaturaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(BaixarFaturaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterFaturaAsync(command.FaturaId, ct).ConfigureAwait(false) is not { } fatura
            || await repositorio.LerEmpresaAsync(fatura.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return RegrasCobranca.FaturaNaoEncontrada(command.FaturaId);
        }

        repositorio.DefinirVersaoEsperada(fatura, RegrasFaturas.Versao(command.Versao));
        var agora = relogio.GetUtcNow();
        var baixa = fatura.BaixarManual(command.PagoEm!.Value, command.Observacao!, usuario.AcessoId, agora);
        if (!baixa.IsSuccess)
        {
            return baixa.Error!;
        }

        await faturamento.ReativarSePuderAsync(empresa, fatura, agora, ct).ConfigureAwait(false);
        foreach (var idExterno in baixa.Value!)
        {
            await gateway.CancelarAsync(idExterno, ct).ConfigureAwait(false);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class ProrrogarFaturaHandler(ICobrancaRepositorio repositorio, TimeProvider relogio) : ICommandHandler<ProrrogarFaturaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(ProrrogarFaturaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterFaturaAsync(command.FaturaId, ct).ConfigureAwait(false) is not { } fatura
            || await repositorio.LerEmpresaAsync(fatura.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return RegrasCobranca.FaturaNaoEncontrada(command.FaturaId);
        }

        repositorio.DefinirVersaoEsperada(fatura, RegrasFaturas.Versao(command.Versao));
        var agora = relogio.GetUtcNow();
        return fatura.Prorrogar(command.Vencimento!.Value, command.Motivo!, Ciclos.Hoje(agora, empresa.FusoHorario), agora);
    }
}

public sealed class CancelarFaturaHandler(ICobrancaRepositorio repositorio, IGatewayPagamento gateway, TimeProvider relogio)
    : ICommandHandler<CancelarFaturaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(CancelarFaturaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterFaturaAsync(command.FaturaId, ct).ConfigureAwait(false) is not { } fatura)
        {
            return RegrasCobranca.FaturaNaoEncontrada(command.FaturaId);
        }

        repositorio.DefinirVersaoEsperada(fatura, RegrasFaturas.Versao(command.Versao));
        var cancelada = fatura.Cancelar(command.Motivo!, relogio.GetUtcNow());
        if (!cancelada.IsSuccess)
        {
            return cancelada.Error!;
        }

        foreach (var idExterno in cancelada.Value!)
        {
            await gateway.CancelarAsync(idExterno, ct).ConfigureAwait(false);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class IsentarLicencaHandler(ICobrancaRepositorio repositorio, TimeProvider relogio) : ICommandHandler<IsentarLicencaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(IsentarLicencaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterLicencaAsync(command.LicencaId, ct).ConfigureAwait(false) is not { } licenca
            || await repositorio.LerEmpresaAsync(licenca.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return RegrasCobranca.LicencaNaoEncontrada(command.LicencaId);
        }

        return licenca.Isentar(command.Motivo!, command.Ate, Ciclos.Hoje(relogio.GetUtcNow(), empresa.FusoHorario));
    }
}

public sealed class RemoverIsencaoHandler(ICobrancaRepositorio repositorio) : ICommandHandler<RemoverIsencaoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RemoverIsencaoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterLicencaAsync(command.LicencaId, ct).ConfigureAwait(false) is not { } licenca)
        {
            return RegrasCobranca.LicencaNaoEncontrada(command.LicencaId);
        }

        licenca.RemoverIsencao();
        return Result<Unit>.Success(Unit.Value);
    }
}
