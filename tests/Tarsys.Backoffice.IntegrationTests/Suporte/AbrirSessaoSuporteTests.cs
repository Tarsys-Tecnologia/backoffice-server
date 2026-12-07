using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>T011 (spec 006, US1; FR-001–FR-003, FR-007, FR-020; research R2, R3): abrir a sessão de suporte.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AbrirSessaoSuporteTests(BackofficeFactory factory)
{
    private readonly CenarioSuporte _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Staff_Abre_201ComPrazoDoParametroEUrlDeEntrada()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();

        var resposta = await CenarioSuporte.AbrirAsync(staff.Api, piloto.Id, motivo: "  chamado 123: campanha parada  ");

        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = await CenarioSuporte.JsonAsync(resposta);
        var sessao = json.RootElement;
        var id = sessao.GetProperty("id").GetGuid();
        resposta.Headers.Location!.ToString().Should().Be($"/api/v1/suporte/sessoes/{id}");
        sessao.GetProperty("empresa").GetProperty("id").GetGuid().Should().Be(piloto.Id);
        sessao.GetProperty("empresa").GetProperty("codigo").GetString().Should().Be(piloto.Codigo);
        sessao.GetProperty("empresa").GetProperty("nome").GetString().Should().Be($"Empresa {piloto.Codigo}");
        sessao.GetProperty("produto").GetString().Should().Be("TARSYSBOT");
        sessao.GetProperty("staff").GetProperty("id").GetGuid().Should().Be(staff.Acesso.Id);
        sessao.GetProperty("staff").GetProperty("nome").GetString().Should().Be($"Pessoa {staff.Acesso.Usuario}");
        sessao.GetProperty("motivo").GetString().Should().Be("chamado 123: campanha parada");
        sessao.GetProperty("situacao").GetString().Should().Be("Ativa");
        sessao.GetProperty("encerradaEm").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        sessao.GetProperty("encerradaPor").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        sessao.GetProperty("motivoEncerramento").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        (sessao.GetProperty("fimPrevisto").GetDateTimeOffset() - sessao.GetProperty("iniciadaEm").GetDateTimeOffset())
            .Should().Be(TimeSpan.FromMinutes(60), "auth.suporte.duracaoMinutos do Sistema");
        sessao.GetProperty("urlEntrada").GetString().Should().Be(BackofficeFactory.UrlEntradaSuporteBot.Replace("{id}", id.ToString(), StringComparison.Ordinal));

        (await factory.ConsultarAsync<long>(
                $"select count(*) from identidade.\"RegistroAutenticacao\" where \"SessaoSuporteId\" = '{id}' and \"Evento\" = 'SuporteAberto' " +
                $"and \"AcessoId\" = '{staff.Acesso.Id}' and \"EmpresaId\" = '{piloto.Id}'"))
            .Should().Be(1, "abrir entra no registro de autenticação (FR-020)");
        (await factory.ConsultarAsync<long>(
                $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Identidade.SessaoSuporte' and \"EntidadeId\" = '{id}' and \"UsuarioId\" = '{staff.Acesso.Id}'"))
            .Should().Be(1, "abrir entra na auditoria com o staff (Art. II)");
    }

    [Fact]
    public async Task ProdutoSemRotaConfigurada_UrlEntradaNula()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();

        using var json = await CenarioSuporte.JsonAsync(await CenarioSuporte.AbrirAsync(staff.Api, piloto.Id, "CRM"));

        json.RootElement.GetProperty("urlEntrada").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    [Fact]
    public async Task DuracaoSobrescritaPelaEmpresa_NaoVale()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            (await escopo.ServiceProvider.GetRequiredService<IDispatcher>()
                .Send(new DefinirValorParametroCommand("auth.suporte.duracaoMinutos", piloto.Id, "15"), Ct)).IsSuccess.Should().BeTrue();
        }

        using var json = await CenarioSuporte.JsonAsync(await CenarioSuporte.AbrirAsync(staff.Api, piloto.Id));

        (json.RootElement.GetProperty("fimPrevisto").GetDateTimeOffset() - json.RootElement.GetProperty("iniciadaEm").GetDateTimeOffset())
            .Should().Be(TimeSpan.FromMinutes(60), "o prazo do suporte é política da Tarsys (research R2)");
    }

    public static TheoryData<string, string> Invalidos => new()
    {
        { "TARSYSBOT", "curto" },
        { "TARSYSBOT", "            " },
        { "TARSYSBOT", new string('a', 501) },
        { "BACKOFFICE", CenarioSuporte.MotivoPadrao },
        { "crm", CenarioSuporte.MotivoPadrao },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task CorpoInvalido_400(string produto, string motivo)
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();

        var resposta = await CenarioSuporte.AbrirAsync(staff.Api, piloto.Id, produto, motivo);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CenarioSuporte.CodigoAsync(resposta)).Should().Be("VALIDACAO");
        (await factory.ConsultarAsync<long>($"select count(*) from identidade.\"SessaoSuporte\" where \"EmpresaId\" = '{piloto.Id}'")).Should().Be(0);
    }

    [Fact]
    public async Task EmpresaTarsys_400_EInexistente_404()
    {
        var staff = await _cenario.StaffAsync();

        var tarsys = await CenarioSuporte.AbrirAsync(staff.Api, Identidades.Tarsys.Id);
        tarsys.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CenarioSuporte.CodigoAsync(tarsys)).Should().Be("VALIDACAO");

        var inexistente = await CenarioSuporte.AbrirAsync(staff.Api, Guid.CreateVersion7());
        inexistente.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CenarioSuporte.CodigoAsync(inexistente)).Should().Be("NAO_ENCONTRADO");
    }

    [Fact]
    public async Task ChaveProvisoria_403()
    {
        var piloto = await _cenario.PilotoAsync();

        var resposta = await CenarioSuporte.AbrirAsync(_cenario.ComChave(), piloto.Id);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a chave não identifica uma pessoa para o act (FR-007)");
        (await CenarioSuporte.CodigoAsync(resposta)).Should().Be("PROIBIDO");
    }

    [Fact]
    public async Task TokenDeAdministradorDoCliente_403()
    {
        var piloto = await _cenario.PilotoAsync();
        var admin = await _cenario.Identidades.AcessoAsync(piloto, Cargo.Administrador, unidades: []);
        var http = await new CenarioMinhaEmpresa(factory).ClienteAsync(admin);

        var resposta = await CenarioSuporte.AbrirAsync(http, piloto.Id);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a política do staff barra o token do conta-web antes do controller (corpo vazio, como na 005)");
    }

    [Fact]
    public async Task StaffDesativadoDepoisDoToken_403()
    {
        var staff = await _cenario.StaffAsync();
        var piloto = await _cenario.PilotoAsync();
        await factory.ConsultarAsync<object>(
            $"update identidade.\"Acesso\" set \"Situacao\" = 'Desativado' where \"Id\" = '{staff.Acesso.Id}'");

        var resposta = await CenarioSuporte.AbrirAsync(staff.Api, piloto.Id);

        resposta.StatusCode.Should().Be(HttpStatusCode.Forbidden, "o staff é relido do banco (research R2)");
        (await CenarioSuporte.CodigoAsync(resposta)).Should().Be("PROIBIDO");
    }

    [Fact]
    public async Task SemCredencial_401()
    {
        var piloto = await _cenario.PilotoAsync();
        var http = factory.CreateClient();

        (await http.PostAsJsonAsync("/api/v1/suporte/sessoes", new { empresaId = piloto.Id, produto = "CRM", motivo = CenarioSuporte.MotivoPadrao }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
