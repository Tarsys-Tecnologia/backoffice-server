using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Auditoria;

/// <summary>Spec 009: consulta de auditoria pelo staff.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AuditoriaApiTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> CriarEmpresaAsync()
    {
        var resposta = await EmpresasTests.ClienteStaff(factory).PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo = EmpresasTests.CodigoNovo(),
            nome = "Auditada",
            documento = "12ABC34501DE35",
            contato = new { nome = "Maria", email = "maria@exemplo.test", telefone = "+5563999990000" },
            fusoHorario = "America/Araguaina",
            unidades = new[] { new { nome = "Loja" } },
        }, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return corpo.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> ListarAsync(string consulta)
    {
        var resposta = await EmpresasTests.ClienteStaff(factory).GetAsync($"/api/v1/auditoria?{consulta}", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        return JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement.Clone();
    }

    [Fact]
    public async Task Listar_PorEmpresaEEntidade_AchaOCriadoSemAntesEDepois()
    {
        var empresa = await CriarEmpresaAsync();

        var pagina = await ListarAsync($"empresaId={empresa}&entidade=Gestao.Empresa");

        var itens = pagina.GetProperty("itens");
        itens.GetArrayLength().Should().Be(1);
        var item = itens[0];
        item.GetProperty("acao").GetString().Should().Be("Criado");
        item.GetProperty("entidadeId").GetString().Should().Be(empresa.ToString());
        item.GetProperty("empresaId").GetGuid().Should().Be(empresa);
        item.TryGetProperty("antes", out _).Should().BeFalse();
        item.TryGetProperty("depois", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Listar_SemFiltroPorEntidade_VemEmOrdemDecrescente()
    {
        var empresa = await CriarEmpresaAsync();

        var itens = (await ListarAsync($"empresaId={empresa}")).GetProperty("itens").EnumerateArray().ToList();

        itens.Count.Should().BeGreaterThan(1); // empresa + unidade
        var datas = itens.Select(i => i.GetProperty("ocorreuEm").GetDateTimeOffset()).ToList();
        datas.Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task Listar_PorUsuarioEPeriodo_Filtra()
    {
        var empresa = await CriarEmpresaAsync();
        var usuario = (await ListarAsync($"empresaId={empresa}&entidade=Gestao.Empresa")).GetProperty("itens")[0].GetProperty("usuarioId");

        if (usuario.ValueKind == JsonValueKind.String)
        {
            (await ListarAsync($"empresaId={empresa}&usuarioId={usuario.GetGuid()}")).GetProperty("total").GetInt32().Should().BeGreaterThan(0);
        }

        (await ListarAsync($"empresaId={empresa}&usuarioId={Guid.NewGuid()}")).GetProperty("total").GetInt32().Should().Be(0);
        var ontem = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-2).ToString("o"));
        var anteontem = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("o"));
        (await ListarAsync($"empresaId={empresa}&de={ontem}&ate={anteontem}")).GetProperty("total").GetInt32().Should().Be(0);
        var amanha = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("o"));
        (await ListarAsync($"empresaId={empresa}&de={ontem}&ate={amanha}")).GetProperty("total").GetInt32().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Listar_ComTamanho1_PaginaECountaCerto()
    {
        var empresa = await CriarEmpresaAsync();

        var primeira = await ListarAsync($"empresaId={empresa}&tamanho=1&pagina=1");
        var segunda = await ListarAsync($"empresaId={empresa}&tamanho=1&pagina=2");

        primeira.GetProperty("total").GetInt32().Should().BeGreaterThan(1);
        segunda.GetProperty("total").GetInt32().Should().Be(primeira.GetProperty("total").GetInt32());
        primeira.GetProperty("itens").GetArrayLength().Should().Be(1);
        segunda.GetProperty("itens")[0].GetProperty("id").GetGuid().Should().NotBe(primeira.GetProperty("itens")[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Detalhe_DevolveAntesEDepois_E404ParaIdInexistente()
    {
        var empresa = await CriarEmpresaAsync();
        var id = (await ListarAsync($"empresaId={empresa}&entidade=Gestao.Empresa")).GetProperty("itens")[0].GetProperty("id").GetGuid();
        var cliente = EmpresasTests.ClienteStaff(factory);

        var resposta = await cliente.GetAsync($"/api/v1/auditoria/{id}", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        var detalhe = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement;
        detalhe.GetProperty("id").GetGuid().Should().Be(id);
        detalhe.TryGetProperty("antes", out _).Should().BeTrue();
        detalhe.GetProperty("depois").GetString().Should().NotBeNullOrEmpty();
        (await cliente.GetAsync($"/api/v1/auditoria/{Guid.NewGuid()}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("tamanho=0")]
    [InlineData("tamanho=101")]
    [InlineData("pagina=0")]
    [InlineData("entidadeId=x")]
    [InlineData("de=2026-01-02T00:00:00Z&ate=2026-01-01T00:00:00Z")]
    public async Task Listar_FiltroInvalido_400(string consulta)
    {
        var resposta = await EmpresasTests.ClienteStaff(factory).GetAsync($"/api/v1/auditoria?{consulta}", Ct);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SemAcessoDoStaff_401()
    {
        var anonimo = factory.CreateClient();

        (await anonimo.GetAsync("/api/v1/auditoria", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonimo.GetAsync($"/api/v1/auditoria/{Guid.NewGuid()}", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
