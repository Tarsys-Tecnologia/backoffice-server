using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using static Tarsys.Backoffice.IntegrationTests.Produtos.ConfiguracaoApoio;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T030 (spec 004, US5, cenários 1–5; FR-014, visão §7.5): desativar a empresa derruba as sessões de todos os acessos,
/// avisa os produtos (sem <c>AcessoRevogado</c>) e bloqueia novos cadastros; reativar devolve a entrada.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class EmpresaDesativadaTests(BackofficeFactory factory)
{
    private static readonly string[] _crmEBot = ["CRM", "TARSYSBOT"];
    private static readonly string[] _soCrm = ["CRM"];
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<HttpResponseMessage> MudarAsync(Guid empresaId, string acao) =>
        _staff.PostAsync($"/api/v1/empresas/{empresaId}/{acao}", null, Ct);

    private Task<long> EventosAsync(Guid empresaId, string eventType, string? destino = null) =>
        factory.ConsultarAsync<long>(
            $"select count(*) from comum.\"OutboxMensagem\" where \"EventType\" = '{eventType}' and \"EmpresaId\" = '{empresaId}'"
            + (destino is null ? string.Empty : $" and \"Destino\" = '{destino}'"));

    private static async Task<string> CodigoAsync(HttpResponseMessage resposta)
    {
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("code").GetString()!;
    }

    private static string Refresh(JsonDocument tokens) => tokens.RootElement.GetProperty("refresh_token").GetString()!;

    private async Task<bool> AtivaNaConfiguracaoAsync(Guid empresaId)
    {
        var resposta = await LerAsync(factory, await TokenServicoAsync(factory, "crm-api"), empresaId, "CRM");
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("empresa").GetProperty("ativa").GetBoolean();
    }

    [Fact]
    public async Task Desativar_DerrubaAsSessoesDeTodos_AvisaOsProdutos_SemAcessoRevogado_Auditado()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var ana = await _identidades.AcessoAsync(empresa);
        var bia = await _identidades.AcessoAsync(empresa, produtos: _crmEBot);
        var navegadorAna = new ClienteOidc(factory);
        var navegadorBia = new ClienteOidc(factory);
        using var tokensAna = await navegadorAna.LoginAsync("crm-web", ana);
        using var tokensBia = await navegadorBia.LoginAsync("bot-web", bia);

        var resposta = await MudarAsync(empresa.Id, "desativar");

        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, await resposta.Content.ReadAsStringAsync(Ct));
        (await factory.ConsultarAsync<string>($"select \"Status\" from gestao.\"Empresa\" where \"Id\" = '{empresa.Id}'")).Should().Be("Desativada");
        (await navegadorAna.RenovarAsync("crm-web", Refresh(tokensAna))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await navegadorBia.RenovarAsync("bot-web", Refresh(tokensBia))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await EventosAsync(empresa.Id, "ConfiguracaoTenantAlterada", "CRM")).Should().Be(1);
        (await EventosAsync(empresa.Id, "ConfiguracaoTenantAlterada", "TARSYSBOT")).Should().Be(1);
        (await EventosAsync(empresa.Id, "AcessoRevogado")).Should().Be(0);
        (await AtivaNaConfiguracaoAsync(empresa.Id)).Should().BeFalse();
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.Empresa' and \"EntidadeId\" = '{empresa.Id}' and \"Acao\" = 'Alterado' and (\"Depois\"::jsonb->>'Status') = '{(int)StatusEmpresa.Desativada}'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Desativada_LoginRecusadoComARespostaUnica_ReativarEntraDeNovo()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);
        (await MudarAsync(empresa.Id, "desativar")).EnsureSuccessStatusCode();

        var recusa = await new ClienteOidc(factory).EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha);

        recusa.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await CodigoAsync(recusa)).Should().Be("CREDENCIAIS_INVALIDAS");

        var antes = await EventosAsync(empresa.Id, "ConfiguracaoTenantAlterada", "CRM");
        (await MudarAsync(empresa.Id, "reativar")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await EventosAsync(empresa.Id, "ConfiguracaoTenantAlterada", "CRM")).Should().Be(antes + 1);
        (await AtivaNaConfiguracaoAsync(empresa.Id)).Should().BeTrue();
        using var tokens = await new ClienteOidc(factory).LoginAsync("crm-web", acesso);
        tokens.RootElement.GetProperty("access_token").GetString().Should().NotBeNullOrEmpty("acesso, cargo e senha ficaram como estavam");
    }

    [Fact]
    public async Task RepetirASituacao_422SemEvento_EmpresaInexistente404()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");

        var reativarAtiva = await MudarAsync(empresa.Id, "reativar");
        (await MudarAsync(empresa.Id, "desativar")).EnsureSuccessStatusCode();
        var eventos = await EventosAsync(empresa.Id, "ConfiguracaoTenantAlterada");
        var desativarDeNovo = await MudarAsync(empresa.Id, "desativar");
        var inexistente = await MudarAsync(Guid.CreateVersion7(), "desativar");

        reativarAtiva.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoAsync(reativarAtiva)).Should().Be("REGRA_NEGOCIO");
        desativarDeNovo.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoAsync(desativarDeNovo)).Should().Be("REGRA_NEGOCIO");
        (await EventosAsync(empresa.Id, "ConfiguracaoTenantAlterada")).Should().Be(eventos);
        inexistente.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Desativada_RegistrarLicencaCriarUnidadeECriarAcesso422_LerContinua()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        (await MudarAsync(empresa.Id, "desativar")).EnsureSuccessStatusCode();

        var licenca = await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresa.Id}/licencas", new
        {
            produto = "TARSYSBOT",
            plano = await factory.PlanoPadraoAsync("TARSYSBOT"),
            status = "Trial",
            validaDe = DateTimeOffset.UtcNow,
            validaAte = (DateTimeOffset?)null,
        }, Ct);
        var unidade = await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresa.Id}/unidades", new { nome = "Loja 3" }, Ct);
        var acesso = await _staff.PostAsJsonAsync($"/api/v1/empresas/{empresa.Id}/acessos", new
        {
            nome = "Pessoa Nova",
            usuario = $"n{Guid.NewGuid():N}"[..12],
            cargo = "Colaborador",
            unidades = new[] { empresa.Loja1 },
            produtos = _soCrm,
        }, Ct);

        foreach (var resposta in new[] { licenca, unidade, acesso })
        {
            resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, await resposta.Content.ReadAsStringAsync(Ct));
            (await CodigoAsync(resposta)).Should().Be("REGRA_NEGOCIO");
        }

        (await EventosAsync(empresa.Id, "TenantProvisionado", "TARSYSBOT")).Should().Be(0);
        (await _staff.GetAsync($"/api/v1/empresas/{empresa.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task EmpresaTarsys_NaoPodeSerDesativada()
    {
        var resposta = await MudarAsync(Identidades.Tarsys.Id, "desativar");

        resposta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoAsync(resposta)).Should().Be("REGRA_NEGOCIO");
        (await factory.ConsultarAsync<string>($"select \"Status\" from gestao.\"Empresa\" where \"Id\" = '{Identidades.Tarsys.Id}'")).Should().Be("Ativa");
    }

    [Fact]
    public async Task SemAcessoDoStaff_401()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");

        (await factory.CreateClient().PostAsync($"/api/v1/empresas/{empresa.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
