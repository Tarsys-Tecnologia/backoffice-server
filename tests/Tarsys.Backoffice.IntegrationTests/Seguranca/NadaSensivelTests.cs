using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>
/// US7-3 (spec 003, T064, FR-027, SC-006): cada evento da autenticação fica registrado com IP, navegador e correlação,
/// e nenhuma senha, código, token ou hash aparece em log, auditoria ou registro de autenticação, no fluxo inteiro.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed partial class NadaSensivelTests(BackofficeFactory factory)
{
    private const string _navegador = "NavegadorDeTeste/1.0";
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [GeneratedRegex(@"https://login\.teste/ativar\?token=(\S+)")]
    private static partial Regex LinkAtivar();

    [GeneratedRegex(@"\b(\d{6})\b")]
    private static partial Regex Codigo();

    private async Task<string> TextoDaTabelaAsync(string sql)
    {
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand(sql, conexao);
        return (await comando.ExecuteScalarAsync(Ct)) as string ?? string.Empty;
    }

    [Fact]
    public async Task FluxoCompleto_RegistraCadaEvento_ESemSegredoEmLogAuditoriaOuRegistro()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        var acesso = await _identidades.AcessoAsync(empresa, Cargo.Gerente, ativo: false, comSenha: false);
        var email = $"{acesso.Usuario}@exemplo.test";
        const string senha1 = "primeira senha sigilosa 7731";
        const string senha2 = "segunda senha sigilosa 8842";
        const string senhaErrada = "senha errada sigilosa 9953";

        // Convite → ativar.
        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            (await escopo.ServiceProvider.GetRequiredService<IDispatcher>().Send(new EnviarConviteCommand(acesso.Id), Ct)).IsSuccess.Should().BeTrue();
        }

        var convite = await factory.Mailpit.AguardarMensagemParaAsync(email, "Seu acesso Tarsys: defina sua senha", TimeSpan.FromSeconds(15), Ct);
        var tokenConvite = Uri.UnescapeDataString(LinkAtivar().Match(convite!.Value.GetProperty("Text").GetString()!).Groups[1].Value);
        var navegador = new ClienteOidc(factory);
        navegador.Http.DefaultRequestHeaders.UserAgent.ParseAdd(_navegador);
        (await navegador.PostAsync("/api/v1/autenticacao/ativar", new { token = tokenConvite, novaSenha = senha1 })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        var hash1 = await factory.ConsultarAsync<string>($"select \"HashSenha\" from identidade.\"Pessoa\" where \"Id\" = '{acesso.PessoaId}'");

        // Senha errada em outro navegador.
        var outro = new ClienteOidc(factory);
        outro.Http.DefaultRequestHeaders.UserAgent.ParseAdd(_navegador);
        (await outro.EntrarAsync(acesso.Codigo, acesso.Usuario, senhaErrada)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Login com código (um código errado antes do certo) → tokens.
        var pkce = ClienteOidc.NovoPkce();
        await navegador.AutorizarAsync("crm-web", pkce);
        (await navegador.EntrarAsync(acesso.Codigo, acesso.Usuario, senha1)).EnsureSuccessStatusCode();
        var mensagem = await factory.Mailpit.AguardarMensagemParaAsync(email, "Seu código de acesso Tarsys", TimeSpan.FromSeconds(15), Ct);
        var codigo = Codigo().Match(mensagem!.Value.GetProperty("Text").GetString()!).Groups[1].Value;
        var codigoErrado = codigo == "000000" ? "111111" : "000000";
        (await navegador.PostAsync("/api/v1/autenticacao/codigo", new { codigo = codigoErrado })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await navegador.PostAsync("/api/v1/autenticacao/codigo", new { codigo })).EnsureSuccessStatusCode();
        var token = await navegador.TrocarCodigoAsync("crm-web", ClienteOidc.CodigoDe(await navegador.AutorizarAsync("crm-web", pkce)), pkce);
        using var tokens = JsonDocument.Parse(await token.Content.ReadAsStringAsync(Ct));
        var accessToken = tokens.RootElement.GetProperty("access_token").GetString()!;
        var refreshToken = tokens.RootElement.GetProperty("refresh_token").GetString()!;

        // Troca voluntária (revoga as outras sessões), sair e desativar pelo staff (revoga).
        (await navegador.PostAsync("/api/v1/autenticacao/trocar-senha", new { senhaAtual = senha1, novaSenha = senha2 })).EnsureSuccessStatusCode();
        var hash2 = await factory.ConsultarAsync<string>($"select \"HashSenha\" from identidade.\"Pessoa\" where \"Id\" = '{acesso.PessoaId}'");
        (await navegador.PostAsync("/api/v1/autenticacao/sair")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var staff = EmpresasTests.ClienteStaff(factory);
        staff.DefaultRequestHeaders.UserAgent.ParseAdd(_navegador);
        (await staff.PostAsync($"/api/v1/empresas/{empresa.Id}/acessos/{acesso.Id}/desativar", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Cada evento registrado, com IP, navegador e correlação.
        var eventos = await TextoDaTabelaAsync(
            $"select string_agg(\"Evento\" || '|' || coalesce(\"Ip\", '') || '|' || coalesce(\"Navegador\", '') || '|' || coalesce(\"CorrelationId\", ''), E'\\n') " +
            $"from identidade.\"RegistroAutenticacao\" where \"AcessoId\" = '{acesso.Id}'");
        var linhas = eventos.Split('\n').Select(l => l.Split('|')).ToList();
        linhas.Select(l => l[0]).Should().Contain(["ConviteAceito", "LoginFalha", "LoginSucesso", "CodigoEnviado", "CodigoFalha",
            "SenhaTrocada", "Saida", "SessaoRevogada"]);
        linhas.Should().AllSatisfy(l =>
        {
            l[1].Should().NotBeEmpty($"{l[0]} com IP");
            l[2].Should().Be(_navegador, $"{l[0]} com navegador");
            l[3].Should().NotBeEmpty($"{l[0]} com correlação");
        });

        // Nada sensível em log, auditoria ou registro.
        var segredos = new[] { senha1, senha2, senhaErrada, codigo, tokenConvite, accessToken, refreshToken, hash1, hash2 };
        var logs = factory.Logs.TextoCompleto();
        var auditoria = await TextoDaTabelaAsync("select string_agg(a::text, E'\\n') from comum.\"Auditoria\" a");
        var registro = await TextoDaTabelaAsync("select string_agg(r::text, E'\\n') from identidade.\"RegistroAutenticacao\" r");
        foreach (var segredo in segredos)
        {
            // Inteiro, sem letra, dígito ou ponto colado: um código de 6 dígitos não "aparece" dentro de um id ou de um tempo.
            var inteiro = new Regex($@"(?<![0-9A-Za-z.]){Regex.Escape(segredo)}(?![0-9A-Za-z.])");
            inteiro.IsMatch(logs).Should().BeFalse($"log sem {Rotulo(segredo)}");
            inteiro.IsMatch(auditoria).Should().BeFalse($"auditoria sem {Rotulo(segredo)}");
            inteiro.IsMatch(registro).Should().BeFalse($"registro de autenticação sem {Rotulo(segredo)}");
        }

        string Rotulo(string segredo) => segredo == codigo ? "o código" : segredo.Length > 40 ? "token ou hash" : "senha ou link";
    }
}
