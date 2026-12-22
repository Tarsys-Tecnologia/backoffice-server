using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Gestao;

/// <summary>US1 (spec 002): cadastrar empresa com as unidades.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class EmpresasTests(BackofficeFactory factory)
{
    internal static HttpClient ClienteStaff(BackofficeFactory factory)
    {
        var cliente = factory.CreateClient();
        cliente.DefaultRequestHeaders.Add("X-Chave-Staff", BackofficeFactory.ChaveStaffTeste);
        return cliente;
    }

    internal static string CodigoNovo() => $"E{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

    [Fact]
    public async Task Criar_ComDuasUnidades_201ComLocationCodigoEmMaiusculasEAuditoria()
    {
        var codigo = CodigoNovo().ToLowerInvariant();

        var resposta = await ClienteStaff(factory).PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo,
            nome = "Depósito Exemplo",
            documento = "12ABC34501DE35",
            contato = new { nome = "Maria", email = "maria@exemplo.test", telefone = "+5563999990000" },
            fusoHorario = "America/Araguaina",
            unidades = new[] { new { nome = "Loja Centro" }, new { nome = "Loja Norte" } },
        }, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var corpo = await JsonAsync(resposta);
        var id = corpo.RootElement.GetProperty("id").GetGuid();
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/empresas/{id}");
        (await factory.ConsultarAsync<string>($"select \"Codigo\" from gestao.\"Empresa\" where \"Id\" = '{id}'"))
            .Should().Be(codigo.ToUpperInvariant());
        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"Unidade\" where \"EmpresaId\" = '{id}' and \"Ativa\"")).Should().Be(2);
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Empresa' and \"EntidadeId\" = '{id}'")).Should().Be(1);
        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Unidade' and \"Depois\"::text like '%{id}%'")).Should().Be(2);
    }

    [Fact]
    public async Task Criar_CodigoRepetidoEmOutraCaixa_409CodigoEmpresaDuplicado()
    {
        var codigo = CodigoNovo();
        var cliente = ClienteStaff(factory);
        (await cliente.PostAsJsonAsync("/api/v1/empresas", Corpo(codigo), TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.Created);

        var resposta = await cliente.PostAsJsonAsync("/api/v1/empresas", Corpo(codigo.ToLowerInvariant()), TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var corpo = await JsonAsync(resposta);
        corpo.RootElement.GetProperty("code").GetString().Should().Be("CODIGO_EMPRESA_DUPLICADO");
    }

    [Fact]
    public async Task Criar_DezRequisicoesSimultaneasComOMesmoCodigo_UmaCriadaENoveDuplicadas()
    {
        var codigo = CodigoNovo();
        var cliente = ClienteStaff(factory);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            cliente.PostAsJsonAsync("/api/v1/empresas", Corpo(codigo), TestContext.Current.CancellationToken)));

        respostas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(9);
        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"Empresa\" where \"Codigo\" = '{codigo}'")).Should().Be(1);
    }

    [Fact]
    public async Task Criar_CodigoTarsys_409PorqueAEmpresaDaTarsysExiste()
    {
        var resposta = await ClienteStaff(factory).PostAsJsonAsync("/api/v1/empresas", Corpo("tarsys"), TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("semUnidades")]
    [InlineData("fusoInvalido")]
    [InlineData("codigoComAcento")]
    public async Task Criar_Invalido_400ValidacaoComErros(string caso)
    {
        object corpo = caso switch
        {
            "semUnidades" => new { codigo = CodigoNovo(), nome = "X", unidades = Array.Empty<object>() },
            "fusoInvalido" => new { codigo = CodigoNovo(), nome = "X", fusoHorario = "Hora/Errada", unidades = new[] { new { nome = "A" } } },
            _ => new { codigo = "lojaçã", nome = "X", unidades = new[] { new { nome = "A" } } },
        };

        var resposta = await ClienteStaff(factory).PostAsJsonAsync("/api/v1/empresas", corpo, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("code").GetString().Should().Be("VALIDACAO");
        json.RootElement.GetProperty("errors").EnumerateObject().Should().NotBeEmpty();
    }

    [Fact]
    public async Task Criar_Invalido_ErrorsComNomesDeCampoEmCamelCaseInclusiveAninhados()
    {
        var resposta = await ClienteStaff(factory).PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo = CodigoNovo(),
            nome = "X",
            contato = new { email = "nao-email" },
            fusoHorario = "Hora/Errada",
            unidades = new[] { new { nome = "" } },
        }, TestContext.Current.CancellationToken);

        using var json = await JsonAsync(resposta);
        json.RootElement.GetProperty("errors").EnumerateObject().Select(c => c.Name)
            .Should().BeEquivalentTo(["contato.email", "fusoHorario", "unidades[0]"]);
    }

    [Fact]
    public async Task Seed_TemOsTresProdutosEAEmpresaTarsysComAMatriz()
    {
        // Outros testes cadastram produtos pela API no mesmo banco: confere só o seed.
        (await factory.ConsultarAsync<string>("select string_agg(\"Codigo\", ',' order by \"Codigo\") from gestao.\"ProdutoTarsys\" where \"Codigo\" in ('BACKOFFICE', 'CRM', 'TARSYSBOT')"))
            .Should().Be("BACKOFFICE,CRM,TARSYSBOT");
        (await factory.ConsultarAsync<string>(
            "select u.\"Nome\" from gestao.\"Empresa\" e join gestao.\"Unidade\" u on u.\"EmpresaId\" = e.\"Id\" where e.\"Codigo\" = 'TARSYS'"))
            .Should().Be("Matriz");
    }

    internal static object Corpo(string codigo) => new
    {
        codigo,
        nome = "Empresa de teste",
        unidades = new[] { new { nome = "Matriz" } },
    };
}
