using System.Net;
using AwesomeAssertions;
using Tarsys.Backoffice.Infrastructure.Outbox;

namespace Tarsys.Backoffice.UnitTests.Infrastructure;

/// <summary>FR-011: retentativa do transporte do CRM (1 min, 5 min, 15 min, 1 h, 6 h; 4xx exceto 408/429 → Falhou).</summary>
public sealed class PoliticaRetentativaTests
{
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Accepted)]
    [InlineData(HttpStatusCode.NoContent)]
    public void Classificar_2xx_Entregue(HttpStatusCode status) =>
        PoliticaRetentativa.Classificar(status).Should().Be(DesfechoEntrega.Entregue);

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public void Classificar_4xxDefinitivo_FalhaSemRepetir(HttpStatusCode status) =>
        PoliticaRetentativa.Classificar(status).Should().Be(DesfechoEntrega.Falhou);

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(null)] // timeout de 10 s ou erro de rede
    public void Classificar_TemporarioOuSemResposta_Repetir(HttpStatusCode? status) =>
        PoliticaRetentativa.Classificar(status).Should().Be(DesfechoEntrega.Repetir);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 15)]
    [InlineData(4, 60)]
    [InlineData(5, 360)]
    public void ProximaTentativa_DepoisDaFalhaN_UsaOAtrasoDaTabela(int falhas, int minutos) =>
        PoliticaRetentativa.Atraso(falhas).Should().Be(TimeSpan.FromMinutes(minutos));

    [Fact]
    public void EsgotouTentativas_DepoisDaUltimaRetentativa_VerdadeiroSoNaSextaFalha()
    {
        PoliticaRetentativa.Esgotou(5).Should().BeFalse("a 5ª falha ainda agenda a retentativa de 6 h");
        PoliticaRetentativa.Esgotou(6).Should().BeTrue();
    }
}
