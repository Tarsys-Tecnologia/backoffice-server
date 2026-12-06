using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;

namespace Tarsys.Backoffice.Application.Identidade.Features.Acessos;

public sealed record AcessoResumoDto(Guid Id, string Nome, string Usuario, string? Email, string Cargo, string Situacao, IReadOnlyList<string> Produtos);

public sealed record AcessoDetalheDto(
    Guid Id,
    string Nome,
    string Usuario,
    string? Email,
    string Cargo,
    string Situacao,
    IReadOnlyList<string> Produtos,
    IReadOnlyList<Guid> Unidades,
    bool DoisFatores,
    bool Bloqueado,
    DateTimeOffset? SenhaProvisoriaAte,
    string Versao);

/// <summary>Item da lista paginada da área "Minha empresa" (spec 005, FR-013; contracts/minha-empresa-api "AcessoItem").</summary>
public sealed record AcessoItemDto(
    Guid Id,
    string Nome,
    string Usuario,
    string? Email,
    string Cargo,
    IReadOnlyList<Guid> Unidades,
    IReadOnlyList<string> Produtos,
    string Situacao,
    string Versao);

public sealed record PaginaAcessosDto(IReadOnlyList<AcessoItemDto> Itens, int Total, int Pagina, int TamanhoPagina);

/// <summary>
/// Filtros da lista paginada. <paramref name="SoColaboradoresDasUnidades"/>: alcance do Gerente (só <c>Colaborador</c> com
/// ao menos uma destas unidades); nulo = todos da empresa (research R3).
/// </summary>
public sealed record FiltroAcessos(
    string? Situacao,
    Guid? UnidadeId,
    string? Busca,
    int Pagina,
    int TamanhoPagina,
    IReadOnlyCollection<Guid>? SoColaboradoresDasUnidades);

/// <summary>Leitura de acessos por projeção (porta; implementação na Infrastructure com AsNoTracking).</summary>
public interface IConsultasAcessos
{
    Task<IReadOnlyList<AcessoResumoDto>> ListarAsync(Guid empresaId, string? situacao, string? busca, CancellationToken ct);

    Task<AcessoDetalheDto?> ObterAsync(Guid empresaId, Guid acessoId, DateTimeOffset agora, CancellationToken ct);

    /// <summary>Página por nome (e id, estável entre páginas), com filtros e alcance no SQL (research R3).</summary>
    Task<(IReadOnlyList<AcessoItemDto> Itens, int Total)> ListarPaginaAsync(Guid empresaId, FiltroAcessos filtro, CancellationToken ct);

    /// <summary>Acessos não desativados (Pendente ou Ativo) da empresa por produto (research R7).</summary>
    Task<IReadOnlyDictionary<string, int>> ContarPorProdutoAsync(Guid empresaId, CancellationToken ct);
}

/// <summary>Lista do staff (spec 003): todos os acessos da empresa da rota, sem paginação.</summary>
public sealed record ListarAcessosQuery(Guid EmpresaId, string? Situacao, string? Busca) : IQuery<IReadOnlyList<AcessoResumoDto>>;

public sealed record ObterAcessoQuery(Guid EmpresaId, Guid AcessoId, Solicitante Solicitante) : IQuery<AcessoDetalheDto>;

/// <summary>Lista paginada da área "Minha empresa": só o que quem pede pode ver (spec 005, FR-005, FR-013).</summary>
public sealed record ListarPaginaAcessosQuery(
    Guid EmpresaId,
    Solicitante Solicitante,
    string? Situacao,
    Guid? UnidadeId,
    string? Busca,
    int Pagina,
    int TamanhoPagina) : IQuery<PaginaAcessosDto>;

public sealed class ListarPaginaAcessosValidator : AbstractValidator<ListarPaginaAcessosQuery>
{
    public ListarPaginaAcessosValidator()
    {
        RuleFor(x => x.Situacao).Must(s => Enum.TryParse<SituacaoAcesso>(s, ignoreCase: false, out _))
            .When(x => x.Situacao is not null).WithMessage("Situação: Pendente, Ativo ou Desativado.");
        RuleFor(x => x.Busca).MaximumLength(120);
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.TamanhoPagina).InclusiveBetween(1, 100);
    }
}

public sealed class ListarAcessosHandler(IConsultasAcessos consultas) : IQueryHandler<ListarAcessosQuery, IReadOnlyList<AcessoResumoDto>>
{
    public async Task<Result<IReadOnlyList<AcessoResumoDto>>> Handle(ListarAcessosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Result<IReadOnlyList<AcessoResumoDto>>.Success(
            await consultas.ListarAsync(query.EmpresaId, query.Situacao, Limpar(query.Busca), ct).ConfigureAwait(false));
    }

    internal static string? Limpar(string? busca) => string.IsNullOrWhiteSpace(busca) ? null : busca.Trim();
}

public sealed class ListarPaginaAcessosHandler(IConsultasAcessos consultas, ResolvedorAtor resolvedor)
    : IQueryHandler<ListarPaginaAcessosQuery, PaginaAcessosDto>
{
    public async Task<Result<PaginaAcessosDto>> Handle(ListarPaginaAcessosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var ator = await resolvedor.ResolverAsync(query.EmpresaId, query.Solicitante, ct).ConfigureAwait(false);
        if (!ator.IsSuccess)
        {
            return ator.Error!;
        }

        var alcance = ator.Value is AtorAcessos.Gerente gerente ? gerente.Unidades : null;
        var (itens, total) = await consultas.ListarPaginaAsync(query.EmpresaId,
            new FiltroAcessos(query.Situacao, query.UnidadeId, ListarAcessosHandler.Limpar(query.Busca), query.Pagina, query.TamanhoPagina, alcance),
            ct).ConfigureAwait(false);
        return Result<PaginaAcessosDto>.Success(new PaginaAcessosDto(itens, total, query.Pagina, query.TamanhoPagina));
    }
}

public sealed class ObterAcessoHandler(IConsultasAcessos consultas, ResolvedorAtor resolvedor, TimeProvider relogio)
    : IQueryHandler<ObterAcessoQuery, AcessoDetalheDto>
{
    public async Task<Result<AcessoDetalheDto>> Handle(ObterAcessoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var ator = await resolvedor.ResolverAsync(query.EmpresaId, query.Solicitante, ct).ConfigureAwait(false);
        if (!ator.IsSuccess)
        {
            return ator.Error!;
        }

        // Fora do alcance do Gerente = não existe (FR-005). O Administrador vê o próprio acesso (só não altera, FR-010).
        return await consultas.ObterAsync(query.EmpresaId, query.AcessoId, relogio.GetUtcNow(), ct).ConfigureAwait(false) is { } acesso
               && PoliticaAcessos.PodeVer(ator.Value, Enum.Parse<Cargo>(acesso.Cargo), acesso.Unidades)
            ? Result<AcessoDetalheDto>.Success(acesso)
            : new Error(Error.Codigos.NaoEncontrado, "Acesso não encontrado.");
    }
}
