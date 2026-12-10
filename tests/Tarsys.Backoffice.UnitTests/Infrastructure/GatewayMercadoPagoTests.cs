using System.Net;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tarsys.Backoffice.Application.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure.Pagamentos;

namespace Tarsys.Backoffice.UnitTests.Infrastructure;

/// <summary>
/// T008 (spec 008, research R5, R6): adaptador da API de Orders do Mercado Pago sem rede, com um
/// <see cref="HttpMessageHandler"/> falso e as respostas gravadas em <c>Exemplos/</c>.
/// </summary>
public sealed class GatewayMercadoPagoTests
{
    private const string _token = "token-de-teste-que-nunca-vai-para-o-log";
    private static readonly DateTimeOffset _agora = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid _cobrancaId = Guid.Parse("0193f000-0000-7000-8000-0000000000c1");
    private static readonly Guid _faturaId = Guid.Parse("0193f000-0000-7000-8000-000000000001");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Exemplo(string nome) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Infrastructure", "Exemplos", $"mercadopago-{nome}.json"));

    private static (GatewayMercadoPago Gateway, HandlerFalso Http, LoggerFalso Log) Criar(string? token = _token, string? pagadorTeste = null)
    {
        var http = new HandlerFalso();
        var log = new LoggerFalso();
        var opcoes = new MercadoPagoOpcoes { AccessToken = token, SegredoAviso = "segredo", PagadorTeste = new PagadorTesteOpcoes { Email = pagadorTeste } };
        var relogio = new FakeTimeProvider(_agora);
        var cliente = new HttpClient(http) { BaseAddress = new Uri("https://api.mercadopago.test/") };
        return (new GatewayMercadoPago(cliente, Options.Create(opcoes), relogio, log), http, log);
    }

    private static PedidoCobranca Pedido(TimeSpan validade) =>
        new(_cobrancaId, _faturaId, 20980, "Fatura TARSYSBOT dez/2026", "admin@empresa.test", "11222333000181", validade);

