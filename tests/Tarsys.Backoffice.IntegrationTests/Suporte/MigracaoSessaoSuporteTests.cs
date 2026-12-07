using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Identidade;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Suporte;

/// <summary>
/// T008 (spec 006, data-model, Art. VIII): a migração <c>AdicionarSessaoSuporte</c> sobe e desce num banco à parte (o banco
/// dos outros testes não é revertido).
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class MigracaoSessaoSuporteTests(BackofficeFactory factory)
{
    private const string _anterior = "20261202105022_AdicionarIdentidade";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<bool> ExisteAsync(string conexao, string sql)
    {
        await using var banco = new NpgsqlConnection(conexao);
        await banco.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand(sql, banco);
        return (bool)(await comando.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task SobeEDesce()
    {
        var nome = $"migracao_006_{Guid.NewGuid():N}"[..30];
        await using (var admin = new NpgsqlConnection(factory.ConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var criar = new NpgsqlCommand($"create database {nome}", admin);
            await criar.ExecuteNonQueryAsync(Ct);
        }

        var conexao = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = nome }.ConnectionString;
        var opcoes = new DbContextOptionsBuilder<IdentidadeDbContext>()
            .UseNpgsql(conexao, n => n.MigrationsHistoryTable("__EFMigrationsHistory", Esquemas.Identidade))
            .Options;
        const string tabela = "select to_regclass('identidade.\"SessaoSuporte\"') is not null";
        const string coluna = "select exists (select 1 from information_schema.columns where table_schema = 'identidade' " +
                              "and table_name = 'RegistroAutenticacao' and column_name = 'SessaoSuporteId')";

        await using var contexto = new IdentidadeDbContext(opcoes);
        await contexto.Database.MigrateAsync(Ct);
        (await ExisteAsync(conexao, tabela)).Should().BeTrue();
        (await ExisteAsync(conexao, coluna)).Should().BeTrue();

        await contexto.GetService<IMigrator>().MigrateAsync(_anterior, Ct);
        (await ExisteAsync(conexao, tabela)).Should().BeFalse("o Down tira a tabela");
        (await ExisteAsync(conexao, coluna)).Should().BeFalse("o Down tira a coluna");

        await contexto.Database.MigrateAsync(Ct);
        (await ExisteAsync(conexao, tabela)).Should().BeTrue("sobe de novo depois de descer");
    }
}
