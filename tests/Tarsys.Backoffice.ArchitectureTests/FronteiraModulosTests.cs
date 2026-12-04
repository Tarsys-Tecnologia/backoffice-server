using System.Reflection;
using AwesomeAssertions;
using NetArchTest.Rules;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure;

namespace Tarsys.Backoffice.ArchitectureTests;

/// <summary>Fronteira entre os módulos Identidade e Gestao (Art. III, FR-025).</summary>
public sealed class FronteiraModulosTests
{
    private static readonly Assembly[] _assemblies =
    [
        typeof(Result).Assembly,
        typeof(IDispatcher).Assembly,
        typeof(DependencyInjection).Assembly,
        typeof(Program).Assembly,
    ];

    public static TheoryData<string, string> ParesProibidos => new()
    {
        { "Identidade", "Gestao" },
        { "Gestao", "Identidade" },
    };

    [Fact]
    public void ContratoEntreModulos_FicaForaDosModulos()
    {
        // Spec 003 (T010, research R11): o Identidade lê a Gestao só pela IGestaoConsulta, em Application.Contratos.
        typeof(Tarsys.Backoffice.Application.Contratos.IGestaoConsulta).Namespace.Should().Be("Tarsys.Backoffice.Application.Contratos");
        // Spec 004 (T009, research R8): a Gestao derruba as sessões da empresa só pela ISessoesDaEmpresa.
        typeof(Tarsys.Backoffice.Application.Contratos.ISessoesDaEmpresa).Namespace.Should().Be("Tarsys.Backoffice.Application.Contratos");
    }

    [Theory]
    [MemberData(nameof(ParesProibidos))]
    public void Modulo_NaoReferenciaFeaturesDominioNemPersistenciaDoOutro(string modulo, string outro)
    {
        string[] proibidos =
        [
            $"Tarsys.Backoffice.Domain.{outro}",
            $"Tarsys.Backoffice.Application.{outro}",
            $"Tarsys.Backoffice.Infrastructure.Persistence.{outro}",
        ];

        foreach (var assembly in _assemblies)
        {
            var resultado = Types.InAssembly(assembly).That()
                .ResideInNamespaceMatching($@"^Tarsys\.Backoffice\.[A-Za-z]+(\.Persistence|\.Controllers)?\.{modulo}(\..*)?$")
                .ShouldNot().HaveDependencyOnAny(proibidos).GetResult();

            resultado.FailingTypeNames.Should().BeNullOrEmpty(
                $"o módulo {modulo} não pode usar o módulo {outro} em {assembly.GetName().Name} (Art. III)");
        }
    }
}
