using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Gestao;

/// <summary>US3 (spec 002): editar a empresa e manter as unidades.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class EdicaoEmpresaTests(BackofficeFactory factory)
{
    private readonly HttpClient _cliente = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    private static async Task<string> CodigoErroAsync(HttpResponseMessage resposta)
    {
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("code").GetString()!;
    }

    private async Task<(Guid Id, string Codigo)> CriarAsync(params string[] unidades)
    {
        var codigo = EmpresasTests.CodigoNovo();
        var resposta = await _cliente.PostAsJsonAsync("/api/v1/empresas",
            new { codigo, nome = "Empresa Original", unidades = unidades.Select(u => new { nome = u }).ToArray() }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = await JsonAsync(resposta);
        return (json.RootElement.GetProperty("id").GetGuid(), codigo);
    }

    private async Task<JsonDocument> DetalheAsync(Guid id) => await JsonAsync(await _cliente.GetAsync($"/api/v1/empresas/{id}", Ct));

    private async Task<Guid> UnidadeAsync(Guid empresa, string nome)
    {
        using var detalhe = await DetalheAsync(empresa);
        return detalhe.RootElement.GetProperty("unidades").EnumerateArray()
            .Single(u => u.GetProperty("nome").GetString() == nome).GetProperty("id").GetGuid();
    }

    private Task<long> AtivasAsync(Guid empresa) =>
        factory.ConsultarAsync<long>($"select count(*) from gestao.\"Unidade\" where \"EmpresaId\" = '{empresa}' and \"Ativa\"");

    private static object Edicao(string? versao, string nome = "Empresa Editada", string fuso = "America/Sao_Paulo") => new
    {
        codigo = "OUTRO",
        nome,
        nomeFantasia = "Fantasia",
        documento = "52998224725",
        contato = new { nome = "João", email = "joao@exemplo.test", telefone = "+5511999990000" },
        fusoHorario = fuso,
        segmento = "Atacado",
        versao,
    };

    [Fact]
    public async Task Editar_ComAVersaoDoDetalhe_204ECodigoNaoMuda_VersaoVelha409()
    {
        var (id, codigo) = await CriarAsync("Matriz");
        string versao;
        using (var antes = await DetalheAsync(id))
        {
            versao = antes.RootElement.GetProperty("versao").GetString()!;
        }

        var editada = await _cliente.PutAsJsonAsync($"/api/v1/empresas/{id}", Edicao(versao), Ct);

        editada.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using (var depois = await DetalheAsync(id))
        {
            var empresa = depois.RootElement;
            empresa.GetProperty("codigo").GetString().Should().Be(codigo);
            empresa.GetProperty("nome").GetString().Should().Be("Empresa Editada");
            empresa.GetProperty("documento").GetString().Should().Be("52998224725");
            empresa.GetProperty("contato").GetProperty("nome").GetString().Should().Be("João");
            empresa.GetProperty("fusoHorario").GetString().Should().Be("America/Sao_Paulo");
            empresa.GetProperty("versao").GetString().Should().NotBe(versao);
        }

        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Empresa' and \"EntidadeId\" = '{id}'"))
            .Should().Be(2);

        var velha = await _cliente.PutAsJsonAsync($"/api/v1/empresas/{id}", Edicao(versao, nome: "Perdida"), Ct);
        velha.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErroAsync(velha)).Should().Be("CONFLITO");
        (await factory.ConsultarAsync<string>($"select \"Nome\" from gestao.\"Empresa\" where \"Id\" = '{id}'")).Should().Be("Empresa Editada");
    }

    [Theory]
    [InlineData("fuso")]
    [InlineData("versao")]
    [InlineData("nome")]
    public async Task Editar_Invalido_400Validacao(string caso)
    {
        var (id, _) = await CriarAsync("Matriz");
        var corpo = caso switch
        {
            "fuso" => Edicao("1", fuso: "E. South America Standard Time"),
            "versao" => Edicao("abc"),
            _ => Edicao("1", nome: ""),
        };

        var resposta = await _cliente.PutAsJsonAsync($"/api/v1/empresas/{id}", corpo, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErroAsync(resposta)).Should().Be("VALIDACAO");
    }

    [Fact]
    public async Task Editar_EmpresaInexistente_404()
    {
        var resposta = await _cliente.PutAsJsonAsync($"/api/v1/empresas/{Guid.CreateVersion7()}", Edicao("1"), Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Unidades_IncluirRenomearDesativarReativar()
    {
        var (id, _) = await CriarAsync("Loja Centro", "Loja Norte");

        var incluida = await _cliente.PostAsJsonAsync($"/api/v1/empresas/{id}/unidades", new { nome = "Loja Sul" }, Ct);
        incluida.StatusCode.Should().Be(HttpStatusCode.Created);
        Guid sul;
        using (var json = await JsonAsync(incluida))
        {
            sul = json.RootElement.GetProperty("id").GetGuid();
        }

        incluida.Headers.Location!.ToString().Should().Be($"/api/v1/empresas/{id}/unidades/{sul}");
        (await AtivasAsync(id)).Should().Be(3);
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Unidade' and \"EntidadeId\" = '{sul}'"))
            .Should().Be(1);

        (await _cliente.PutAsJsonAsync($"/api/v1/empresas/{id}/unidades/{sul}", new { nome = "Loja Sul 2" }, Ct)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await factory.ConsultarAsync<string>($"select \"Nome\" from gestao.\"Unidade\" where \"Id\" = '{sul}'")).Should().Be("Loja Sul 2");

        (await _cliente.PostAsync($"/api/v1/empresas/{id}/unidades/{sul}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await AtivasAsync(id)).Should().Be(2);
        (await _cliente.PostAsync($"/api/v1/empresas/{id}/unidades/{sul}/reativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await AtivasAsync(id)).Should().Be(3);
    }

    [Fact]
    public async Task Unidades_NomeRepetidoSemDiferenciarMaiusculas_409()
    {
        var (id, _) = await CriarAsync("Loja Centro", "Loja Norte");
        var norte = await UnidadeAsync(id, "Loja Norte");

        var incluir = await _cliente.PostAsJsonAsync($"/api/v1/empresas/{id}/unidades", new { nome = "LOJA CENTRO" }, Ct);
        var renomear = await _cliente.PutAsJsonAsync($"/api/v1/empresas/{id}/unidades/{norte}", new { nome = " loja centro " }, Ct);

        incluir.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErroAsync(incluir)).Should().Be("CONFLITO");
        renomear.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Unidades_DesativarAUltimaAtiva_422RegraNegocio()
    {
        var (id, _) = await CriarAsync("Única");
        var unica = await UnidadeAsync(id, "Única");

        var resposta = await _cliente.PostAsync($"/api/v1/empresas/{id}/unidades/{unica}/desativar", null, Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoErroAsync(resposta)).Should().Be("REGRA_NEGOCIO");
        (await AtivasAsync(id)).Should().Be(1);
    }

    [Fact]
    public async Task Unidades_DesativarAsDuasUltimasAoMesmoTempo_SobraUmaAtiva()
    {
        var (id, _) = await CriarAsync("Loja A", "Loja B");
        var a = await UnidadeAsync(id, "Loja A");
        var b = await UnidadeAsync(id, "Loja B");

        var respostas = await Task.WhenAll(
            _cliente.PostAsync($"/api/v1/empresas/{id}/unidades/{a}/desativar", null, Ct),
            _cliente.PostAsync($"/api/v1/empresas/{id}/unidades/{b}/desativar", null, Ct));

        respostas.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.UnprocessableEntity]);
        (await AtivasAsync(id)).Should().Be(1);
    }

    [Fact]
    public async Task Unidades_InexistenteOuDeOutraEmpresa_404()
    {
        var (id, _) = await CriarAsync("Loja A", "Loja B");
        var (outra, _) = await CriarAsync("Loja X", "Loja Y");
        var daOutra = await UnidadeAsync(outra, "Loja X");

        (await _cliente.PostAsync($"/api/v1/empresas/{id}/unidades/{daOutra}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _cliente.PostAsync($"/api/v1/empresas/{id}/unidades/{Guid.CreateVersion7()}/reativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _cliente.PostAsJsonAsync($"/api/v1/empresas/{Guid.CreateVersion7()}/unidades", new { nome = "Z" }, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await AtivasAsync(outra)).Should().Be(2);
    }
}
