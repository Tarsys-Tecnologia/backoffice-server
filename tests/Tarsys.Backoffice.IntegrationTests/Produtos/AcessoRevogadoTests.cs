using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T023 (spec 004, US3, cenários 1, 3, 4, 5 e 6; FR-011): <c>AcessoRevogado</c> v1 em toda revogação de acesso, para os
/// produtos de cliente que o acesso tinha liberados; nada quando a sessão acaba por sair, ocioso ou reuso de refresh.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed partial class AcessoRevogadoTests(BackofficeFactory factory)
{
    private static readonly ValidadorSchema _schema = ValidadorSchema.DoContrato("eventos/AcessoRevogado.v1.schema.json");
    private static readonly string[] _crmEBot = ["CRM", "TARSYSBOT"];
    private readonly Identidades _identidades = new(factory);
    private readonly HttpClient _staff = EmpresasTests.ClienteStaff(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$")]
    private static partial Regex SemFracao();

    private sealed record Evento(string Destino, string Motivo, string RevogadoEm, Guid TenantId);

    private async Task<IReadOnlyList<Evento>> EventosAsync(Guid acessoId)
    {
        var linhas = new List<Evento>();
        await using var conexao = new Npgsql.NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync(Ct);
        await using var comando = new Npgsql.NpgsqlCommand(
            "select \"Destino\", \"Conteudo\" from comum.\"OutboxMensagem\" where \"EventType\" = 'AcessoRevogado' and \"Conteudo\" like @acesso order by \"CriadoEm\", \"Destino\"",
            conexao);
        comando.Parameters.AddWithValue("acesso", $"%{acessoId}%");
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        while (await leitor.ReadAsync(Ct))
        {
            var corpo = JsonNode.Parse(leitor.GetString(1))!;
            linhas.Add(new Evento(leitor.GetString(0), corpo["motivo"]!.GetValue<string>(), corpo["revogadoEm"]!.GetValue<string>(),
                Guid.Parse(corpo["tenantId"]!.GetValue<string>())));
        }

        return linhas;
    }

    private Task<WebhookRecebido> RecebidoAsync(Guid acessoId, string host) =>
        factory.Receptor.EsperarAsync(r => r.Url.Host == host && r.Corpo.Contains("AcessoRevogado", StringComparison.Ordinal)
                                           && r.Corpo.Contains(acessoId.ToString(), StringComparison.Ordinal), Ct);

    private async Task<string> VersaoAsync(Guid empresaId, Guid acessoId)
    {
        using var json = JsonDocument.Parse(await _staff.GetStringAsync($"/api/v1/empresas/{empresaId}/acessos/{acessoId}", Ct));
        return json.RootElement.GetProperty("versao").GetString()!;
    }

    [Fact]
    public async Task Desativar_ComCrmEBot_UmEventoPorProduto_DesativadoSemFracao_RecebidoAssinadoEValido()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var acesso = await _identidades.AcessoAsync(empresa, produtos: _crmEBot);

        (await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var eventos = await EventosAsync(acesso.Id);
        eventos.Select(e => e.Destino).Should().BeEquivalentTo(_crmEBot);
        eventos.Should().AllSatisfy(e =>
        {
            e.Motivo.Should().Be("Desativado");
            e.TenantId.Should().Be(empresa.Id);
            SemFracao().IsMatch(e.RevogadoEm).Should().BeTrue(e.RevogadoEm);
        });
        eventos.Select(e => e.RevogadoEm).Distinct().Should().ContainSingle("o mesmo instante para os dois produtos");

        var crm = await RecebidoAsync(acesso.Id, BackofficeFactory.HostCrm);
        var bot = await RecebidoAsync(acesso.Id, BackofficeFactory.HostBot);
        crm.AssinaturaValida(BackofficeFactory.SegredoCrmTeste).Should().BeTrue();
        bot.AssinaturaValida(BackofficeFactory.SegredoBotTeste).Should().BeTrue();
        _schema.Validar(crm.Corpo).Should().BeEmpty();
        _schema.Validar(bot.Corpo).Should().BeEmpty();
    }

    [Fact]
    public async Task Desativar_SoComCrm_SoOCrmRecebe()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var acesso = await _identidades.AcessoAsync(empresa, produtos: ["CRM"]);

        (await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}/desativar", null, Ct)).EnsureSuccessStatusCode();

        (await EventosAsync(acesso.Id)).Should().ContainSingle().Which.Destino.Should().Be("CRM");
    }

    [Fact]
    public async Task AlterarTirandoOBot_AlteradoParaOsProdutosDeAntes_ENomeSoNaoRevoga()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var acesso = await _identidades.AcessoAsync(empresa, produtos: _crmEBot);

        var soNome = new { nome = "Nome Novo", cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = _crmEBot, versao = await VersaoAsync(empresa.Id, acesso.Id) };
        (await _staff.PutAsJsonAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}", soNome, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await EventosAsync(acesso.Id)).Should().BeEmpty("só o nome não derruba sessões");

        var semBot = new { nome = "Nome Novo", cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = new[] { "CRM" }, versao = await VersaoAsync(empresa.Id, acesso.Id) };
        (await _staff.PutAsJsonAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}", semBot, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var eventos = await EventosAsync(acesso.Id);
        eventos.Select(e => e.Destino).Should().BeEquivalentTo(_crmEBot, "o Bot também recebe: o acesso tinha o Bot antes");
        eventos.Should().OnlyContain(e => e.Motivo == "Alterado");
    }

    [Fact]
    public async Task SenhaProvisoriaETrocaPelaPessoa_SenhaAlterada_ESessaoEmUsoSegueAteOToken()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);

        var gerada = await _staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}/senha-provisoria", null, Ct);
        gerada.StatusCode.Should().Be(HttpStatusCode.OK);
        string provisoria;
        using (var json = JsonDocument.Parse(await gerada.Content.ReadAsStringAsync(Ct)))
        {
            provisoria = json.RootElement.GetProperty("senhaProvisoria").GetString()!;
        }

        (await EventosAsync(acesso.Id)).Should().ContainSingle().Which.Motivo.Should().Be("SenhaAlterada");

        var navegador = new ClienteOidc(factory);
        var pkce = ClienteOidc.NovoPkce();
        await navegador.AutorizarAsync("crm-web", pkce);
        (await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, provisoria)).EnsureSuccessStatusCode();
        (await navegador.PostAsync("/api/v1/autenticacao/trocar-senha", new { novaSenha = "minha senha nova boa" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var eventos = await EventosAsync(acesso.Id);
        eventos.Should().HaveCount(2).And.OnlyContain(e => e.Motivo == "SenhaAlterada" && e.Destino == "CRM");

        var token = await navegador.TrocarCodigoAsync("crm-web", ClienteOidc.CodigoDe(await navegador.AutorizarAsync("crm-web", pkce)), pkce);
        token.StatusCode.Should().Be(HttpStatusCode.OK, "a sessão de login em uso continua depois da troca");
    }

    [Fact]
    public async Task SenhaRedefinidaPeloLink_SenhaAlterada()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var acesso = await _identidades.AcessoAsync(empresa, produtos: _crmEBot, ajustar: (_, p) =>
        {
            p.Editar(p.Nome, $"{p.Nome.Split(' ')[1]}@exemplo.test", false);
            p.ConfirmarEmail();
        });
        var navegador = new ClienteOidc(factory);
        (await navegador.PostAsync("/api/v1/autenticacao/esqueci-senha", new { codigoEmpresa = acesso.Codigo, usuario = acesso.Usuario }))
            .EnsureSuccessStatusCode();
        var mensagem = await factory.Mailpit.AguardarMensagemParaAsync($"{acesso.Usuario}@exemplo.test", "Redefinição da sua senha Tarsys",
            TimeSpan.FromSeconds(15), Ct) ?? throw new InvalidOperationException("O link não chegou.");
        var link = Regex.Match(mensagem.GetProperty("Text").GetString()!, @"https://login\.teste/redefinir-senha\?token=(\S+)").Groups[1].Value;

        (await navegador.PostAsync("/api/v1/autenticacao/redefinir-senha", new { token = Uri.UnescapeDataString(link), novaSenha = "outra senha bem nova" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var eventos = await EventosAsync(acesso.Id);
        eventos.Select(e => e.Destino).Should().BeEquivalentTo(_crmEBot);
        eventos.Should().OnlyContain(e => e.Motivo == "SenhaAlterada");
    }

    [Fact]
    public async Task AcessoDoStaff_Desativado_NenhumEvento()
    {
        var staff = await _identidades.AcessoAsync(Identidades.Tarsys, Cargo.StaffTarsys, produtos: ["BACKOFFICE"]);
        await _identidades.AcessoAsync(Identidades.Tarsys, Cargo.StaffTarsys, produtos: ["BACKOFFICE"]);

        (await _staff.PostAsync($"/api/v1/empresas/{Identidades.Tarsys.Id}/acessos/{staff.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await EventosAsync(staff.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task SairEReusoDeRefresh_NenhumEvento()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);
        var relogio = new RelogioDeTeste();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio)));
        var navegador = new ClienteOidc(host, factory.Mailpit);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);
        var refresh = tokens.RootElement.GetProperty("refresh_token").GetString()!;

        (await navegador.RenovarAsync("crm-web", refresh)).StatusCode.Should().Be(HttpStatusCode.OK);
        relogio.Adiantar(TimeSpan.FromSeconds(31));
        (await navegador.RenovarAsync("crm-web", refresh)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "reuso revoga a família");
        await navegador.Http.GetAsync("/connect/logout", Ct);

        (await EventosAsync(acesso.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task OciosoAlemDoLimite_RenovacaoRecusada_NenhumEvento()
    {
        var relogio = new RelogioDeTeste();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(relogio)));
        var acesso = await _identidades.AcessoAsync(await _identidades.EmpresaAsync("CRM"));
        var navegador = new ClienteOidc(host, factory.Mailpit);
        using var tokens = await navegador.LoginAsync("crm-web", acesso);

        relogio.Adiantar(TimeSpan.FromMinutes(121));
        (await navegador.RenovarAsync("crm-web", tokens.RootElement.GetProperty("refresh_token").GetString()!))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await EventosAsync(acesso.Id)).Should().BeEmpty();
    }
}
