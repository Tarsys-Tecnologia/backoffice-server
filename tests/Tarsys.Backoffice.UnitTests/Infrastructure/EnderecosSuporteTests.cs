using AwesomeAssertions;
using Tarsys.Backoffice.Infrastructure.Seguranca;

namespace Tarsys.Backoffice.UnitTests.Infrastructure;

/// <summary>T009 (spec 006, Q5, research R3): rota de entrada de suporte de cada produto, validada na partida.</summary>
public sealed class EnderecosSuporteTests
{
    private static readonly Guid _id = Guid.Parse("0193a200-0000-7000-8000-000000000001");

    [Fact]
    public void UrlEntrada_TrocaOIdNoEndereco()
    {
        var enderecos = new EnderecosSuporte(new Dictionary<string, string> { ["TARSYSBOT"] = "https://bot.tarsys.com.br/suporte?sessao={id}" });

        enderecos.UrlEntrada("TARSYSBOT", _id).Should().Be($"https://bot.tarsys.com.br/suporte?sessao={_id}");
    }

    [Fact]
    public void UrlEntrada_ProdutoSemRota_Nulo() =>
        new EnderecosSuporte(new Dictionary<string, string>()).UrlEntrada("CRM", _id).Should().BeNull();

    [Theory]
    [InlineData("TARSYSBOT", "https://bot.tarsys.com.br/suporte?sessao={id}", false)]
    [InlineData("CRM", "http://localhost:5173/suporte/{id}", true)]
    public void Validar_EnderecoCerto_SemErro(string produto, string url, bool ambienteLocal) =>
        EnderecosSuporte.Validar(new Dictionary<string, string> { [produto] = url }, ambienteLocal).Should().BeEmpty();

    [Theory]
    [InlineData("TARSYSBOT", "https://bot.tarsys.com.br/suporte", false, "{id}")]
    [InlineData("TARSYSBOT", "/suporte?sessao={id}", false, "absoluta")]
    [InlineData("TARSYSBOT", "http://bot.tarsys.com.br/suporte?sessao={id}", false, "https")]
    [InlineData("BACKOFFICE", "https://painel.tarsys.com.br/{id}", false, "CRM ou TARSYSBOT")]
    public void Validar_EnderecoErrado_Explica(string produto, string url, bool ambienteLocal, string trecho) =>
        EnderecosSuporte.Validar(new Dictionary<string, string> { [produto] = url }, ambienteLocal)
            .Should().ContainSingle().Which.Should().Contain(trecho);
}