    [Fact]
    public async Task CriarPix_MontaOPedidoDaApiDeOrders()
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.Created, Exemplo("order-pix-criada"));

        var criada = await gateway.CriarCobrancaPixAsync(Pedido(TimeSpan.FromDays(3) + TimeSpan.FromHours(4)), Ct);

        criada.IsSuccess.Should().BeTrue();
        var pedido = http.Pedidos.Single();
        pedido.Metodo.Should().Be(HttpMethod.Post);
        pedido.Caminho.Should().Be("/v1/orders");
        pedido.Autorizacao.Should().Be($"Bearer {_token}");
        pedido.Idempotencia.Should().Be(_cobrancaId.ToString());
        using var corpo = JsonDocument.Parse(pedido.Corpo!);
        var raiz = corpo.RootElement;
        raiz.GetProperty("type").GetString().Should().Be("online");
        raiz.GetProperty("processing_mode").GetString().Should().Be("automatic");
        raiz.GetProperty("external_reference").GetString().Should().Be(_faturaId.ToString());
        raiz.GetProperty("total_amount").GetString().Should().Be("209.80");
        raiz.GetProperty("payer").GetProperty("email").GetString().Should().Be("admin@empresa.test");
        raiz.GetProperty("payer").GetProperty("identification").GetProperty("type").GetString().Should().Be("CNPJ");
        raiz.GetProperty("payer").GetProperty("identification").GetProperty("number").GetString().Should().Be("11222333000181");
        var pagamento = raiz.GetProperty("transactions").GetProperty("payments")[0];
        pagamento.GetProperty("amount").GetString().Should().Be("209.80");
        pagamento.GetProperty("payment_method").GetProperty("id").GetString().Should().Be("pix");
        pagamento.GetProperty("payment_method").GetProperty("type").GetString().Should().Be("bank_transfer");
        pagamento.GetProperty("expiration_time").GetString().Should().Be("P3DT4H");
    }

    [Fact]
    public async Task CriarPix_LeOCodigoOQrEAValidade()
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.Created, Exemplo("order-pix-criada"));

        var criada = (await gateway.CriarCobrancaPixAsync(Pedido(TimeSpan.FromDays(3) + TimeSpan.FromHours(4)), Ct)).Value;

        criada.IdExterno.Should().Be("ORD01JQ4S4KY8HWQ6NA5PXB65B3D3");
        criada.CodigoPix.Should().StartWith("00020126");
        criada.QrBase64.Should().StartWith("iVBOR");
        criada.ExpiraEm.Should().Be(_agora + TimeSpan.FromDays(3) + TimeSpan.FromHours(4));
    }

    [Theory]
    [InlineData(5, "PT30M")]
    [InlineData(60 * 24 * 40, "P30D")]
    [InlineData(90, "PT1H30M")]
    public async Task CriarPix_ValidadePresaEntreTrintaMinutosETrintaDias(int minutos, string esperado)
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.Created, Exemplo("order-pix-criada"));

        await gateway.CriarCobrancaPixAsync(Pedido(TimeSpan.FromMinutes(minutos)), Ct);

        using var corpo = JsonDocument.Parse(http.Pedidos.Single().Corpo!);
        corpo.RootElement.GetProperty("transactions").GetProperty("payments")[0].GetProperty("expiration_time").GetString().Should().Be(esperado);
    }

    [Fact]
    public async Task CriarPix_CpfVaiComoCpf_PagadorDeTesteSubstituiOEmail()
    {
        var (gateway, http, _) = Criar(pagadorTeste: "test_user_123@testuser.com");
        http.Responder(HttpStatusCode.Created, Exemplo("order-pix-criada"));

        await gateway.CriarCobrancaPixAsync(Pedido(TimeSpan.FromDays(1)) with { Documento = "52998224725" }, Ct);

        using var corpo = JsonDocument.Parse(http.Pedidos.Single().Corpo!);
        var pagador = corpo.RootElement.GetProperty("payer");
        pagador.GetProperty("email").GetString().Should().Be("test_user_123@testuser.com");
        pagador.GetProperty("identification").GetProperty("type").GetString().Should().Be("CPF");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task CriarPix_FalhaDoGateway_GatewayIndisponivel(HttpStatusCode status)
    {
        var (gateway, http, _) = Criar();
        http.Responder(status, """{"errors":[{"code":"x"}]}""");

        var resultado = await gateway.CriarCobrancaPixAsync(Pedido(TimeSpan.FromDays(1)), Ct);

        resultado.Error!.Code.Should().Be(Error.Codigos.GatewayIndisponivel);
    }

    [Fact]
    public async Task CriarPix_Timeout_GatewayIndisponivel()
    {
        var (gateway, http, _) = Criar();
        http.Falhar(new TaskCanceledException("timeout"));

        (await gateway.CriarCobrancaPixAsync(Pedido(TimeSpan.FromDays(1)), Ct)).Error!.Code.Should().Be(Error.Codigos.GatewayIndisponivel);
    }

    [Fact]
    public async Task CriarPix_SemToken_GatewayIndisponivelSemChamar()
    {
        var (gateway, http, _) = Criar(token: null);

        (await gateway.CriarCobrancaPixAsync(Pedido(TimeSpan.FromDays(1)), Ct)).Error!.Code.Should().Be(Error.Codigos.GatewayIndisponivel);

        http.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Consultar_OrderPaga()
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.OK, Exemplo("order-paga"));

        var situacao = (await gateway.ConsultarAsync("ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", Ct)).Value!;

        http.Pedidos.Single().Caminho.Should().Be("/v1/orders/ORD01JQ4S4KY8HWQ6NA5PXB65B3D3");
        http.Pedidos.Single().Metodo.Should().Be(HttpMethod.Get);
        situacao.Estado.Should().Be(EstadoCobrancaGateway.Paga);
        situacao.ValorPago.Should().Be(20980);
        situacao.ReferenciaExterna.Should().Be(_faturaId.ToString());
        situacao.PagaEm.Should().Be(new DateTimeOffset(2026, 12, 10, 15, 5, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task Consultar_OrderExpirada()
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.OK, Exemplo("order-expirada"));

        (await gateway.ConsultarAsync("ORD01", Ct)).Value!.Estado.Should().Be(EstadoCobrancaGateway.Expirada);
    }

    [Fact]
    public async Task Consultar_OrderPendente()
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.OK, Exemplo("order-pix-criada"));

        var situacao = (await gateway.ConsultarAsync("ORD01", Ct)).Value!;

        situacao.Estado.Should().Be(EstadoCobrancaGateway.Pendente);
        situacao.ValorPago.Should().BeNull();
    }

    [Fact]
    public async Task Consultar_NaoEncontrada_Nulo()
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.NotFound, """{"errors":[]}""");

        var resultado = await gateway.ConsultarAsync("ORD-NAO-EXISTE", Ct);

        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().BeNull();
    }

    [Fact]
    public async Task Consultar_ErroDoServidor_GatewayIndisponivel()
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.ServiceUnavailable, "");

        (await gateway.ConsultarAsync("ORD01", Ct)).Error!.Code.Should().Be(Error.Codigos.GatewayIndisponivel);
    }

    [Fact]
    public async Task Cancelar_PostNoCancel_EFalhaNaoPropaga()
    {
        var (gateway, http, _) = Criar();
        http.Responder(HttpStatusCode.Conflict, """{"errors":[]}""");

        await gateway.CancelarAsync("ORD01", Ct);

        http.Pedidos.Single().Caminho.Should().Be("/v1/orders/ORD01/cancel");
        http.Pedidos.Single().Idempotencia.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Token_NuncaVaiParaOLog()
    {
        var (gateway, http, log) = Criar();
        http.Responder(HttpStatusCode.InternalServerError, $$"""{"message":"falhou","token":"{{_token}}"}""");

        await gateway.CriarCobrancaPixAsync(Pedido(TimeSpan.FromDays(1)), Ct);

        log.Mensagens.Should().NotBeEmpty();
        log.Mensagens.Should().NotContain(m => m.Contains(_token, StringComparison.Ordinal));
    }

    /// <summary>Responde em fila e guarda o que recebeu.</summary>
    private sealed class HandlerFalso : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _respostas = new();

        public sealed record Pedido(HttpMethod Metodo, string Caminho, string? Autorizacao, string? Idempotencia, string? Corpo);

        public List<Pedido> Pedidos { get; } = [];

        public void Responder(HttpStatusCode status, string corpo) =>
            _respostas.Enqueue(() => new HttpResponseMessage(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") });

        public void Falhar(Exception erro) => _respostas.Enqueue(() => throw erro);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidos.Add(new Pedido(request.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-Idempotency-Key", out var chave) ? chave.Single() : null,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            return _respostas.Dequeue()();
        }
    }

    private sealed class LoggerFalso : ILogger<GatewayMercadoPago>
    {
        public List<string> Mensagens { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Mensagens.Add(formatter(state, exception) + exception);
    }
}
