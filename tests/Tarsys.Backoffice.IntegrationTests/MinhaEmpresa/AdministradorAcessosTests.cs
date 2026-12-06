using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

/// <summary>T011 (spec 005, US1; FR-004, FR-011–FR-015; research R3, R8): o Administrador mantém os acessos da empresa.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AdministradorAcessosTests(BackofficeFactory factory)
{
    private static readonly string[] _crm = ["CRM"];
    private readonly CenarioMinhaEmpresa _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Guid> CriarAsync(HttpClient http, object corpo)
    {
        var resposta = await http.PostAsJsonAsync("/api/v1/acessos", corpo, Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await CenarioMinhaEmpresa.JsonAsync(resposta);
        var id = json.RootElement.GetProperty("id").GetGuid();
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/acessos/{id}");
        json.RootElement.GetProperty("situacao").GetString().Should().Be("Pendente");
        return id;
    }

    [Fact]
    public async Task CriaOsTresCargos_ComConviteQuandoTemEmail_EAuditoriaComQuemFez()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.AdminA);
        var sufixo = Guid.NewGuid().ToString("N")[..8];

        var admin = await CriarAsync(http, new { nome = "Sócia", usuario = $"socia{sufixo}", email = $"socia{sufixo}@exemplo.test", cargo = "Administrador", unidades = Array.Empty<Guid>(), produtos = Array.Empty<string>() });
        var gerente = await CriarAsync(http, new { nome = "Gerente Novo", usuario = $"ger{sufixo}", email = $"ger{sufixo}@exemplo.test", cargo = "Gerente", unidades = new[] { b.A.Loja2 }, produtos = _crm });
        var colab = await CriarAsync(http, new { nome = "Caixa", usuario = $"caixa{sufixo}", cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = _crm });

        (await factory.Mailpit.AguardarMensagemParaAsync($"ger{sufixo}@exemplo.test", "Seu acesso Tarsys: defina sua senha", TimeSpan.FromSeconds(15), Ct))
            .Should().NotBeNull();
        foreach (var id in new[] { admin, gerente, colab })
        {
            (await factory.ConsultarAsync<long>(
                    $"select count(*) from comum.\"Auditoria\" where \"EntidadeId\" = '{id}' and \"UsuarioId\" = '{b.AdminA.Id}' and \"UsuarioNome\" = 'Pessoa {b.AdminA.Usuario}'"))
                .Should().Be(1, "a auditoria grava quem fez, do token do conta-web (research R8)");
        }

        using var detalhe = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync($"/api/v1/acessos/{admin}", Ct));
        detalhe.RootElement.GetProperty("produtos").EnumerateArray().Select(p => p.GetString()).Should().Equal("CRM");
        detalhe.RootElement.GetProperty("doisFatores").GetBoolean().Should().BeFalse();
        detalhe.RootElement.GetProperty("versao").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Lista_PaginadaPorNome_ComFiltros_ETotal()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.AdminA);

        using var tudo = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync("/api/v1/acessos?tamanhoPagina=100", Ct));
        tudo.RootElement.GetProperty("total").GetInt32().Should().Be(5, "Administrador, Gerente e três colaboradores da A; nada da B");
        var nomes = tudo.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("nome").GetString()!).ToList();
        nomes.Should().BeInAscendingOrder(StringComparer.Ordinal);
        var ids = tudo.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
        ids.Should().NotContain([b.AdminB.Id, b.ColabB.Id]);

        using var pagina2 = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync("/api/v1/acessos?pagina=2&tamanhoPagina=2", Ct));
        pagina2.RootElement.GetProperty("pagina").GetInt32().Should().Be(2);
        pagina2.RootElement.GetProperty("tamanhoPagina").GetInt32().Should().Be(2);
        pagina2.RootElement.GetProperty("total").GetInt32().Should().Be(5);
        pagina2.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(ids.Skip(2).Take(2));

        using var daLoja2 = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync($"/api/v1/acessos?unidadeId={b.A.Loja2}", Ct));
        daLoja2.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())
            .Should().BeEquivalentTo([b.ColabA2.Id, b.ColabA1A2.Id]);

        using var busca = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync($"/api/v1/acessos?busca={b.ColabA1.Usuario.ToUpperInvariant()}&situacao=Ativo", Ct));
        busca.RootElement.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(b.ColabA1.Id);
        var item = busca.RootElement.GetProperty("itens")[0];
        item.GetProperty("unidades").EnumerateArray().Select(u => u.GetGuid()).Should().Equal(b.A.Loja1);
        item.GetProperty("versao").GetString().Should().NotBeNullOrEmpty();

        (await http.GetAsync("/api/v1/acessos?tamanhoPagina=101", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await http.GetAsync("/api/v1/acessos?pagina=0", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await http.GetAsync("/api/v1/acessos?situacao=Qualquer", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Altera_Desativa_Reativa_SenhaProvisoria_EReenviaConvite()
    {
        var b = await _cenario.MontarAsync();
        var http = await _cenario.ClienteAsync(b.AdminA);
        var semEmail = new { cargo = "Gerente", unidades = new[] { b.A.Loja2 }, produtos = _crm, versao = await _cenario.VersaoAsync(b.ColabA1.Id) };
        (await http.PutAsJsonAsync($"/api/v1/acessos/{b.ColabA1.Id}", semEmail, Ct)).StatusCode
            .Should().Be(HttpStatusCode.BadRequest, "Gerente precisa de e-mail, e o e-mail só o staff põe (research R5)");

        var comEmail = await _cenario.Identidades.AcessoAsync(b.A, unidades: [b.A.Loja1], email: $"c{Guid.NewGuid():N}"[..10] + "@exemplo.test");
        var corpo = new { cargo = "Gerente", unidades = new[] { b.A.Loja2 }, produtos = _crm, versao = await _cenario.VersaoAsync(comEmail.Id) };
        (await http.PutAsJsonAsync($"/api/v1/acessos/{comEmail.Id}", corpo, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await http.PutAsJsonAsync($"/api/v1/acessos/{comEmail.Id}", corpo, Ct)).StatusCode.Should().Be(HttpStatusCode.Conflict, "versao velha");
        using (var detalhe = await CenarioMinhaEmpresa.JsonAsync(await http.GetAsync($"/api/v1/acessos/{comEmail.Id}", Ct)))
        {
            detalhe.RootElement.GetProperty("cargo").GetString().Should().Be("Gerente");
            detalhe.RootElement.GetProperty("nome").GetString().Should().Be($"Pessoa {comEmail.Usuario}", "o cliente não muda o nome (research R5)");
            detalhe.RootElement.GetProperty("unidades").EnumerateArray().Select(u => u.GetGuid()).Should().Equal(b.A.Loja2);
        }

        var semLicenca = new { cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = new[] { "TARSYSBOT" }, versao = await _cenario.VersaoAsync(b.ColabA2.Id) };
        var recusado = await http.PutAsJsonAsync($"/api/v1/acessos/{b.ColabA2.Id}", semLicenca, Ct);
        recusado.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        (await http.PostAsync($"/api/v1/acessos/{b.ColabA2.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"OutboxMensagem\" where \"EventType\" = 'AcessoRevogado' and \"Conteudo\" like '%{b.ColabA2.Id}%'"))
            .Should().BeGreaterThan(0, "a desativação avisa os produtos, como no staff");
        (await http.PostAsync($"/api/v1/acessos/{b.ColabA2.Id}/senha-provisoria", null, Ct)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await http.PostAsync($"/api/v1/acessos/{b.ColabA2.Id}/reativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var senha = await http.PostAsync($"/api/v1/acessos/{b.ColabA2.Id}/senha-provisoria", null, Ct);
        senha.StatusCode.Should().Be(HttpStatusCode.OK);
        senha.Headers.CacheControl!.NoStore.Should().BeTrue();
        using (var json = await CenarioMinhaEmpresa.JsonAsync(senha))
        {
            json.RootElement.GetProperty("senhaProvisoria").GetString().Should().NotBeNullOrEmpty();
        }

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var pendente = await CriarAsync(http, new { nome = "Convidado", usuario = $"conv{sufixo}", email = $"conv{sufixo}@exemplo.test", cargo = "Colaborador", unidades = new[] { b.A.Loja1 }, produtos = _crm });
        (await http.PostAsync($"/api/v1/acessos/{pendente}/reenviar-convite", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await factory.ConsultarAsync<long>($"select count(*) from identidade.\"TokenUsoUnico\" where \"AcessoId\" = '{pendente}'"))
            .Should().BeGreaterThan(1);
    }

    [Fact]
    public async Task RebaixaOutroAdministrador_Com204()
    {
        var b = await _cenario.MontarAsync();
        var outro = await _cenario.Identidades.AcessoAsync(b.A, Cargo.Administrador, unidades: []);
        var http = await _cenario.ClienteAsync(b.AdminA);

        var corpo = new { cargo = "Gerente", unidades = new[] { b.A.Loja1 }, produtos = _crm, versao = await _cenario.VersaoAsync(outro.Id) };

        (await http.PutAsJsonAsync($"/api/v1/acessos/{outro.Id}", corpo, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
