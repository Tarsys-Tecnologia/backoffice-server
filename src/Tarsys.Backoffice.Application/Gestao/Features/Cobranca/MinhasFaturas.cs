using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

public sealed record CobrancaPixDto(Guid FaturaId, string CodigoPix, string? QrBase64, DateTimeOffset ExpiraEm, long Valor);

/// <summary>Faturas da própria empresa (FR-021). A empresa e o acesso vêm do token; o cargo é relido no banco.</summary>
public sealed record ListarMinhasFaturasQuery(Guid EmpresaId, Guid AcessoId, string? Situacao, int Pagina = 1, int Tamanho = 20)
    : IQuery<PaginaFaturasDto>;

public sealed record ObterMinhaFaturaQuery(Guid EmpresaId, Guid AcessoId, Guid FaturaId) : IQuery<FaturaClienteDto>;

/// <summary>Cria ou devolve a cobrança Pix da fatura (FR-009).</summary>
public sealed record PedirPixCommand(Guid EmpresaId, Guid AcessoId, Guid FaturaId) : ICommand<CobrancaPixDto>;

internal static class RegrasMinhasFaturas
{
    internal static readonly string[] Situacoes = Enum.GetNames<SituacaoFatura>();

    internal static Error Proibido() => new(Error.Codigos.Proibido, "Só o Administrador da empresa vê e paga as faturas.");

    internal static async Task<Error?> ConferirAdministradorAsync(IContatosDaEmpresa contatos, Guid empresaId, Guid acessoId, CancellationToken ct) =>
        await contatos.AdministradorAtivoAsync(empresaId, acessoId, ct).ConfigureAwait(false) ? null : Proibido();
}

public sealed class ListarMinhasFaturasValidator : AbstractValidator<ListarMinhasFaturasQuery>
{
    public ListarMinhasFaturasValidator()
    {
        RuleFor(x => x.Situacao).Must(s => RegrasMinhasFaturas.Situacoes.Contains(s, StringComparer.Ordinal)).When(x => x.Situacao is not null)
            .WithMessage("Situação deve ser Aberta, Vencida, Paga ou Cancelada.");
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Tamanho).InclusiveBetween(1, 100);
    }
}

public sealed class ListarMinhasFaturasHandler(IContatosDaEmpresa contatos, IConsultasCobranca consultas, Faturamento faturamento)
    : IQueryHandler<ListarMinhasFaturasQuery, PaginaFaturasDto>
{
    public async Task<Result<PaginaFaturasDto>> Handle(ListarMinhasFaturasQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await RegrasMinhasFaturas.ConferirAdministradorAsync(contatos, query.EmpresaId, query.AcessoId, ct).ConfigureAwait(false) is { } proibido)
        {
            return proibido;
        }

        var pagina = await consultas.ListarAsync(new FiltroFaturas(query.EmpresaId, null, query.Situacao, null, null, null, query.Pagina, query.Tamanho), ct)
            .ConfigureAwait(false);
        return Result<PaginaFaturasDto>.Success(pagina with { Itens = await SuspensaoPrevista.PreencherAsync(pagina.Itens, faturamento, ct).ConfigureAwait(false) });
    }
}

public sealed class ObterMinhaFaturaHandler(IContatosDaEmpresa contatos, IConsultasCobranca consultas, Faturamento faturamento)
    : IQueryHandler<ObterMinhaFaturaQuery, FaturaClienteDto>
{
    public async Task<Result<FaturaClienteDto>> Handle(ObterMinhaFaturaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await RegrasMinhasFaturas.ConferirAdministradorAsync(contatos, query.EmpresaId, query.AcessoId, ct).ConfigureAwait(false) is { } proibido)
        {
            return proibido;
        }

        if (await consultas.ObterAsync(query.FaturaId, ct).ConfigureAwait(false) is not { } f || f.EmpresaId != query.EmpresaId)
        {
            return RegrasCobranca.FaturaNaoEncontrada(query.FaturaId);
        }

        var suspensao = await SuspensaoPrevista.DaFaturaAsync(f.EmpresaId, f.Situacao, f.Vencimento, faturamento, ct).ConfigureAwait(false);
        return Result<FaturaClienteDto>.Success(new FaturaClienteDto(f.Id, f.EmpresaId, f.EmpresaCodigo, f.LicencaId, f.Produto, f.CicloInicio,
            f.CicloFim, f.Vencimento, f.Situacao, f.Total, f.Conferir, suspensao, f.Itens, f.PagaEm));
    }
}

