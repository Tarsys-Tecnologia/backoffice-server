using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;

namespace Tarsys.Backoffice.Application.Identidade.Features.Acessos;

/// <summary>
/// Quem pede uma operação de acessos, como a rota informa (spec 005, research R1): o staff ou um acesso do cliente
/// (o <c>sub</c> do token do <c>conta-web</c>). Ainda não diz o que ele pode: isso é o <see cref="AtorAcessos"/>.
/// </summary>
public abstract record Solicitante
{
    private Solicitante()
    {
    }

    public static Solicitante Staff { get; } = new DoStaff();

    public static Solicitante Cliente(Guid acessoId) => new DoCliente(acessoId);

    public sealed record DoStaff : Solicitante;

    public sealed record DoCliente(Guid AcessoId) : Solicitante;
}

/// <summary>Ator das operações de acessos, já conferido no banco (spec 005, research R1; data-model "AtorAcessos").</summary>
public abstract record AtorAcessos
{
    private AtorAcessos()
    {
    }

    public static AtorAcessos Staff { get; } = new DoStaff();

    public sealed record DoStaff : AtorAcessos;

    public sealed record Administrador(Guid AcessoId) : AtorAcessos;

    /// <summary><paramref name="Unidades"/>: só as unidades ativas do Gerente.</summary>
    public sealed record Gerente(Guid AcessoId, IReadOnlyCollection<Guid> Unidades) : AtorAcessos;
}

/// <summary>
/// Monta o ator do cliente a partir do acesso no banco, a cada pedido (spec 005, FR-003): rebaixamento, desativação ou
/// unidade tirada valem já no pedido seguinte, sem esperar o token vencer.
/// </summary>
public sealed class ResolvedorAtor(IAcessoRepositorio acessos, IGestaoConsulta gestao)
{
    public async Task<Result<AtorAcessos>> ResolverAsync(Guid empresaId, Solicitante solicitante, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        if (solicitante is not Solicitante.DoCliente cliente)
        {
            return Result<AtorAcessos>.Success(AtorAcessos.Staff);
        }

        if (await acessos.ObterAsync(cliente.AcessoId, ct).ConfigureAwait(false) is not var (acesso, _)
            || acesso.EmpresaId != empresaId
            || acesso.Situacao != SituacaoAcesso.Ativo)
        {
            return Proibido();
        }

        switch (acesso.Cargo)
        {
            case Cargo.Administrador:
                return Result<AtorAcessos>.Success(new AtorAcessos.Administrador(acesso.Id));
            case Cargo.Gerente:
                var ativas = await gestao.UnidadesAtivasAsync(empresaId, ct).ConfigureAwait(false);
                return Result<AtorAcessos>.Success(new AtorAcessos.Gerente(acesso.Id, acesso.Unidades.Where(ativas.Contains).ToList()));
            default:
                return Proibido();
        }
    }

    private static Error Proibido() => new(Error.Codigos.Proibido, "Seu acesso não pode gerir os acessos da empresa.");
}
