using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;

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

/// <summary>Leitura de acessos por projeção (porta; implementação na Infrastructure com AsNoTracking).</summary>
public interface IConsultasAcessos
{
    Task<IReadOnlyList<AcessoResumoDto>> ListarAsync(Guid empresaId, string? situacao, string? busca, CancellationToken ct);

    Task<AcessoDetalheDto?> ObterAsync(Guid empresaId, Guid acessoId, DateTimeOffset agora, CancellationToken ct);
}

public sealed record ListarAcessosQuery(Guid EmpresaId, string? Situacao, string? Busca) : IQuery<IReadOnlyList<AcessoResumoDto>>;

public sealed record ObterAcessoQuery(Guid EmpresaId, Guid AcessoId) : IQuery<AcessoDetalheDto>;

public sealed class ListarAcessosHandler(IConsultasAcessos consultas) : IQueryHandler<ListarAcessosQuery, IReadOnlyList<AcessoResumoDto>>
{
    public async Task<Result<IReadOnlyList<AcessoResumoDto>>> Handle(ListarAcessosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Result<IReadOnlyList<AcessoResumoDto>>.Success(
            await consultas.ListarAsync(query.EmpresaId, query.Situacao, string.IsNullOrWhiteSpace(query.Busca) ? null : query.Busca.Trim(), ct)
                .ConfigureAwait(false));
    }
}

public sealed class ObterAcessoHandler(IConsultasAcessos consultas, TimeProvider relogio) : IQueryHandler<ObterAcessoQuery, AcessoDetalheDto>
{
    public async Task<Result<AcessoDetalheDto>> Handle(ObterAcessoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await consultas.ObterAsync(query.EmpresaId, query.AcessoId, relogio.GetUtcNow(), ct).ConfigureAwait(false) is { } acesso
            ? Result<AcessoDetalheDto>.Success(acesso)
            : new Error(Error.Codigos.NaoEncontrado, "Acesso não encontrado.");
    }
}
