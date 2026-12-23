using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Integracao;

/// <summary>Spec 009 ("Pronto quando"): a credencial do piloto, de ponta a ponta, com a auditoria.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ProntoQuandoIntegracaoTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement.Clone();

    private async Task<HttpResponseMessage> TrocarAsync(string clientId, string segredo) =>
        await new ClienteOidc(factory).Http.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = segredo,
        }), Ct);

    [Fact]
    public async Task CredencialDoPiloto_TokenComTenantEAudiencia_RevogaERegistraNaAuditoria()
    {
        var staff = EmpresasTests.ClienteStaff(factory);
        var criada = await staff.PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo = EmpresasTests.CodigoNovo(),
            nome = "Piloto pronto quando",
            documento = "12ABC34501DE35",
            contato = new { nome = "Maria", email = "maria@exemplo.test", telefone = "+5563999990000" },
            fusoHorario = "America/Araguaina",
            unidades = new[] { new { nome = "Loja" } },
        }, Ct);
        criada.StatusCode.Should().Be(HttpStatusCode.Created);
        var empresa = (await JsonAsync(criada)).GetProperty("id").GetGuid();
        var rota = $"/api/v1/empresas/{empresa}/credenciais-integracao";

        var credencial = await staff.PostAsJsonAsync(rota, new { produto = "CRM", descricao = "CRM do piloto chamando o Bot" }, Ct);
        credencial.StatusCode.Should().Be(HttpStatusCode.Created);
        var corpo = await JsonAsync(credencial);
        var id = corpo.GetProperty("id").GetGuid();
        var clientId = corpo.GetProperty("clientId").GetString()!;
        var segredo = corpo.GetProperty("segredo").GetString()!;

        var troca = await TrocarAsync(clientId, segredo);
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        var validacao = await new ClienteOidc(factory).ValidarComJwksAsync(
            (await JsonAsync(troca)).GetProperty("access_token").GetString()!, "CRM");
        validacao.IsValid.Should().BeTrue(validacao.Exception?.Message);
        validacao.Claims["tenant_id"].Should().Be(empresa.ToString());
        validacao.Claims["scope"].ToString().Should().Be("crm.integracao");

        (await staff.PostAsync($"{rota}/{id}/revogar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var recusa = await TrocarAsync(clientId, segredo);
        ((int)recusa.StatusCode).Should().BeOneOf([400, 401]);
        (await JsonAsync(recusa)).GetProperty("error").GetString().Should().Be("invalid_client");

        var lista = await staff.GetAsync($"/api/v1/auditoria?empresaId={empresa}&entidade=CredencialIntegracao", Ct);
        lista.StatusCode.Should().Be(HttpStatusCode.OK);
        var textoLista = await lista.Content.ReadAsStringAsync(Ct);
        var itens = JsonDocument.Parse(textoLista).RootElement.GetProperty("itens").EnumerateArray().ToList();
        itens.Select(i => i.GetProperty("acao").GetString()).Should().Contain(["Criado", "Revogado"]);
        var usuarioStaff = (await JsonAsync(await staff.GetAsync($"/api/v1/auditoria?empresaId={empresa}&entidade=Gestao.Empresa", Ct)))
            .GetProperty("itens")[0].GetProperty("usuarioId");
        foreach (var item in itens)
        {
            item.GetProperty("empresaId").GetGuid().Should().Be(empresa);
            if (usuarioStaff.ValueKind == JsonValueKind.String)
            {
                item.GetProperty("usuarioId").GetGuid().Should().Be(usuarioStaff.GetGuid());
            }

            var detalhe = await staff.GetAsync($"/api/v1/auditoria/{item.GetProperty("id").GetGuid()}", Ct);
            (await detalhe.Content.ReadAsStringAsync(Ct)).Should().NotContain(segredo);
        }

        textoLista.Should().NotContain(segredo);
    }
}
