using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T005 (spec 008, research R4, FR-007, FR-011): agregado Fatura.</summary>
public sealed class FaturaTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly _hoje = new(2026, 12, 10);
    private const string _provedor = "MercadoPago";

    internal static Fatura Nova(long plano = 14990, long extra = 5990)
    {
        ItemMensalidade[] itens =
        [
            new(TipoItemFatura.Plano, "Plano BOT_INICIAL", 1, plano),
            new(TipoItemFatura.Extra, "Limite extra MaxInstancias", 1, extra),
        ];
        return Fatura.Criar(Guid.CreateVersion7(), Guid.CreateVersion7(), "TARSYSBOT", _hoje, new DateOnly(2027, 1, 9),
            _hoje.AddDays(3), itens, _agora).Value;
    }

    [Fact]
    public void Criar_TotalESomaDosItensEOrdem()
    {
        var fatura = Nova();

        fatura.Total.Should().Be(20980);
        fatura.Situacao.Should().Be(SituacaoFatura.Aberta);
        fatura.Vencimento.Should().Be(new DateOnly(2026, 12, 13));
        fatura.VencimentoOriginal.Should().Be(fatura.Vencimento);
        fatura.Itens.Select(i => i.Ordem).Should().Equal(1, 2);
        fatura.Itens[1].Total.Should().Be(5990);
    }

    [Fact]
    public void Criar_TotalZero_RegraNegocio()
    {
        var resultado = Fatura.Criar(Guid.CreateVersion7(), Guid.CreateVersion7(), "CRM", _hoje, _hoje.AddDays(30), _hoje,
            [new ItemMensalidade(TipoItemFatura.Plano, "Plano GRATIS", 1, 0)], _agora);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public void MarcarVencida_SoDepoisDoVencimento()
    {
        var fatura = Nova();

        fatura.MarcarVencida(new DateOnly(2026, 12, 13)).Should().BeFalse();
        fatura.MarcarVencida(new DateOnly(2026, 12, 14)).Should().BeTrue();
        fatura.Situacao.Should().Be(SituacaoFatura.Vencida);
        fatura.MarcarVencida(new DateOnly(2026, 12, 15)).Should().BeFalse();
    }

    [Fact]
    public void Prorrogar_DataFutura_VoltaAAberta()
    {
        var fatura = Nova();
        fatura.MarcarVencida(new DateOnly(2026, 12, 14));

        fatura.Prorrogar(new DateOnly(2026, 12, 20), "Combinado com o cliente", new DateOnly(2026, 12, 14), _agora).IsSuccess.Should().BeTrue();

        fatura.Situacao.Should().Be(SituacaoFatura.Aberta);
        fatura.Vencimento.Should().Be(new DateOnly(2026, 12, 20));
        fatura.VencimentoOriginal.Should().Be(new DateOnly(2026, 12, 13));
        fatura.MotivoProrrogacao.Should().Be("Combinado com o cliente");
    }

    [Fact]
    public void Prorrogar_DataDeHojeOuPassada_Validacao() =>
        Nova().Prorrogar(_hoje, "Combinado", _hoje, _agora).Error!.Campos.Should().ContainKey("vencimento");

    [Fact]
    public void Prorrogar_MotivoCurto_Validacao() =>
        Nova().Prorrogar(_hoje.AddDays(5), "x", _hoje, _agora).Error!.Campos.Should().ContainKey("motivo");

    [Fact]
    public void AcoesEmFaturaFinal_Conflito()
    {
        var cancelada = Nova();
        cancelada.Cancelar("Cobrança indevida", _agora).IsSuccess.Should().BeTrue();

        cancelada.Situacao.Should().Be(SituacaoFatura.Cancelada);
        cancelada.CanceladaEm.Should().Be(_agora);
        cancelada.Cancelar("De novo", _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
        cancelada.Prorrogar(_hoje.AddDays(5), "Combinado", _hoje, _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
        cancelada.BaixarManual(_agora, "Pago em dinheiro", null, _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
        cancelada.PodeCobrar().Should().NotBeNull();
    }

    [Fact]
    public void Cobranca_UmaPendenteNaoExpiradaPorVez()
    {
        var fatura = Nova();

        var primeira = fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD1", "pix-1", null, _agora.AddDays(1), _agora);

        primeira.IsSuccess.Should().BeTrue();
        fatura.CobrancaVigente(_agora).Should().BeSameAs(primeira.Value);
        fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD2", "pix-2", null, _agora.AddDays(1), _agora).Error!.Code
            .Should().Be(Error.Codigos.Conflito);
    }

    [Fact]
    public void Cobranca_ExpiradaDaLugarAOutra()
    {
        var fatura = Nova();
        fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD1", "pix-1", null, _agora.AddHours(1), _agora);
        var depois = _agora.AddHours(2);

        fatura.CobrancaVigente(depois).Should().BeNull();
        fatura.ExpirarCobrancas(depois);

        fatura.Cobrancas.Single().Situacao.Should().Be(SituacaoCobranca.Expirada);
        fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD2", "pix-2", null, depois.AddDays(1), depois).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void RegistrarPagamento_ValorIgual_PagaEBaixaACobranca()
    {
        var fatura = Nova();
        fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD1", "pix-1", null, _agora.AddDays(1), _agora);

        var resultado = fatura.RegistrarPagamentoGateway(_provedor, "ORD1", 20980, _agora.AddMinutes(5), _agora.AddMinutes(6));

        resultado.Should().Be(ResultadoPagamento.Pago);
        fatura.Situacao.Should().Be(SituacaoFatura.Paga);
        fatura.PagaEm.Should().Be(_agora.AddMinutes(5));
        fatura.Cobrancas.Single().Situacao.Should().Be(SituacaoCobranca.Paga);
        fatura.Pagamentos.Should().ContainSingle(p => p.Forma == FormaPagamento.Gateway && p.IdExterno == "ORD1" && p.Valor == 20980);
    }

    [Fact]
    public void RegistrarPagamento_Repetido_NaoMudaNada()
    {
        var fatura = Nova();
        fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD1", "pix-1", null, _agora.AddDays(1), _agora);
        fatura.RegistrarPagamentoGateway(_provedor, "ORD1", 20980, _agora, _agora);

        fatura.RegistrarPagamentoGateway(_provedor, "ORD1", 20980, _agora, _agora).Should().Be(ResultadoPagamento.JaRegistrado);

        fatura.Pagamentos.Should().ContainSingle();
    }

    [Fact]
    public void RegistrarPagamento_ValorDiferente_ConferirSemBaixa()
    {
        var fatura = Nova();
        fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD1", "pix-1", null, _agora.AddDays(1), _agora);

        fatura.RegistrarPagamentoGateway(_provedor, "ORD1", 100, _agora, _agora).Should().Be(ResultadoPagamento.Conferencia);

        fatura.Situacao.Should().Be(SituacaoFatura.Aberta);
        fatura.Conferir.Should().BeTrue();
        fatura.MotivoConferencia.Should().Contain("1,00").And.Contain("209,80");
        fatura.Pagamentos.Should().BeEmpty();
    }

    [Fact]
    public void RegistrarPagamento_EmFaturaCancelada_Conferir()
    {
        var fatura = Nova();
        fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD1", "pix-1", null, _agora.AddDays(1), _agora);
        fatura.Cancelar("Cobrança indevida", _agora);

        fatura.RegistrarPagamentoGateway(_provedor, "ORD1", 20980, _agora, _agora).Should().Be(ResultadoPagamento.Conferencia);

        fatura.Situacao.Should().Be(SituacaoFatura.Cancelada);
        fatura.Conferir.Should().BeTrue();
    }

    [Fact]
    public void BaixarManual_PagaECancelaCobrancaPendente()
    {
        var fatura = Nova();
        fatura.AdicionarCobranca(Guid.CreateVersion7(), _provedor, "ORD1", "pix-1", null, _agora.AddDays(1), _agora);
        var staff = Guid.CreateVersion7();

        var canceladas = fatura.BaixarManual(_agora.AddHours(-1), "Transferência recebida", staff, _agora);

        canceladas.Value.Should().Equal("ORD1");
        fatura.Situacao.Should().Be(SituacaoFatura.Paga);
        fatura.Cobrancas.Single().Situacao.Should().Be(SituacaoCobranca.Cancelada);
        fatura.Pagamentos.Should().ContainSingle(p => p.Forma == FormaPagamento.Manual && p.RegistradoPor == staff && p.Valor == fatura.Total);
    }

    [Fact]
    public void BaixarManual_SemObservacao_Validacao() =>
        Nova().BaixarManual(_agora, " ", null, _agora).Error!.Campos.Should().ContainKey("observacao");

    [Fact]
    public void Lembretes_CadaUmUmaVez()
    {
        var fatura = Nova();

        fatura.MarcarLembrete(Lembrete.Vencida).Should().BeTrue();
        fatura.MarcarLembrete(Lembrete.Vencida).Should().BeFalse();
        fatura.MarcarLembrete(Lembrete.Dias).Should().BeTrue();
        fatura.LembretesEnviados.Should().Be(3);
    }
}
