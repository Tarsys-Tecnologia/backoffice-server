using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.Application.Identidade.Features.Suporte;

public sealed record PaginaSessoesSuporteDto(IReadOnlyList<SessaoSuporteDto> Itens, int Total, int Pagina, int TamanhoPagina);

/// <summary>Filtros da lista; <paramref name="Situacao"/> é traduzida em SQL pela hora <c>agora</c> (research R8).</summary>
public sealed record FiltroSessoesSuporte(Guid? EmpresaId, Guid? StaffId, string? Produto, SituacaoSessaoSuporte? Situacao, int Pagina, int TamanhoPagina);

/// <summary>Leitura das sessões de suporte sem rastreamento (porta; implementação na Infrastructure).</summary>
public interface IConsultasSuporte
{
    /// <summary>Página do início mais recente para o mais antigo (e id, estável entre páginas).</summary>
    Task<(IReadOnlyList<SessaoSuporte> Itens, int Total)> ListarAsync(FiltroSessoesSuporte filtro, DateTimeOffset agora, CancellationToken ct);

    Task<SessaoSuporte?> ObterAsync(Guid id, CancellationToken ct);
}

/// <summary>Lista do registro de sessões de suporte (spec 006, FR-017).</summary>
public sealed record ListarSessoesSuporteQuery(Guid? EmpresaId, Guid? StaffId, string? Produto, string? Situacao, int Pagina = 1, int TamanhoPagina = 50)
    : IQuery<PaginaSessoesSuporteDto>;

/// <summary>Detalhe de uma sessão de suporte (spec 006, FR-018).</summary>
public sealed record ObterSessaoSuporteQuery(Guid Id) : IQuery<SessaoSuporteDto>;

public sealed class ListarSessoesSuporteQueryValidator : AbstractValidator<ListarSessoesSuporteQuery>
{
    public ListarSessoesSuporteQueryValidator(ICatalogoProdutos catalogo)
    {
        RuleFor(x => x.Produto).MustAsync((p, ct) => catalogo.DeClienteAsync(p, ct))
            .When(x => x.Produto is not null).WithMessage("Produto desconhecido.");
        RuleFor(x => x.Situacao).Must(s => Enum.TryParse<SituacaoSessaoSuporte>(s, ignoreCase: false, out _))
            .When(x => x.Situacao is not null).WithMessage("Situação: Ativa, Encerrada ou Expirada.");
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.TamanhoPagina).InclusiveBetween(1, 100);
    }
}

public sealed class ListarSessoesSuporteQueryHandler(IConsultasSuporte consultas, IGestaoConsulta gestao, IEnderecosSuporte enderecos, TimeProvider relogio)
    : IQueryHandler<ListarSessoesSuporteQuery, PaginaSessoesSuporteDto>
{
    public async Task<Result<PaginaSessoesSuporteDto>> Handle(ListarSessoesSuporteQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var agora = relogio.GetUtcNow();
        var situacao = query.Situacao is null ? (SituacaoSessaoSuporte?)null : Enum.Parse<SituacaoSessaoSuporte>(query.Situacao);
        var (itens, total) = await consultas.ListarAsync(
            new FiltroSessoesSuporte(query.EmpresaId, query.StaffId, query.Produto, situacao, query.Pagina, query.TamanhoPagina), agora, ct)
            .ConfigureAwait(false);
        // Uma consulta por página à Gestao, sem join entre schemas; empresas não se apagam (research R8).
        var empresas = (await gestao.EmpresasAsync(itens.Select(i => i.EmpresaId).Distinct().ToList(), ct).ConfigureAwait(false))
            .ToDictionary(e => e.Id);
        return Result<PaginaSessoesSuporteDto>.Success(new PaginaSessoesSuporteDto(
            itens.Select(i => RegrasSuporte.ParaDto(i, empresas[i.EmpresaId], enderecos, agora)).ToList(), total, query.Pagina, query.TamanhoPagina));
    }
}

public sealed class ObterSessaoSuporteQueryHandler(IConsultasSuporte consultas, IGestaoConsulta gestao, IEnderecosSuporte enderecos, TimeProvider relogio)
    : IQueryHandler<ObterSessaoSuporteQuery, SessaoSuporteDto>
{
    public async Task<Result<SessaoSuporteDto>> Handle(ObterSessaoSuporteQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await consultas.ObterAsync(query.Id, ct).ConfigureAwait(false) is not { } sessao
            || await gestao.ObterEmpresaAsync(sessao.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return RegrasSuporte.NaoEncontrada();
        }

        return Result<SessaoSuporteDto>.Success(RegrasSuporte.ParaDto(sessao, empresa, enderecos, relogio.GetUtcNow()));
    }
}
