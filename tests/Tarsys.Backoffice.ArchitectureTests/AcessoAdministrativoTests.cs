using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Seguranca;

namespace Tarsys.Backoffice.ArchitectureTests;

/// <summary>Art. II (research R8, spec 002): a API do staff é administrativa e exige o atributo em todo controller.</summary>
public sealed class AcessoAdministrativoTests
{
    [Fact]
    public void ControllersDoStaffNaIdentidade_TemAcessoAdministrativo()
    {
        // Spec 003 (T010): os controllers do staff no módulo Identidade começam com "Staff"; os do login (autenticação, OIDC) não.
        var semAtributo = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract
                        && t.Namespace?.StartsWith("Tarsys.Backoffice.Api.Controllers.Identidade", StringComparison.Ordinal) == true
                        && t.Name.StartsWith("Staff", StringComparison.Ordinal))
            .Where(t => !t.IsDefined(typeof(AdministrativeAccessAttribute), inherit: true))
            .Select(t => t.FullName)
            .ToList();

        semAtributo.Should().BeEmpty("todo controller do staff precisa de [AdministrativeAccess] (Art. II)");
    }

    [Fact]
    public void ControllersDaGestao_TemAcessoAdministrativo()
    {
        var semAtributo = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract
                        && t.Namespace?.StartsWith("Tarsys.Backoffice.Api.Controllers.Gestao", StringComparison.Ordinal) == true)
            .Where(t => !t.IsDefined(typeof(AdministrativeAccessAttribute), inherit: true))
            .Select(t => t.FullName)
            .ToList();

        semAtributo.Should().BeEmpty("todo controller do staff precisa de [AdministrativeAccess] (Art. II)");
    }
}
