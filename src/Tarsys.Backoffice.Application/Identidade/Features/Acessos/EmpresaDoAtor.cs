using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Identidade.Features.Acessos;

public sealed record UnidadeDoAtorDto(Guid Id, string Nome, bool Ativa);

/// <summary>Aviso de fatura vencida do produto (spec 008, FR-022), sem valores.</summary>
public sealed record CobrancaDoProdutoDto(bool FaturaVencida, DateOnly? SuspensaoPrevistaEm);

/// <summary><see cref="VagasTotal"/> = <c>MaxUsuarios</c> efetivo da licença (spec 007, FR-024); nulo = sem limite.</summary>
public sealed record ProdutoDoAtorDto(string Produto, int VagasUsadas, int? VagasTotal, CobrancaDoProdutoDto Cobranca);

public sealed record EmpresaDoAtorDto(string Codigo, string Nome, IReadOnlyList<UnidadeDoAtorDto> Unidades, IReadOnlyList<ProdutoDoAtorDto> Produtos);

/// <summary>Dados da empresa de quem pede, para os seletores da área "Minha empresa" (spec 005, FR-016, research R7).</summary>
public sealed record ObterEmpresaDoAtorQuery(Guid EmpresaId, Solicitante Solicitante) : IQuery<EmpresaDoAtorDto>;

public sealed class ObterEmpresaDoAtorHandler(IGestaoConsulta gestao, IConsultasAcessos consultas, ResolvedorAtor resolvedor)
    : IQueryHandler<ObterEmpresaDoAtorQuery, EmpresaDoAtorDto>
{
    public async Task<Result<EmpresaDoAtorDto>> Handle(ObterEmpresaDoAtorQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var ator = await resolvedor.ResolverAsync(query.EmpresaId, query.Solicitante, ct).ConfigureAwait(false);
        if (!ator.IsSuccess)
        {
            return ator.Error!;
        }

        if (await gestao.ObterEmpresaAsync(query.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return new Error(Error.Codigos.NaoEncontrado, "Empresa não encontrada.");
        }

        var unidades = await gestao.UnidadesAsync(query.EmpresaId, ct).ConfigureAwait(false);
        var visiveis = ator.Value is AtorAcessos.Gerente gerente ? unidades.Where(u => gerente.Unidades.Contains(u.Id)) : unidades;
        var licencas = await gestao.LicencasNaoCanceladasAsync(query.EmpresaId, ct).ConfigureAwait(false);
        var usadas = await consultas.ContarPorProdutoAsync(query.EmpresaId, ct).ConfigureAwait(false);
        var limites = await gestao.LimitesAsync(query.EmpresaId, ct).ConfigureAwait(false);
        var suspensoes = await gestao.SuspensoesPrevistasAsync(query.EmpresaId, ct).ConfigureAwait(false);
        return Result<EmpresaDoAtorDto>.Success(new EmpresaDoAtorDto(empresa.Codigo, empresa.Nome,
            visiveis.Select(u => new UnidadeDoAtorDto(u.Id, u.Nome, u.Ativa)).ToList(),
            licencas.Select(l => new ProdutoDoAtorDto(l.Produto, usadas.GetValueOrDefault(l.Produto), limites.GetValueOrDefault(l.Produto)?.MaxUsuarios,
                suspensoes.TryGetValue(l.Produto, out var suspensao) ? new CobrancaDoProdutoDto(true, suspensao) : new CobrancaDoProdutoDto(false, null))).ToList()));
    }
}
