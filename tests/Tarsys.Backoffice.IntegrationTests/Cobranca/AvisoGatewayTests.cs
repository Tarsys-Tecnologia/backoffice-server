using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T022 (spec 008, US3, FR-010, FR-011, SC-003, contracts/aviso-mercadopago.md): o aviso do Mercado Pago dá baixa.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AvisoGatewayTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<long> PagamentosAsync(Guid faturaId) =>
        factory.ConsultarAsync<long>($"select count(*) from gestao.\"PagamentoFatura\" where \"FaturaId\" = '{faturaId}'");

    [Fact]
    public async Task OrderPaga_FaturaPaga_EmailConfirmado_RepetidoNaoMudaNada()
    {
        var pagante = await _cenario.PaganteAsync();
        var order = await _cenario.PixAsync(pagante);
        _cenario.Gateway.Pagar(order);

        (await _cenario.AvisoAsync(order)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Paga");
        (await _cenario.SituacaoCobrancaAsync(order)).Should().Be("Paga");
        (await PagamentosAsync(pagante.Fatura)).Should().Be(1L);
        (await factory.Mailpit.AguardarMensagemParaAsync($"{pagante.Admin.Usuario}@exemplo.test", ModelosEmailCobranca.AssuntoPagamentoConfirmado,
            TimeSpan.FromSeconds(15), Ct)).Should().NotBeNull();

        (await _cenario.AvisoAsync(order)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PagamentosAsync(pagante.Fatura)).Should().Be(1L, "o aviso repetido não paga duas vezes (SC-003)");
    }

    [Fact]
    public async Task AssinaturaInvalidaAusenteOuVelha_401SemMudanca()
    {
        var pagante = await _cenario.PaganteAsync();
        var order = await _cenario.PixAsync(pagante);
        _cenario.Gateway.Pagar(order);

        (await _cenario.AvisoAsync(order, segredo: "segredo-errado")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _cenario.AvisoAsync(order, assinar: false)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _cenario.AvisoAsync(order, quando: DateTimeOffset.UtcNow.AddMinutes(-11))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta");
        (await PagamentosAsync(pagante.Fatura)).Should().Be(0L);
    }

    [Fact]
    public async Task ValorDiferente_MarcaConferirSemBaixa()
    {
        var pagante = await _cenario.PaganteAsync();
        var order = await _cenario.PixAsync(pagante);
        _cenario.Gateway.Pagar(order, valor: pagante.Total - 1);

        (await _cenario.AvisoAsync(order)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta");
        (await factory.ConsultarAsync<bool>($"select \"Conferir\" from gestao.\"Fatura\" where \"Id\" = '{pagante.Fatura}'")).Should().BeTrue();
        (await PagamentosAsync(pagante.Fatura)).Should().Be(0L);
    }

    [Fact]
    public async Task OrderDesconhecida200_TopicoDiferente200_GatewayFalhando500()
    {
        (await _cenario.AvisoAsync("ORDDESCONHECIDA1")).StatusCode.Should().Be(HttpStatusCode.OK);

        var pagante = await _cenario.PaganteAsync();
        var order = await _cenario.PixAsync(pagante);
        _cenario.Gateway.Pagar(order);
        (await _cenario.AvisoAsync(order, tipo: "payment")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta", "outro tópico é ignorado");

        _cenario.Gateway.Indisponivel = true;
        try
        {
            (await _cenario.AvisoAsync(order)).StatusCode.Should().Be(HttpStatusCode.InternalServerError, "o Mercado Pago reenvia");
        }
        finally
        {
            _cenario.Gateway.Indisponivel = false;
        }

        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta");
    }

    [Fact]
    public async Task AcimaDoLimitePorIp_429()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("LimiteTentativas:AvisoGateway", "2"));
        using var http = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        http.DefaultRequestHeaders.Add(IpDaConexaoDeTeste.Cabecalho, "203.0.113.80");

        for (var i = 0; i < 2; i++)
        {
            (await CenarioCobranca.AvisoAsync(http, "ORDLIMITE1")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await CenarioCobranca.AvisoAsync(http, "ORDLIMITE1")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }
}
