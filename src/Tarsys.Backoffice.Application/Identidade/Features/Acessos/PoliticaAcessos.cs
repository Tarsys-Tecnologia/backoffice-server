using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;

namespace Tarsys.Backoffice.Application.Identidade.Features.Acessos;

/// <summary>
/// Quem pode o quê sobre os acessos, por ator (spec 005, research R1, R4, R6; data-model "PoliticaAcessos"). Sem I/O: os
/// handlers chamam antes das regras da 003 (<see cref="RegrasAcesso"/>). Ordem dos erros: próprio acesso (403) → fora
/// do alcance (404) → cargo e unidades (403) → regras da 003.
/// </summary>
public static class PoliticaAcessos
{
    /// <summary>Staff e Administrador veem todos da empresa; o Gerente, só colaboradores com ao menos uma unidade dele.</summary>
    public static bool PodeVer(AtorAcessos ator, Cargo cargo, IReadOnlyCollection<Guid> unidades) => ator switch
    {
        AtorAcessos.Gerente gerente => cargo == Cargo.Colaborador && unidades.Any(gerente.Unidades.Contains),
        _ => true,
    };

    public static bool EhOProprio(AtorAcessos ator, Guid acessoId) => ator switch
    {
        AtorAcessos.Administrador administrador => administrador.AcessoId == acessoId,
        AtorAcessos.Gerente gerente => gerente.AcessoId == acessoId,
        _ => false,
    };

    /// <summary>O Gerente cria só <c>Colaborador</c>, e só nas unidades dele (FR-006).</summary>
    public static Error? ConferirCriacao(AtorAcessos ator, Cargo cargo, IReadOnlyCollection<Guid> unidades) => ator switch
    {
        AtorAcessos.Gerente when cargo != Cargo.Colaborador => CargoNaoPermitido("O Gerente cria só acessos de Colaborador."),
        AtorAcessos.Gerente gerente when unidades.Any(u => !gerente.Unidades.Contains(u)) => UnidadeQueNaoEDele(),
        _ => null,
    };

    /// <summary>O Gerente não muda o cargo (FR-007).</summary>
    public static Error? ConferirAlteracao(AtorAcessos ator, Cargo atual, Cargo novo) =>
        ator is AtorAcessos.Gerente && atual != novo ? CargoNaoPermitido("O Gerente não muda o cargo de um acesso.") : null;

    /// <summary>
    /// Unidades depois do <c>PUT</c> (research R4): Staff e Administrador substituem; o Gerente mexe só nas dele,
    /// <c>(antes − dele) ∪ pedidas</c>, com <c>pedidas ⊆ dele</c>.
    /// </summary>
    public static Result<IReadOnlyList<Guid>> MesclarUnidades(AtorAcessos ator, IReadOnlyCollection<Guid> antes, IReadOnlyCollection<Guid> pedidas)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(pedidas);
        if (ator is not AtorAcessos.Gerente gerente)
        {
            return Result<IReadOnlyList<Guid>>.Success(pedidas.ToList());
        }

        return pedidas.Any(u => !gerente.Unidades.Contains(u))
            ? UnidadeQueNaoEDele()
            : Result<IReadOnlyList<Guid>>.Success(antes.Where(u => !gerente.Unidades.Contains(u)).Concat(pedidas).Distinct().ToList());
    }

    /// <summary>Nenhuma ação da área sobre o próprio acesso (FR-010, Q4).</summary>
    public static Error ProprioAcesso() =>
        CargoNaoPermitido("Ninguém altera o próprio acesso pela área Minha empresa: peça a outro Administrador.");

    private static Error UnidadeQueNaoEDele() => CargoNaoPermitido("O Gerente só usa as unidades dele.");

    private static Error CargoNaoPermitido(string mensagem) => new(Error.Codigos.CargoNaoPermitido, mensagem);
}
