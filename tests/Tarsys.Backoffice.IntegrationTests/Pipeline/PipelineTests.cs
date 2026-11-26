using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Serilog.Events;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Pipeline;

/// <summary>US1: um caso de uso atravessa o pipeline e deixa rastro (spec 001, cenários US1-1 a US1-5).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class PipelineTests(BackofficeFactory factory)
{
    private const string _cabecalhoCorrelacao = "X-Correlation-Id";

    private static string Unico(string prefixo) => $"{prefixo}-{Guid.NewGuid():N}";

    [Fact]
    public async Task CriarExemplo_Valido_GravaDadoEAuditoriaComQuemQuandoEntidadeAcaoEDepois()
    {
        var cliente = factory.CreateClient();
        var nome = Unico("valido");

        var resposta = await cliente.PostAsJsonAsync("/api/v1/exemplos", new { nome }, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = await resposta.Content.ReadFromJsonAsync<Guid>(TestContext.Current.CancellationToken);
        (await factory.ConsultarAsync<long>($"select count(*) from teste.\"Exemplo\" where \"Id\" = '{id}'")).Should().Be(1);

        var auditoria = await factory.ConsultarAsync<string>(
            $"""select row_to_json(a)::text from comum."Auditoria" a where "EntidadeId" = '{id}'""");
        using var json = JsonDocument.Parse(auditoria);
        var linha = json.RootElement;
        linha.GetProperty("Acao").GetString().Should().Be("Criado");
        linha.GetProperty("Entidade").GetString().Should().Be("ExemploEntidade");
        linha.GetProperty("UsuarioNome").GetString().Should().Be("sistema");
        linha.GetProperty("UsuarioId").ValueKind.Should().Be(JsonValueKind.Null);
        linha.GetProperty("Antes").ValueKind.Should().Be(JsonValueKind.Null);
        linha.GetProperty("Depois").GetProperty("Nome").GetString().Should().Be(nome);
        linha.GetProperty("OcorreuEm").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task CriarExemplo_Invalido_Retorna400ValidacaoComErrosECorrelationId_SemGravarNada()
    {
        var cliente = factory.CreateClient();
        var auditoriasAntes = await factory.ConsultarAsync<long>("select count(*) from comum.\"Auditoria\"");

        var resposta = await cliente.PostAsJsonAsync("/api/v1/exemplos", new { nome = "" }, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        resposta.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        corpo.RootElement.GetProperty("code").GetString().Should().Be("VALIDACAO");
        corpo.RootElement.GetProperty("status").GetInt32().Should().Be(400);
        corpo.RootElement.GetProperty("errors").GetProperty("nome").GetArrayLength().Should().BeGreaterThan(0);
        corpo.RootElement.GetProperty("correlationId").GetString().Should().NotBeNullOrEmpty();
        (await factory.ConsultarAsync<long>("select count(*) from comum.\"Auditoria\"")).Should().Be(auditoriasAntes);
    }

    [Fact]
    public async Task Falhar_HandlerLancaExcecao_Retorna500SemDetalheDesfazELogaComOMesmoCorrelationId()
    {
        var cliente = factory.CreateClient();
        var nome = Unico("falha");

        var resposta = await cliente.PostAsJsonAsync("/api/v1/exemplos/falhar", new { nome }, TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        texto.Should().NotContain("InvalidOperationException").And.NotContain("Falha proposital").And.NotContain(" at ");
        using var corpo = JsonDocument.Parse(texto);
        corpo.RootElement.GetProperty("code").GetString().Should().Be("ERRO_INTERNO");
        var correlationId = corpo.RootElement.GetProperty("correlationId").GetString()!;

        (await factory.ConsultarAsync<long>($"select count(*) from teste.\"Exemplo\" where \"Nome\" = '{nome}'")).Should().Be(0);
        factory.Logs.ComCorrelacao(correlationId)
            .Should().Contain(e => e.Level == LogEventLevel.Error && e.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task ObterExemplo_Consulta_NaoGravaAuditoria()
    {
        var cliente = factory.CreateClient();
        var criado = await cliente.PostAsJsonAsync("/api/v1/exemplos", new { nome = Unico("consulta") }, TestContext.Current.CancellationToken);
        var id = await criado.Content.ReadFromJsonAsync<Guid>(TestContext.Current.CancellationToken);
        var auditoriasAntes = await factory.ConsultarAsync<long>("select count(*) from comum.\"Auditoria\"");

        var resposta = await cliente.GetAsync($"/api/v1/exemplos/{id}", TestContext.Current.CancellationToken);

        resposta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.ConsultarAsync<long>("select count(*) from comum.\"Auditoria\"")).Should().Be(auditoriasAntes);
    }

    [Fact]
    public async Task CorrelationId_Recebido_VoltaNaRespostaNoLogENaAuditoria()
    {
        var cliente = factory.CreateClient();
        var correlationId = Unico("corr");
        using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/exemplos")
        {
            Content = JsonContent.Create(new { nome = Unico("corr") }),
        };
        pedido.Headers.Add(_cabecalhoCorrelacao, correlationId);

        var resposta = await cliente.SendAsync(pedido, TestContext.Current.CancellationToken);

        resposta.Headers.GetValues(_cabecalhoCorrelacao).Single().Should().Be(correlationId);
        var id = await resposta.Content.ReadFromJsonAsync<Guid>(TestContext.Current.CancellationToken);
        (await factory.ConsultarAsync<string>($"select \"CorrelationId\" from comum.\"Auditoria\" where \"EntidadeId\" = '{id}'"))
            .Should().Be(correlationId);
        factory.Logs.ComCorrelacao(correlationId).Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("tem espaço e é inválido")]
    public async Task CorrelationId_AusenteOuInvalido_GeraUmNovo(string? recebido)
    {
        var cliente = factory.CreateClient();
        using var pedido = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/exemplos/{Guid.NewGuid()}");
        if (recebido is not null)
        {
            pedido.Headers.TryAddWithoutValidation(_cabecalhoCorrelacao, recebido);
        }

        var resposta = await cliente.SendAsync(pedido, TestContext.Current.CancellationToken);

        var gerado = resposta.Headers.GetValues(_cabecalhoCorrelacao).Single();
        gerado.Should().MatchRegex("^[A-Za-z0-9._-]{1,64}$").And.NotBe(recebido);
    }
}
