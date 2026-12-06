using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

/// <summary>
/// T023 (spec 005, FR-021, SC-001): o Administrador cria um Gerente; o Gerente ativa o convite, entra pela "Minha
/// empresa", cria um Colaborador sem e-mail e gera a senha provisória; o colaborador entra e troca a senha; o Gerente o
/// desativa e não consegue criar outro Gerente.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed partial class ProntoQuandoMinhaEmpresaTests(BackofficeFactory factory)
{
    private const string _assuntoConvite = "Seu acesso Tarsys: defina sua senha";
    private static readonly string[] _crm = ["CRM"];
    private readonly CenarioMinhaEmpresa _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [GeneratedRegex(@"https://login\.teste/ativar\?token=(\S+)")]
    private static partial Regex LinkAtivar();

    [Fact]
    public async Task AdministradorCriaGerente_GerenteCuidaDoColaborador_EDesativa()
    {
        var empresa = await _cenario.Identidades.EmpresaAsync("CRM");
        var admin = await _cenario.Identidades.AcessoAsync(empresa, Domain.Identidade.Acessos.Cargo.Administrador, unidades: []);
        var doAdmin = await _cenario.ClienteAsync(admin);

        // 1. O Administrador cria o Gerente da Loja 1; o convite sai por e-mail.
        var usuarioGerente = "ger" + Guid.NewGuid().ToString("N")[..8];
        (await doAdmin.PostAsJsonAsync("/api/v1/acessos", new
        {
            nome = "Gerente da Loja 1",
            usuario = usuarioGerente,
            email = $"{usuarioGerente}@exemplo.test",
            cargo = "Gerente",
            unidades = new[] { empresa.Loja1 },
            produtos = _crm,
        }, Ct)).StatusCode.Should().Be(HttpStatusCode.Created);

        // 2. O Gerente ativa o convite e entra pela "Minha empresa".
        var convite = await factory.Mailpit.AguardarMensagemParaAsync($"{usuarioGerente}@exemplo.test", _assuntoConvite, TimeSpan.FromSeconds(15), Ct);
        var token = Uri.UnescapeDataString(LinkAtivar().Match(convite!.Value.GetProperty("Text").GetString()!).Groups[1].Value);
        (await new ClienteOidc(factory).PostAsync("/api/v1/autenticacao/ativar", new { token, novaSenha = "senha boa do gerente" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var gerente = new Identidades.AcessoTeste(Guid.Empty, Guid.Empty, empresa.Id, empresa.Codigo, usuarioGerente, "senha boa do gerente");
        var doGerente = await _cenario.ClienteAsync(gerente);

        // 3. O Gerente cria um Colaborador sem e-mail e gera a senha provisória.
        var usuarioColab = "col" + Guid.NewGuid().ToString("N")[..8];
        var criado = await doGerente.PostAsJsonAsync("/api/v1/acessos",
            new { nome = "Caixa da Loja 1", usuario = usuarioColab, cargo = "Colaborador", unidades = new[] { empresa.Loja1 }, produtos = _crm }, Ct);
        criado.StatusCode.Should().Be(HttpStatusCode.Created);
        Guid colaborador;
        using (var json = await CenarioMinhaEmpresa.JsonAsync(criado))
        {
            colaborador = json.RootElement.GetProperty("id").GetGuid();
        }

        string provisoria;
        using (var json = await CenarioMinhaEmpresa.JsonAsync(await doGerente.PostAsync($"/api/v1/acessos/{colaborador}/senha-provisoria", null, Ct)))
        {
            provisoria = json.RootElement.GetProperty("senhaProvisoria").GetString()!;
        }

        // 4. O colaborador entra com a senha provisória, troca a senha e usa o CRM.
        var navegador = new ClienteOidc(factory);
        using (var etapa = await CenarioMinhaEmpresa.JsonAsync(await navegador.EntrarAsync(empresa.Codigo, usuarioColab, provisoria)))
        {
            etapa.RootElement.GetProperty("etapa").GetString().Should().Be("TrocarSenha");
        }

        (await navegador.PostAsync("/api/v1/autenticacao/trocar-senha", new { novaSenha = "senha nova do caixa" })).EnsureSuccessStatusCode();
        using var tokensColab = await new ClienteOidc(factory)
            .LoginAsync("crm-web", new Identidades.AcessoTeste(colaborador, Guid.Empty, empresa.Id, empresa.Codigo, usuarioColab, "senha nova do caixa"));

        // 5. O Gerente desativa o colaborador: a renovação do token e um novo login são recusados.
        (await doGerente.PostAsync($"/api/v1/acessos/{colaborador}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await navegador.RenovarAsync("crm-web", tokensColab.RootElement.GetProperty("refresh_token").GetString()!))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await new ClienteOidc(factory).EntrarAsync(empresa.Codigo, usuarioColab, "senha nova do caixa")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 6. O Gerente não cria outro Gerente.
        var outro = "out" + Guid.NewGuid().ToString("N")[..8];
        var recusado = await doGerente.PostAsJsonAsync("/api/v1/acessos",
            new { nome = "Outro Gerente", usuario = outro, email = $"{outro}@exemplo.test", cargo = "Gerente", unidades = new[] { empresa.Loja1 }, produtos = _crm }, Ct);
        recusado.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CenarioMinhaEmpresa.CodigoAsync(recusado)).Should().Be("CARGO_NAO_PERMITIDO");
    }
}
