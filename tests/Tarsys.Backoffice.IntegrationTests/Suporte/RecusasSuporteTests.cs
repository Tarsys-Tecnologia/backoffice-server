using System.Net.Http.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>
/// T018 (spec 006, US4; FR-008, FR-009, FR-025; research R4, R7): o authorize de suporte recusa com <c>access_denied</c>, sem
/// código, com a descrição genérica, e grava <c>SuporteRecusado</c> com o motivo interno.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class RecusasSuporteTests(BackofficeFactory factory)
{
    private readonly CenarioSuporte _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task Recusado(ClienteOidc navegador, string cliente, string sessao, Guid acessoId, string motivo, Guid? sessaoSuporteId)
    {
        var resposta = await CenarioSuporte.AutorizarAsync(navegador, cliente, sessao, ClienteOidc.NovoPkce());

        CenarioSuporte.ErroOAuth(resposta).Should().Be("access_denied");
        System.Web.HttpUtility.ParseQueryString(resposta.Headers.Location?.Query ?? string.Empty)["code"].Should().BeNull("recusa não emite código");
        System.Web.HttpUtility.ParseQueryString(resposta.Headers.Location!.Query)["error_description"]
            .Should().Be("Sessão de suporte inválida.", "a descrição não diz qual regra falhou");
        var filtroSessao = sessaoSuporteId is { } id ? $"= '{id}'" : "is null";
        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"Evento\" = 'SuporteRecusado' and \"AcessoId\" = '{acessoId}' " +
                $"and \"Motivo\" = '{motivo}' and \"SessaoSuporteId\" {filtroSessao}"))
            .Should().Be(1, $"a recusa entra no registro com o motivo {motivo} (research R7)");
    }

    [Fact]
    public async Task SessaoDeOutroStaff()
    {
        var dono = await _cenario.StaffAsync();
        var outro = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(dono.Api, piloto.Id);

        await Recusado(outro.Navegador, "bot-web", sessaoId.ToString(), outro.Acesso.Id, "OutroStaff", sessaoId);
    }

    [Fact]
    public async Task AdministradorComumUsandoOId()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        var admin = await _cenario.Identidades.AcessoAsync(piloto, Cargo.Administrador, produtos: ["TARSYSBOT"], unidades: []);
        var navegador = new ClienteOidc(factory, factory.Mailpit);
        using (await navegador.LoginComCodigoAsync("bot-web", admin))
        {
        }

        await Recusado(navegador, "bot-web", sessaoId.ToString(), admin.Id, "NaoEStaff", sessaoId);
    }

    [Fact]
    public async Task CrmComSessaoDoBot()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        await Recusado(staff.Navegador, "crm-web", sessaoId.ToString(), staff.Acesso.Id, "ProdutoDiferente", sessaoId);
    }

    [Fact]
    public async Task IdInexistenteEMalformado()
    {
        var staff = await _cenario.StaffAsync();
        var inexistente = Guid.CreateVersion7();

        await Recusado(staff.Navegador, "bot-web", inexistente.ToString(), staff.Acesso.Id, "SessaoInexistente", null);
        await Recusado(staff.Navegador, "bot-web", "nao-e-um-id", staff.Acesso.Id, "IdInvalido", null);
    }

    [Fact]
    public async Task SessaoEncerradaEExpirada()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var encerrada = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        await factory.ConsultarAsync<object>(
            $"update identidade.\"SessaoSuporte\" set \"EncerradaEm\" = now(), \"MotivoEncerramento\" = 'Manual' where \"Id\" = '{encerrada}'");
        await Recusado(staff.Navegador, "bot-web", encerrada.ToString(), staff.Acesso.Id, "SessaoInativa", encerrada);

        var expirada = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        await factory.ConsultarAsync<object>(
            $"update identidade.\"SessaoSuporte\" set \"FimPrevisto\" = now() - interval '1 minute' where \"Id\" = '{expirada}'");
        await Recusado(staff.Navegador, "bot-web", expirada.ToString(), staff.Acesso.Id, "SessaoInativa", expirada);
    }

    [Fact]
    public async Task EmpresaDesativada()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        (await staff.Api.PostAsJsonAsync($"/api/v1/empresas/{piloto.Id}/desativar", new { }, Ct)).IsSuccessStatusCode.Should().BeTrue();

        await Recusado(staff.Navegador, "bot-web", sessaoId.ToString(), staff.Acesso.Id, "EmpresaInativa", sessaoId);
    }

    [Fact]
    public async Task LicencaCancelada()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var licenca = await factory.ConsultarAsync<Guid>(
            $"select \"Id\" from gestao.\"Licenca\" where \"EmpresaId\" = '{piloto.Id}' and \"Produto\" = 'TARSYSBOT'");
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);
        (await staff.Api.PostAsJsonAsync($"/api/v1/licencas/{licenca}/cancelar", new { }, Ct)).IsSuccessStatusCode.Should().BeTrue();

        await Recusado(staff.Navegador, "bot-web", sessaoId.ToString(), staff.Acesso.Id, "SemLicenca", sessaoId);
    }

    [Theory]
    [InlineData("backoffice-web")]
    [InlineData("conta-web")]
    public async Task ClienteSemModoSuporte(string cliente)
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        var sessaoId = await CenarioSuporte.AbrirIdAsync(staff.Api, piloto.Id);

        await Recusado(staff.Navegador, cliente, sessaoId.ToString(), staff.Acesso.Id, "ClienteSemSuporte", sessaoId);
    }

    [Fact]
    public async Task LoginNormalDoBot_ContinuaRecusandoOStaff()
    {
        var staff = await _cenario.StaffAsync();

        var resposta = await staff.Navegador.AutorizarAsync("bot-web", ClienteOidc.NovoPkce());

        CenarioSuporte.ErroOAuth(resposta).Should().Be("access_denied", "sem suporte_sessao_id nada muda para o staff (003, SC-005)");
    }
}
