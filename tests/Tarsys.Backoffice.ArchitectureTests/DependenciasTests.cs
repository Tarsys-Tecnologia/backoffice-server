using System.Reflection;
using AwesomeAssertions;
using NetArchTest.Rules;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure;

namespace Tarsys.Backoffice.ArchitectureTests;

/// <summary>Regras de dependência entre projetos (padrão do CRM, ADR-0012) e controllers finos (Art. V, FR-025).</summary>
public sealed class DependenciasTests
{
    private static readonly Assembly _domain = typeof(Result).Assembly;
    private static readonly Assembly _application = typeof(IDispatcher).Assembly;
    private static readonly Assembly _infrastructure = typeof(DependencyInjection).Assembly;
    private static readonly Assembly _api = typeof(Program).Assembly;

    [Fact]
    public void Domain_NaoDependeDeNenhumOutroProjetoNemDeFramework()
    {
        var resultado = Types.InAssembly(_domain).ShouldNot().HaveDependencyOnAny(
            "Tarsys.Backoffice.Application", "Tarsys.Backoffice.Infrastructure", "Tarsys.Backoffice.Api",
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore").GetResult();

        resultado.FailingTypeNames.Should().BeNullOrEmpty();
    }

    [Fact]
    public void Application_NaoDependeDeInfrastructureNemDeApiNemDeEfCore()
    {
        var resultado = Types.InAssembly(_application).ShouldNot().HaveDependencyOnAny(
            "Tarsys.Backoffice.Infrastructure", "Tarsys.Backoffice.Api",
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore").GetResult();

        resultado.FailingTypeNames.Should().BeNullOrEmpty();
    }

    [Fact]
    public void Infrastructure_NaoDependeDaApi()
    {
        var resultado = Types.InAssembly(_infrastructure).ShouldNot()
            .HaveDependencyOn("Tarsys.Backoffice.Api").GetResult();

        resultado.FailingTypeNames.Should().BeNullOrEmpty();
    }

    [Fact]
    public void Controllers_SoDespachamPeloDispatcher_SemTocarInfraestruturaNemDomain()
    {
        var resultado = Types.InAssembly(_api).That().ResideInNamespaceStartingWith("Tarsys.Backoffice.Api.Controllers")
            .ShouldNot().HaveDependencyOnAny(
                "Tarsys.Backoffice.Infrastructure", "Microsoft.EntityFrameworkCore", "Npgsql",
                "Tarsys.Backoffice.Domain.Gestao", "Tarsys.Backoffice.Domain.Identidade")
            .GetResult();

        resultado.FailingTypeNames.Should().BeNullOrEmpty();
    }
}