/// <summary>
/// Reaproveita a cobrança válida; senão cria outra no gateway, valendo até a data da suspensão (vencimento + tolerância),
/// presa a [30 min, 30 dias] (R6). Gateway fora do ar → 503 sem mudar a fatura.
/// </summary>
public sealed class PedirPixHandler(IContatosDaEmpresa contatos, ICobrancaRepositorio repositorio, IGatewayPagamento gateway, Faturamento faturamento,
    TimeProvider relogio) : ICommandHandler<PedirPixCommand, CobrancaPixDto>
{
    private static readonly TimeSpan _minimo = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan _maximo = TimeSpan.FromDays(30);

    public async Task<Result<CobrancaPixDto>> Handle(PedirPixCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await RegrasMinhasFaturas.ConferirAdministradorAsync(contatos, command.EmpresaId, command.AcessoId, ct).ConfigureAwait(false) is { } proibido)
        {
            return proibido;
        }

        if (await repositorio.ObterFaturaAsync(command.FaturaId, ct).ConfigureAwait(false) is not { } fatura || fatura.EmpresaId != command.EmpresaId
            || await repositorio.LerEmpresaAsync(fatura.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return RegrasCobranca.FaturaNaoEncontrada(command.FaturaId);
        }

        if (fatura.PodeCobrar() is { } final)
        {
            return final;
        }

        if (await repositorio.ObterLicencaAsync(fatura.LicencaId, ct).ConfigureAwait(false) is { Status: StatusLicenca.Cancelada })
        {
            return new Error(Error.Codigos.RegraNegocio, "A licença desta fatura foi cancelada. Fale com a Tarsys para pagar.");
        }

        var agora = relogio.GetUtcNow();
        if (fatura.CobrancaVigente(agora) is { } vigente)
        {
            return Result<CobrancaPixDto>.Success(new CobrancaPixDto(fatura.Id, vigente.CodigoPix, vigente.QrBase64, vigente.ExpiraEm, vigente.Valor));
        }

        var email = await contatos.EmailDoAcessoAsync(command.AcessoId, ct).ConfigureAwait(false) ?? empresa.ContatoEmail;
        if (string.IsNullOrWhiteSpace(email))
        {
            return new Error(Error.Codigos.RegraNegocio, "Cadastre um e-mail no seu acesso para pagar com Pix.");
        }

        var tolerancia = await faturamento.ParametroAsync(Faturamento.Tolerancia, empresa.Id, ct).ConfigureAwait(false);
        var limite = Ciclos.InicioDoDia(Inadimplencia.SuspensaoPrevistaEm(fatura.Vencimento, tolerancia), empresa.FusoHorario);
        var validade = TimeSpan.FromTicks(Math.Clamp((limite - agora).Ticks, _minimo.Ticks, _maximo.Ticks));
        var cobrancaId = Guid.CreateVersion7();
        var criada = await gateway.CriarCobrancaPixAsync(new PedidoCobranca(cobrancaId, fatura.Id, fatura.Total,
            $"Tarsys {fatura.Produto} — {Dinheiro.Data(fatura.CicloInicio)} a {Dinheiro.Data(fatura.CicloFim)}", email, empresa.Documento, validade), ct)
            .ConfigureAwait(false);
        if (!criada.IsSuccess)
        {
            return criada.Error!;
        }

        var cobranca = fatura.AdicionarCobranca(cobrancaId, gateway.Provedor, criada.Value!.IdExterno, criada.Value.CodigoPix, criada.Value.QrBase64,
            criada.Value.ExpiraEm, agora);
        return cobranca.IsSuccess
            ? Result<CobrancaPixDto>.Success(new CobrancaPixDto(fatura.Id, cobranca.Value!.CodigoPix, cobranca.Value.QrBase64, cobranca.Value.ExpiraEm,
                cobranca.Value.Valor))
            : cobranca.Error!;
    }
}
