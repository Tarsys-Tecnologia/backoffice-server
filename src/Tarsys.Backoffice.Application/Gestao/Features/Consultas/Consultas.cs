using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.CriarEmpresa;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Gestao.Features.Consultas;

public sealed record EmpresaResumoDto(Guid Id, string Codigo, string Nome, string? NomeFantasia, string Status, int UnidadesAtivas);

public sealed record PaginaDto<T>(IReadOnlyList<T> Itens, int Total, int Pagina, int TamanhoPagina);

public sealed record UnidadeDto(Guid Id, string Nome, bool Ativa);

/// <summary>
/// Licença lida pelo staff (spec 007, R3): <c>Plano</c> é o código; <c>Limites</c> é só a sobrescrita e <c>LimitesEfetivos</c> o
/// que vale (sobrescrita, senão o plano). <c>PlanoId</c> é nulo só em banco sem a migração de dados da 007.
/// </summary>
public sealed record LicencaDto(Guid Id, string Produto, string Plano, string Status, DateTimeOffset ValidaDe, DateTimeOffset? ValidaAte, string Versao,
    Guid? PlanoId, string? PlanoNome, IReadOnlyDictionary<string, int> Limites, IReadOnlyDictionary<string, int> LimitesEfetivos,
    DateOnly? ProximoVencimento, bool Isenta, DateOnly? IsentaAte, string? MotivoSuspensao);

public sealed record EmpresaDetalheDto(
    Guid Id,
    string Codigo,
    string Nome,
    string? NomeFantasia,
    string? Documento,
    ContatoDto Contato,
    string FusoHorario,
    string? Segmento,
    string Status,
    DateTimeOffset CriadaEm,
    IReadOnlyList<UnidadeDto> Unidades,
    IReadOnlyList<LicencaDto> Licencas,
    string Versao);

public sealed record ProdutoDto(string Codigo, string Nome, bool Licenciavel);

/// <summary>Leitura da Gestao por projeção (porta; implementação na Infrastructure com AsNoTracking, research R12).</summary>
public interface IConsultasGestao
{
    Task<PaginaDto<EmpresaResumoDto>> ListarEmpresasAsync(string? busca, string? status, int pagina, int tamanhoPagina, CancellationToken ct);

    Task<EmpresaDetalheDto?> ObterEmpresaAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<ProdutoDto>> ListarProdutosAsync(CancellationToken ct);
}

/// <summary>Lista empresas com busca por parte do código ou do nome, filtro por situação, ordenada por nome (US4).</summary>
public sealed record ListarEmpresasQuery(string? Busca, string? Status, int Pagina = 1, int TamanhoPagina = 20)
    : IQuery<PaginaDto<EmpresaResumoDto>>;

public sealed record ObterEmpresaQuery(Guid Id) : IQuery<EmpresaDetalheDto>;

public sealed record ListarProdutosQuery : IQuery<IReadOnlyList<ProdutoDto>>;

public sealed class ListarEmpresasValidator : AbstractValidator<ListarEmpresasQuery>
{
    private static readonly string[] _status = ["Ativa", "Desativada"];

    public ListarEmpresasValidator()
    {
        RuleFor(x => x.Busca).MaximumLength(150);
        RuleFor(x => x.Status).Must(s => _status.Contains(s, StringComparer.Ordinal)).When(x => x.Status is not null)
            .WithMessage("Situação deve ser Ativa ou Desativada.");
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.TamanhoPagina).InclusiveBetween(1, 100);
    }
}

public sealed class ListarEmpresasHandler(IConsultasGestao consultas) : IQueryHandler<ListarEmpresasQuery, PaginaDto<EmpresaResumoDto>>
{
    public async Task<Result<PaginaDto<EmpresaResumoDto>>> Handle(ListarEmpresasQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var busca = string.IsNullOrWhiteSpace(query.Busca) ? null : query.Busca.Trim();
        return Result<PaginaDto<EmpresaResumoDto>>.Success(
            await consultas.ListarEmpresasAsync(busca, query.Status, query.Pagina, query.TamanhoPagina, ct).ConfigureAwait(false));
    }
}

public sealed class ObterEmpresaHandler(IConsultasGestao consultas) : IQueryHandler<ObterEmpresaQuery, EmpresaDetalheDto>
{
    public async Task<Result<EmpresaDetalheDto>> Handle(ObterEmpresaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var empresa = await consultas.ObterEmpresaAsync(query.Id, ct).ConfigureAwait(false);
        return empresa is null
            ? new Error(Error.Codigos.NaoEncontrado, $"Empresa {query.Id} não encontrada.")
            : Result<EmpresaDetalheDto>.Success(empresa);
    }
}

public sealed class ListarProdutosHandler(IConsultasGestao consultas) : IQueryHandler<ListarProdutosQuery, IReadOnlyList<ProdutoDto>>
{
    public async Task<Result<IReadOnlyList<ProdutoDto>>> Handle(ListarProdutosQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<ProdutoDto>>.Success(await consultas.ListarProdutosAsync(ct).ConfigureAwait(false));
}
