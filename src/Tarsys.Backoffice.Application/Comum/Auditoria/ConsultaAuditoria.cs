using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Comum.Auditoria;

/// <summary>Registro de auditoria sem o antes e o depois, para a lista ficar leve.</summary>
public sealed record AuditoriaItemDto(
    Guid Id,
    DateTimeOffset OcorreuEm,
    Guid? EmpresaId,
    Guid? UsuarioId,
    string UsuarioNome,
    string Entidade,
    string EntidadeId,
    string Acao,
    string CorrelationId);

/// <summary>O item mais o antes, o depois e o ator, como JSON em texto.</summary>
public sealed record AuditoriaDetalheDto(
    Guid Id,
    DateTimeOffset OcorreuEm,
    Guid? EmpresaId,
    Guid? UsuarioId,
    string UsuarioNome,
    string Entidade,
    string EntidadeId,
    string Acao,
    string CorrelationId,
    string? Antes,
    string? Depois,
    string? Ator);

/// <summary>Leitura de <c>comum.Auditoria</c> pelo staff (spec 009). Porta; o adaptador fica na Infrastructure.</summary>
public interface IConsultasAuditoria
{
    Task<PaginaDto<AuditoriaItemDto>> ListarAsync(ListarAuditoriaQuery query, CancellationToken ct);

    Task<AuditoriaDetalheDto?> ObterAsync(Guid id, CancellationToken ct);
}

public sealed record ListarAuditoriaQuery(
    Guid? EmpresaId,
    string? Entidade,
    string? EntidadeId,
    Guid? UsuarioId,
    DateTimeOffset? De,
    DateTimeOffset? Ate,
    int Pagina = 1,
    int Tamanho = 50) : IQuery<PaginaDto<AuditoriaItemDto>>;

public sealed class ListarAuditoriaValidator : AbstractValidator<ListarAuditoriaQuery>
{
    public ListarAuditoriaValidator()
    {
        RuleFor(x => x.Ate).GreaterThanOrEqualTo(x => x.De!.Value).When(x => x.De is not null && x.Ate is not null)
            .WithMessage("'ate' não pode ser anterior a 'de'.");
        RuleFor(x => x.Entidade).NotEmpty().When(x => !string.IsNullOrWhiteSpace(x.EntidadeId))
            .WithMessage("'entidadeId' exige 'entidade'.");
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1).WithMessage("'pagina' começa em 1.");
        RuleFor(x => x.Tamanho).InclusiveBetween(1, 100).WithMessage("'tamanho' deve ficar entre 1 e 100.");
    }
}

public sealed class ListarAuditoriaHandler(IConsultasAuditoria consultas) : IQueryHandler<ListarAuditoriaQuery, PaginaDto<AuditoriaItemDto>>
{
    public async Task<Result<PaginaDto<AuditoriaItemDto>>> Handle(ListarAuditoriaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Result<PaginaDto<AuditoriaItemDto>>.Success(await consultas.ListarAsync(query, ct).ConfigureAwait(false));
    }
}

public sealed record ObterAuditoriaQuery(Guid Id) : IQuery<AuditoriaDetalheDto>;

public sealed class ObterAuditoriaHandler(IConsultasAuditoria consultas) : IQueryHandler<ObterAuditoriaQuery, AuditoriaDetalheDto>
{
    public async Task<Result<AuditoriaDetalheDto>> Handle(ObterAuditoriaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var registro = await consultas.ObterAsync(query.Id, ct).ConfigureAwait(false);
        return registro is null
            ? new Error(Error.Codigos.NaoEncontrado, $"Registro de auditoria {query.Id} não encontrado.")
            : Result<AuditoriaDetalheDto>.Success(registro);
    }
}
