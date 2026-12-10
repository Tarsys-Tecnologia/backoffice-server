using System.Reflection;
using AwesomeAssertions;
using Microsoft.AspNetCore.Authorization;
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

    /// <summary>
    /// Spec 004 (T009, research R4): todo controller da API é do staff (<c>[AdministrativeAccess]</c>), dos serviços dos
    /// produtos (política <c>ServicoConfiguracao</c>), da área "Minha empresa" (política <c>MinhaEmpresa</c>, spec 005) ou da
    /// lista pública do login. Controller novo sem nada disso falha. Spec 008: as faturas da "Minha empresa" usam a política
    /// <c>MinhaEmpresaFinanceiro</c>; o aviso do Mercado Pago é anônimo, autenticado pela assinatura HMAC (research R7).
    /// </summary>
    [Fact]
    public void TodoController_TemAcessoDefinido()
    {
        string[] publicos = ["AutenticacaoController", "OidcController", "AvisoMercadoPagoController"];
        string[] politicas = [ServicoConfiguracao.Politica, MinhaEmpresa.Politica, MinhaEmpresa.PoliticaFinanceiro];
        var semAcesso = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract && !publicos.Contains(t.Name))
            .Where(t => !t.IsDefined(typeof(AdministrativeAccessAttribute), inherit: true)
                        && t.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
                            .All(a => !politicas.Contains(a.Policy)))
            .Select(t => t.FullName)
            .ToList();

        semAcesso.Should().BeEmpty("todo controller precisa de [AdministrativeAccess] ou de uma política conhecida (Art. II)");
    }
}
