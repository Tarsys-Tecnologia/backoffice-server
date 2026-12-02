using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>US3 (spec 003, T040, T041): convite por e-mail e senha provisória.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed partial class PrimeiroAcessoTests(BackofficeFactory factory)
{
    private const string _assuntoConvite = "Seu acesso Tarsys: defina sua senha";
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [GeneratedRegex(@"https://login\.teste/ativar\?token=(\S+)")]
    private static partial Regex LinkAtivar();

    private async Task ConvidarAsync(Guid acessoId)
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var resultado = await escopo.ServiceProvider.GetRequiredService<IDispatcher>().Send(new EnviarConviteCommand(acessoId), Ct);
        resultado.IsSuccess.Should().BeTrue(resultado.Error?.Message);
    }

    private async Task<string> TokenDoConviteAsync(string usuario)
    {
        var mensagem = await factory.Mailpit.AguardarMensagemParaAsync($"{usuario}@exemplo.test", _assuntoConvite, TimeSpan.FromSeconds(15), Ct);
        mensagem.Should().NotBeNull("o convite sai pela fila de e-mail");
        return Uri.UnescapeDataString(LinkAtivar().Match(mensagem!.Value.GetProperty("Text").GetString()!).Groups[1].Value);
    }

    private async Task<string> AguardarOutroTokenAsync(string usuario, string diferenteDe)
    {
        for (var i = 0; i < 40; i++)
        {
            var token = await TokenDoConviteAsync(usuario);
            if (token != diferenteDe)
            {
                return token;
            }

            await Task.Delay(250, Ct);
        }

        throw new InvalidOperationException("O segundo convite não chegou.");
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct));

    [Fact]
    public async Task Convite_ConsultaAtivaEDepoisOLinkNaoValeMais_EAPessoaEntra()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, Cargo.Colaborador, email: null, ativo: false, comSenha: false,
            ajustar: (_, p) => p.Editar(p.Nome, $"{p.Nome.Split(' ')[1]}@exemplo.test", false));
        await ConvidarAsync(acesso.Id);
        var token = await TokenDoConviteAsync(acesso.Usuario);
        var navegador = new ClienteOidc(factory);

        var consulta = await navegador.PostAsync("/api/v1/autenticacao/convite", new { token });
        consulta.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var dados = await JsonAsync(consulta))
        {
            dados.RootElement.GetProperty("codigoEmpresa").GetString().Should().Be(empresa.Codigo);
            dados.RootElement.GetProperty("usuario").GetString().Should().Be(acesso.Usuario);
            dados.RootElement.GetProperty("regrasSenha").GetProperty("tamanhoMinimo").GetInt32().Should().Be(8);
        }

        var comum = await navegador.PostAsync("/api/v1/autenticacao/ativar", new { token, novaSenha = "123456789" });
        comum.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using (var erro = await JsonAsync(comum))
        {
            erro.RootElement.GetProperty("errors").TryGetProperty("novaSenha", out _).Should().BeTrue();
        }

        (await navegador.PostAsync("/api/v1/autenticacao/ativar", new { token, novaSenha = "lua verde da praia" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await factory.ConsultarAsync<string>($"select \"Situacao\" from identidade.\"Acesso\" where \"Id\" = '{acesso.Id}'")).Should().Be("Ativo");
        (await factory.ConsultarAsync<bool>($"select \"EmailConfirmado\" from identidade.\"Pessoa\" where \"Id\" = '{acesso.PessoaId}'")).Should().BeTrue();

        var deNovo = await navegador.PostAsync("/api/v1/autenticacao/ativar", new { token, novaSenha = "outra senha boa" });
        deNovo.StatusCode.Should().Be(HttpStatusCode.Gone);
        using (var erro = await JsonAsync(deNovo))
        {
            erro.RootElement.GetProperty("code").GetString().Should().Be("LINK_INVALIDO");
        }

        using var etapa = await JsonAsync(await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, "lua verde da praia"));
        etapa.RootElement.GetProperty("etapa").GetString().Should().Be("Concluido");
    }

    [Fact]
    public async Task Convite_Reenviado_OAnteriorDeixaDeValer_EVencidoTambem410()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, Cargo.Administrador, ativo: false, comSenha: false);
        await ConvidarAsync(acesso.Id);
        var primeiro = await TokenDoConviteAsync(acesso.Usuario);
        await ConvidarAsync(acesso.Id);
        var segundo = await AguardarOutroTokenAsync(acesso.Usuario, primeiro);
        var navegador = new ClienteOidc(factory);

        (await navegador.PostAsync("/api/v1/autenticacao/convite", new { token = primeiro })).StatusCode.Should().Be(HttpStatusCode.Gone);
        (await navegador.PostAsync("/api/v1/autenticacao/convite", new { token = segundo })).StatusCode.Should().Be(HttpStatusCode.OK);

        await using (var conexao = new Npgsql.NpgsqlConnection(factory.ConnectionString))
        {
            await conexao.OpenAsync(Ct);
            await using var comando = new Npgsql.NpgsqlCommand(
                $"update identidade.\"TokenUsoUnico\" set \"ExpiraEm\" = now() - interval '1 minute' where \"AcessoId\" = '{acesso.Id}'", conexao);
            await comando.ExecuteNonQueryAsync(Ct);
        }

        (await navegador.PostAsync("/api/v1/autenticacao/convite", new { token = segundo })).StatusCode.Should().Be(HttpStatusCode.Gone, "vencido");
        (await navegador.PostAsync("/api/v1/autenticacao/convite", new { token = "inexistente" })).StatusCode.Should().Be(HttpStatusCode.Gone);
    }

    [Fact]
    public void NenhumaRotaDaApiTemTokenNoCaminho()
    {
        var rotas = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText ?? string.Empty);

        rotas.Should().NotContain(r => r.Contains("{token", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SenhaProvisoria_TrocaObrigatoriaAntesDoToken_DepoisAtivaEEntra()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, ativo: false,
            ajustar: (_, p) => p.DefinirSenhaProvisoria(p.HashSenha!, DateTimeOffset.UtcNow.AddHours(72)));
        var navegador = new ClienteOidc(factory);
        var pkce = ClienteOidc.NovoPkce();
        await navegador.AutorizarAsync("crm-web", pkce);

        using (var etapa = await JsonAsync(await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha)))
        {
            etapa.RootElement.GetProperty("etapa").GetString().Should().Be("TrocarSenha");
        }

        (await navegador.AutorizarAsync("crm-web", pkce)).Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be(BackofficeFactory.UrlFrontLogin);
        using (var sessao = JsonDocument.Parse(await navegador.Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct)))
        {
            sessao.RootElement.GetProperty("etapa").GetString().Should().Be("TrocarSenha");
            sessao.RootElement.GetProperty("regrasSenha").GetProperty("tamanhoMinimo").GetInt32().Should().Be(8);
            sessao.RootElement.GetProperty("regrasSenha").GetProperty("tamanhoMaximo").GetInt32().Should().Be(128);
        }

        var troca = await navegador.PostAsync("/api/v1/autenticacao/trocar-senha", new { novaSenha = "minha senha nova boa" });
        troca.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var etapa = await JsonAsync(troca))
        {
            etapa.RootElement.GetProperty("etapa").GetString().Should().Be("Concluido");
        }

        ClienteOidc.CodigoDe(await navegador.AutorizarAsync("crm-web", pkce)).Should().NotBeNullOrEmpty();
        (await factory.ConsultarAsync<string>($"select \"Situacao\" from identidade.\"Acesso\" where \"Id\" = '{acesso.Id}'")).Should().Be("Ativo");
    }

    [Fact]
    public async Task SenhaProvisoriaVencida_CredenciaisInvalidas()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, ativo: false,
            ajustar: (_, p) => p.DefinirSenhaProvisoria(p.HashSenha!, DateTimeOffset.UtcNow.AddMinutes(-1)));

        var resposta = await new ClienteOidc(factory).EntrarAsync(acesso.Codigo, acesso.Usuario, acesso.Senha);

        resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TrocaVoluntaria_ExigeSenhaAtual_EDerrubaAsOutrasSessoes()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa);
        var outroNavegador = new ClienteOidc(factory);
        using var tokensDoOutro = await outroNavegador.LoginAsync("crm-web", acesso);
        var navegador = new ClienteOidc(factory);
        await navegador.LoginAsync("crm-web", acesso);

        (await navegador.PostAsync("/api/v1/autenticacao/trocar-senha", new { novaSenha = "minha senha nova boa" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "sem a senha atual");
        (await navegador.PostAsync("/api/v1/autenticacao/trocar-senha", new { senhaAtual = acesso.Senha, novaSenha = "minha senha nova boa" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var renovacao = await outroNavegador.RenovarAsync("crm-web", tokensDoOutro.RootElement.GetProperty("refresh_token").GetString()!);
        renovacao.StatusCode.Should().Be(HttpStatusCode.BadRequest, "a troca de senha derruba as outras sessões");
        using var sessaoDoOutro = JsonDocument.Parse(await outroNavegador.Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct));
        sessaoDoOutro.RootElement.GetProperty("autenticado").GetBoolean().Should().BeFalse();
        using var sessaoDeQuemTrocou = JsonDocument.Parse(await navegador.Http.GetStringAsync("/api/v1/autenticacao/sessao", Ct));
        sessaoDeQuemTrocou.RootElement.GetProperty("autenticado").GetBoolean().Should().BeTrue("quem trocou continua logado");
    }
}
