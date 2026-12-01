using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.UnitTests.Domain;

/// <summary>Regras de ParametroDefinicao e ParametroValor (data-model.md, FR-017, FR-019).</summary>
public sealed class ParametrosTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static ParametroDefinicao Ocioso() => ParametroDefinicao.Criar(
        Guid.NewGuid(), "auth.sessao.privilegiada.ociosoMinutos", TipoParametro.Int, "30", "BACKOFFICE.AUTH",
        [EscopoParametro.Sistema, EscopoParametro.Empresa], "Ocioso da sessão privilegiada", 5, 60, somenteStaff: true);

    [Theory]
    [InlineData("5")]
    [InlineData("30")]
    [InlineData("60")]
    public void ValidarValor_IntDentroDaFaixa_Sucesso(string valor) =>
        Ocioso().ValidarValor(valor).Should().BeNull();

    [Theory]
    [InlineData("4")]
    [InlineData("61")]
    public void ValidarValor_IntForaDaFaixa_ParametroForaDaFaixa(string valor) =>
        Ocioso().ValidarValor(valor)!.Code.Should().Be(Error.Codigos.ParametroForaDaFaixa);

    [Theory]
    [InlineData("\"trinta\"")]
    [InlineData("30.5")]
    [InlineData("true")]
    [InlineData("isto não é json")]
    public void ValidarValor_TipoErrado_Validacao(string valor) =>
        Ocioso().ValidarValor(valor)!.Code.Should().Be(Error.Codigos.Validacao);

    [Fact]
    public void Criar_ValorPadraoForaDaFaixa_LancaExcecao()
    {
        var criar = () => ParametroDefinicao.Criar(Guid.NewGuid(), "auth.x.y", TipoParametro.Int, "100", "BACKOFFICE.AUTH",
            [EscopoParametro.Sistema], "x", 1, 10, somenteStaff: true);

        criar.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ParametroValor_Criar_EscopoNaoPermitido_RegraNegocio()
    {
        var definicao = Ocioso();

        var resultado = ParametroValor.Criar(definicao, EscopoParametro.Unidade, Guid.NewGuid(), "30", _agora);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public void ParametroValor_Criar_ValorValido_GuardaValorEscopoEData()
    {
        var definicao = Ocioso();
        var empresa = Guid.NewGuid();

        var resultado = ParametroValor.Criar(definicao, EscopoParametro.Empresa, empresa, "45", _agora);

        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.DefinicaoId.Should().Be(definicao.Id);
        resultado.Value.EscopoId.Should().Be(empresa);
        resultado.Value.Valor.Should().Be("45");
        resultado.Value.AlteradoEm.Should().Be(_agora);
    }

    [Fact]
    public void ParametroValor_Alterar_ForaDaFaixa_NaoMudaOValor()
    {
        var definicao = Ocioso();
        var valor = ParametroValor.Criar(definicao, EscopoParametro.Empresa, Guid.NewGuid(), "45", _agora).Value;

        var erro = valor.Alterar(definicao, "90", _agora.AddHours(1));

        erro!.Code.Should().Be(Error.Codigos.ParametroForaDaFaixa);
        valor.Valor.Should().Be("45");
    }

    [Fact]
    public void Bool_AceitaSoTrueOuFalse()
    {
        var definicao = ParametroDefinicao.Criar(Guid.NewGuid(), "auth.flag.teste", TipoParametro.Bool, "false", "BACKOFFICE.AUTH",
            [EscopoParametro.Sistema, EscopoParametro.Empresa], "x", null, null, somenteStaff: true);

        definicao.ValidarValor("true").Should().BeNull();
        definicao.ValidarValor("1")!.Code.Should().Be(Error.Codigos.Validacao);
    }
}
