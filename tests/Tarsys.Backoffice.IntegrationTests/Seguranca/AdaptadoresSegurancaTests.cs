using AwesomeAssertions;
using Tarsys.Backoffice.Api.Seguranca;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>T018 (spec 003, research R2, R6, R7): adaptadores de hash de senha, segredos e senhas comuns.</summary>
public sealed class AdaptadoresSegurancaTests
{
    [Fact]
    public void HashSenha_GeraHashQueConfereENaoContemASenha()
    {
        var hash = new HashSenhaIdentity();

        var gerado = hash.Gerar("cavalo bateria");

        gerado.Should().NotContain("cavalo");
        hash.Conferir(gerado, "cavalo bateria").Confere.Should().BeTrue();
        hash.Conferir(gerado, "cavalo bateriA").Confere.Should().BeFalse();
        hash.Gerar("cavalo bateria").Should().NotBe(gerado, "cada hash tem sal próprio");
    }

    [Fact]
    public void Gerador_Codigo6DigitosTokenLinkESenhaProvisoria()
    {
        var gerador = new GeradorSegredo();

        var codigos = Enumerable.Range(0, 200).Select(_ => gerador.Codigo()).ToList();
        codigos.Should().OnlyContain(c => c.Length == 6 && c.All(char.IsAsciiDigit));
        codigos.Distinct().Count().Should().BeGreaterThan(150);

        var token = gerador.TokenLink();
        token.Should().HaveLength(43).And.MatchRegex("^[A-Za-z0-9_-]+$");
        gerador.TokenLink().Should().NotBe(token);

        var provisoria = gerador.SenhaProvisoria();
        provisoria.Should().HaveLength(12).And.MatchRegex("^[a-km-np-z2-9]+$", "sem caracteres ambíguos (l, o, 0, 1)");
    }

    [Theory]
    [InlineData("123456")]
    [InlineData("PASSWORD")]
    [InlineData("Senha123")]
    [InlineData("tarsys123")]
    public void SenhasComuns_ReconheceSemDiferenciarCaixa(string senha) =>
        SenhasComunsEmbutidas.Instancia.Contem(senha).Should().BeTrue();

    [Fact]
    public void SenhasComuns_NaoReconheceSenhaBoaETemAsDezMil()
    {
        SenhasComunsEmbutidas.Instancia.Contem("cavalo bateria grampo").Should().BeFalse();
        SenhasComunsEmbutidas.Instancia.Quantidade.Should().BeGreaterThan(10_000);
    }
}
