using System.Text.Json.Nodes;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Contratos;

/// <summary>
/// T001 (spec 004, research R11): o validador mínimo de JSON Schema dos testes de contrato aceita os exemplos de
/// <c>docs/contratos/</c> e recusa as quebras comuns. Sem ele confiável, os testes de contrato não provam nada.
/// </summary>
public sealed class ValidadorSchemaTests
{
    public static TheoryData<string, string> Exemplos() => new()
    {
        { "configuracao.v1.schema.json", "exemplos/configuracao.v1.json" },
        { "configuracao.v1.schema.json", "exemplos/configuracao.com-plano.json" }, // spec 007, T030
        { "eventos/TenantProvisionado.v2.schema.json", "eventos/exemplos/TenantProvisionado.v2.json" },
        { "eventos/ConfiguracaoTenantAlterada.v1.schema.json", "eventos/exemplos/ConfiguracaoTenantAlterada.v1.json" },
        { "eventos/AcessoRevogado.v1.schema.json", "eventos/exemplos/AcessoRevogado.v1.json" },
        { "eventos/AcessoRevogado.v1.schema.json", "eventos/exemplos/AcessoRevogado.suporte-encerrado.json" },
    };

    [Theory]
    [MemberData(nameof(Exemplos))]
    public void Exemplo_ValidoPeloSchema(string schema, string exemplo)
    {
        var validador = ValidadorSchema.DoContrato(schema);

        validador.Validar(ValidadorSchema.LerContrato(exemplo)).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Exemplos))]
    public void Exemplo_SemCampoObrigatorio_Recusado(string schema, string exemplo)
    {
        var validador = ValidadorSchema.DoContrato(schema);
        var documento = ValidadorSchema.LerContrato(exemplo).AsObject();
        documento.Remove("tenantId");

        validador.Validar(documento).Should().ContainSingle().Which.Should().Contain("tenantId");
    }

    [Theory]
    [MemberData(nameof(Exemplos))]
    public void Exemplo_ComCampoAMais_Recusado(string schema, string exemplo)
    {
        var validador = ValidadorSchema.DoContrato(schema);
        var documento = ValidadorSchema.LerContrato(exemplo).AsObject();
        documento["campoQueNaoExiste"] = 1;

        validador.Validar(documento).Should().ContainSingle().Which.Should().Contain("campoQueNaoExiste");
    }

    [Fact]
    public void ValorForaDoEnum_PadraoErrado_TipoErrado_Recusados()
    {
        var validador = ValidadorSchema.DoContrato("eventos/AcessoRevogado.v1.schema.json");
        var documento = ValidadorSchema.LerContrato("eventos/exemplos/AcessoRevogado.v1.json").AsObject();
        documento["motivo"] = "Outro";
        documento["revogadoEm"] = "2026-12-06T14:30:12.483Z";
        documento["acessoId"] = 42;

        var erros = validador.Validar(documento);

        erros.Should().HaveCount(3);
        erros.Should().Contain(e => e.Contains("motivo", StringComparison.Ordinal));
        erros.Should().Contain(e => e.Contains("revogadoEm", StringComparison.Ordinal));
        erros.Should().Contain(e => e.Contains("acessoId", StringComparison.Ordinal));
    }

    [Fact]
    public void ListaVaziaComMinItems_ItemRepetido_LimiteNegativo_Recusados()
    {
        var validador = ValidadorSchema.DoContrato("configuracao.v1.schema.json");
        var documento = ValidadorSchema.LerContrato("exemplos/configuracao.v1.json").AsObject();
        documento["unidades"] = new JsonArray();
        documento["modulos"] = new JsonArray("CRM.CORE", "CRM.CORE");
        documento["limites"] = new JsonObject { ["MaxUsuarios"] = -1, ["semPrefixo"] = 1 };

        var erros = validador.Validar(documento);

        erros.Should().Contain(e => e.Contains("unidades", StringComparison.Ordinal));
        erros.Should().Contain(e => e.Contains("modulos", StringComparison.Ordinal));
        erros.Should().Contain(e => e.Contains("MaxUsuarios", StringComparison.Ordinal));
        erros.Should().Contain(e => e.Contains("semPrefixo", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Exemplos))]
    public void Schema_SoUsaPalavrasQueOValidadorConhece(string schema, string exemplo)
    {
        _ = exemplo;
        ValidadorSchema.PalavrasDesconhecidas(ValidadorSchema.LerContrato(schema)).Should().BeEmpty();
    }
}
