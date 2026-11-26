using AwesomeAssertions;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

[Collection(ColecaoBackoffice.Nome)]
public sealed class InicializacaoTests(BackofficeFactory factory)
{
    [Theory]
    [InlineData("comum")]
    [InlineData("gestao")]
    [InlineData("identidade")]
    public async Task Inicializacao_AplicaAsMigracoesDeCadaContextoNoProprioSchema(string esquema)
    {
        var historico = await factory.ConsultarAsync<long>(
            $"select count(*) from information_schema.tables where table_schema = '{esquema}' and table_name = '__EFMigrationsHistory'");

        historico.Should().Be(1);
    }

    [Fact]
    public async Task Inicializacao_CriaAuditoriaEOutboxSoNoSchemaComum()
    {
        var tabelas = await factory.ConsultarAsync<long>(
            "select count(*) from information_schema.tables where table_name in ('Auditoria','OutboxMensagem') and table_schema = 'comum'");
        var foraDoComum = await factory.ConsultarAsync<long>(
            "select count(*) from information_schema.tables where table_name in ('Auditoria','OutboxMensagem') and table_schema <> 'comum'");

        tabelas.Should().Be(2);
        foraDoComum.Should().Be(0);
    }
}
