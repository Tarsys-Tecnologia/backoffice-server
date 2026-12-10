using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>T021 (spec 008, US3, FR-009, FR-021, Art. II): o Administrador vê as faturas da própria empresa e pede o Pix.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class MinhasFaturasTests(BackofficeFactory factory)
{
    private readonly CenarioCobranca _cenario = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> DeveSerAsync(HttpResponseMessage resposta, HttpStatusCode status)
    {
        resposta.StatusCode.Should().Be(status, await resposta.Content.ReadAsStringAsync(Ct));
        return await CenarioCobranca.JsonAsync(resposta);
    }

    [Fact]
    public async Task ListaEDetalhe_SoDaPropriaEmpresa()
    {
        var pagante = await _cenario.PaganteAsync();
        var outro = await _cenario.PaganteAsync();

        using (var lista = await DeveSerAsync(await pagante.Cliente.GetAsync("/api/v1/empresa/faturas", Ct), HttpStatusCode.OK))
        {
            lista.RootElement.GetProperty("total").GetInt32().Should().Be(1);
            var item = lista.RootElement.GetProperty("itens")[0];
            item.GetProperty("id").GetGuid().Should().Be(pagante.Fatura);
            item.GetProperty("produto").GetString().Should().Be("TARSYSBOT");
            item.GetProperty("situacao").GetString().Should().Be("Aberta");
            item.GetProperty("total").GetInt64().Should().Be(pagante.Total);
        }

        using (var detalhe = await DeveSerAsync(await pagante.Cliente.GetAsync($"/api/v1/empresa/faturas/{pagante.Fatura}", Ct), HttpStatusCode.OK))
        {
            detalhe.RootElement.GetProperty("itens").GetArrayLength().Should().Be(1);
            detalhe.RootElement.TryGetProperty("motivoConferencia", out _).Should().BeFalse("o cliente não vê observações internas do staff");
        }

        (await pagante.Cliente.GetAsync($"/api/v1/empresa/faturas/{outro.Fatura}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CenarioCobranca.PedirPixAsync(pagante.Cliente, outro.Fatura)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Gerente_403()
    {
        var pagante = await _cenario.PaganteAsync();
        var gerente = await _cenario.Planos.Identidades.AcessoAsync(pagante.Empresa, Cargo.Gerente, unidades: [pagante.Empresa.Loja1]);
        using var cliente = await _cenario.MinhaEmpresa.ClienteAsync(gerente);

        (await cliente.GetAsync("/api/v1/empresa/faturas", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CenarioCobranca.PedirPixAsync(cliente, pagante.Fatura)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Pix_CriaNoGateway_PedirDeNovoDevolveAMesma()
    {
        var pagante = await _cenario.PaganteAsync();

        string codigo;
        using (var pix = await DeveSerAsync(await CenarioCobranca.PedirPixAsync(pagante.Cliente, pagante.Fatura), HttpStatusCode.OK))
        {
            pix.RootElement.GetProperty("faturaId").GetGuid().Should().Be(pagante.Fatura);
            pix.RootElement.GetProperty("valor").GetInt64().Should().Be(pagante.Total);
            pix.RootElement.GetProperty("qrBase64").GetString().Should().NotBeNullOrEmpty();
            pix.RootElement.GetProperty("expiraEm").GetDateTimeOffset().Should().BeAfter(DateTimeOffset.UtcNow);
            codigo = pix.RootElement.GetProperty("codigoPix").GetString()!;
        }

        var pedido = _cenario.Gateway.Pedidos.Single(p => p.FaturaId == pagante.Fatura);
        pedido.Valor.Should().Be(pagante.Total);
        pedido.Documento.Should().Be(CenarioCobranca.CpfTeste);
        pedido.EmailPagador.Should().Be($"{pagante.Admin.Usuario}@exemplo.test");

        using var deNovo = await DeveSerAsync(await CenarioCobranca.PedirPixAsync(pagante.Cliente, pagante.Fatura), HttpStatusCode.OK);
        deNovo.RootElement.GetProperty("codigoPix").GetString().Should().Be(codigo);
        _cenario.Gateway.Pedidos.Count(p => p.FaturaId == pagante.Fatura).Should().Be(1, "a cobrança válida é reaproveitada");
    }

    [Fact]
    public async Task Pix_Expirada_CriaOutra()
    {
        var pagante = await _cenario.PaganteAsync();
        var relogio = _cenario.Gateway.Agora;
        try
        {
            // A cobrança nasce já vencida (relógio do falso no passado).
            _cenario.Gateway.Agora = () => DateTimeOffset.UtcNow.AddDays(-60);
            var primeira = await _cenario.PixAsync(pagante);
            _cenario.Gateway.Agora = relogio;

            var segunda = await _cenario.PixAsync(pagante);

            segunda.Should().NotBe(primeira);
            (await _cenario.SituacaoCobrancaAsync(primeira)).Should().Be("Expirada");
        }
        finally
        {
            _cenario.Gateway.Agora = relogio;
        }
    }

    [Fact]
    public async Task Pix_GatewayIndisponivel503_SemMudarAFatura()
    {
        var pagante = await _cenario.PaganteAsync();
        _cenario.Gateway.Indisponivel = true;
        try
        {
            using var erro = await DeveSerAsync(await CenarioCobranca.PedirPixAsync(pagante.Cliente, pagante.Fatura), HttpStatusCode.ServiceUnavailable);
            erro.RootElement.GetProperty("code").GetString().Should().Be("GATEWAY_INDISPONIVEL");
        }
        finally
        {
            _cenario.Gateway.Indisponivel = false;
        }

        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"CobrancaGateway\" where \"FaturaId\" = '{pagante.Fatura}'")).Should().Be(0L);
        (await _cenario.SituacaoFaturaAsync(pagante.Fatura)).Should().Be("Aberta");
    }

    [Fact]
    public async Task Pix_FaturaFinal409_LicencaCancelada422()
    {
        var paga = await _cenario.PaganteAsync();
        await factory.ConsultarAsync<int>($"update gestao.\"Fatura\" set \"Situacao\" = 'Paga' where \"Id\" = '{paga.Fatura}' returning 1");
        (await CenarioCobranca.PedirPixAsync(paga.Cliente, paga.Fatura)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var cancelada = await _cenario.PaganteAsync();
        (await _cenario.AcaoLicencaAsync(cancelada.Licenca, "cancelar")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await CenarioCobranca.PedirPixAsync(cancelada.Cliente, cancelada.Fatura)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }
}
