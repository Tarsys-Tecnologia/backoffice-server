using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Outbox;

/// <summary>Item da outbox que esgotou as tentativas. Nunca traz o corpo do evento nem o conteúdo do e-mail (FR-018).</summary>
public sealed record FalhaOutboxDto(
    Guid Id,
    string Tipo,
    string? EventType,
    int? Versao,
    string Destino,
    Guid? EmpresaId,
    DateTimeOffset CriadoEm,
    int Tentativas,
    string? UltimoErro);

public enum DesfechoReenvio
{
    Reenviado,
    NaoEncontrado,
    NaoFalhou,
}

/// <summary>
/// Administração da outbox pelo staff (spec 004, US6, research R10). Porta; a implementação fica na Infrastructure, sobre
/// a tabela da outbox, na transação do caso de uso.
/// </summary>
public interface IOutboxAdministracao
{
    /// <summary>Itens <c>Falhou</c>, mais antigos primeiro.</summary>
    Task<PaginaDto<FalhaOutboxDto>> ListarFalhasAsync(string? destino, string? tipo, Guid? empresaId, int pagina, int tamanhoPagina,
        CancellationToken ct);

    /// <summary>Volta um item <c>Falhou</c> para <c>Pendente</c>, tentativas zeradas e próxima tentativa agora; mesmo id.</summary>
    Task<DesfechoReenvio> ReenviarAsync(Guid id, CancellationToken ct);

    /// <summary>Volta todos os <c>Falhou</c> do destino para <c>Pendente</c>; devolve quantos.</summary>
    Task<int> ReenviarDestinoAsync(string destino, CancellationToken ct);
}

internal static class RegrasOutbox
{
    internal const string Entidade = "Comum.Outbox";
    internal static readonly string[] Tipos = ["Webhook", "Email"];
}

public sealed record ListarFalhasOutboxQuery(string? Destino, string? Tipo, Guid? EmpresaId, int Pagina = 1, int TamanhoPagina = 20)
    : IQuery<PaginaDto<FalhaOutboxDto>>;

public sealed class ListarFalhasOutboxValidator : AbstractValidator<ListarFalhasOutboxQuery>
{
    public ListarFalhasOutboxValidator()
    {
        RuleFor(x => x.Destino).MaximumLength(50);
        RuleFor(x => x.Tipo).Must(t => RegrasOutbox.Tipos.Contains(t, StringComparer.Ordinal)).When(x => x.Tipo is not null)
            .WithMessage("Tipo deve ser Webhook ou Email.");
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.TamanhoPagina).InclusiveBetween(1, 100);
    }
}

public sealed class ListarFalhasOutboxHandler(IOutboxAdministracao outbox) : IQueryHandler<ListarFalhasOutboxQuery, PaginaDto<FalhaOutboxDto>>
{
    public async Task<Result<PaginaDto<FalhaOutboxDto>>> Handle(ListarFalhasOutboxQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var destino = string.IsNullOrWhiteSpace(query.Destino) ? null : query.Destino.Trim();
        return Result<PaginaDto<FalhaOutboxDto>>.Success(
            await outbox.ListarFalhasAsync(destino, query.Tipo, query.EmpresaId, query.Pagina, query.TamanhoPagina, ct).ConfigureAwait(false));
    }
}

/// <summary>Reenvia um item <c>Falhou</c> (FR-019); a ação fica na auditoria.</summary>
public sealed record ReenviarOutboxCommand(Guid Id) : ICommand<Unit>;

public sealed class ReenviarOutboxHandler(IOutboxAdministracao outbox, IAuditoria auditoria) : ICommandHandler<ReenviarOutboxCommand, Unit>
{
    public async Task<Result<Unit>> Handle(ReenviarOutboxCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        switch (await outbox.ReenviarAsync(command.Id, ct).ConfigureAwait(false))
        {
            case DesfechoReenvio.NaoEncontrado:
                return new Error(Error.Codigos.NaoEncontrado, $"Item {command.Id} não encontrado na outbox.");
            case DesfechoReenvio.NaoFalhou:
                return new Error(Error.Codigos.RegraNegocio, "Só volta para a fila o item que falhou de vez.");
            default:
                auditoria.Registrar(RegrasOutbox.Entidade, command.Id.ToString(), "Reenviar", null);
                return Result<Unit>.Success(Unit.Value);
        }
    }
}

/// <summary>Reenvia todos os <c>Falhou</c> de um destino (FR-019); a quantidade fica na auditoria.</summary>
public sealed record ReenviarOutboxDestinoCommand(string Destino) : ICommand<int>;

public sealed class ReenviarOutboxDestinoValidator : AbstractValidator<ReenviarOutboxDestinoCommand>
{
    public ReenviarOutboxDestinoValidator() => RuleFor(x => x.Destino).NotEmpty().MaximumLength(50);
}

public sealed class ReenviarOutboxDestinoHandler(IOutboxAdministracao outbox, IAuditoria auditoria)
    : ICommandHandler<ReenviarOutboxDestinoCommand, int>
{
    public async Task<Result<int>> Handle(ReenviarOutboxDestinoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var destino = command.Destino.Trim();
        var quantidade = await outbox.ReenviarDestinoAsync(destino, ct).ConfigureAwait(false);
        auditoria.Registrar(RegrasOutbox.Entidade, destino, "ReenviarDestino", new { quantidade });
        return Result<int>.Success(quantidade);
    }
}
