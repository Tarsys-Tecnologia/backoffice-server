using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>
/// T009 (spec 008, research R16, R17, Art. VIII): a migração <c>AdicionarCobranca</c> é aditiva, grava o seed
/// <c>cobranca.*</c>, marca as licenças já suspensas com motivo <c>Staff</c>, não cria fatura nem ciclo, desce e sobe de
/// novo, num banco à parte.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class MigracaoCobrancaTests(BackofficeFactory factory)
{
    private const string _anterior = "20261207155408_AdicionarPlanos";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<List<object?[]>> LinhasAsync(string conexao, string sql)
    {
        await using var banco = new NpgsqlConnection(conexao);
        await banco.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand(sql, banco);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var linhas = new List<object?[]>();
        while (await leitor.ReadAsync(Ct))
        {
            var valores = new object?[leitor.FieldCount];
            for (var i = 0; i < leitor.FieldCount; i++)
            {
                valores[i] = leitor.IsDBNull(i) ? null : leitor.GetValue(i);
            }

            linhas.Add(valores);
        }

        return linhas;
    }

    private static async Task<object?> EscalarAsync(string conexao, string sql) => (await LinhasAsync(conexao, sql)).Single()[0];

    [Fact]
    public async Task Aditiva_SeedEMotivoDasSuspensas_DesceESobe()
    {
        var nome = $"migracao_008_{Guid.NewGuid():N}"[..30];
        await using (var admin = new NpgsqlConnection(factory.ConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var criar = new NpgsqlCommand($"create database {nome}", admin);
            await criar.ExecuteNonQueryAsync(Ct);
        }

        var conexao = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = nome }.ConnectionString;
        var opcoes = new DbContextOptionsBuilder<GestaoDbContext>()
            .UseNpgsql(conexao, n => n.MigrationsHistoryTable("__EFMigrationsHistory", Esquemas.Gestao))
            .Options;
        await using var contexto = new GestaoDbContext(opcoes);
        await contexto.GetService<IMigrator>().MigrateAsync(_anterior, Ct);

        var plano = Guid.CreateVersion7();
        await LinhasAsync(conexao, $"""
            insert into gestao."Plano" ("Id", "Produto", "Codigo", "Nome", "Situacao", "Limites", "CriadoEm", "AlteradoEm")
            values ('{plano}', 'TARSYSBOT', 'LEGADO', 'Legado', 'Ativo', '{"{}"}'::jsonb, now(), now());
            """);
        foreach (var (codigo, status) in new[] { ("MIG_SUSP", "Suspensa"), ("MIG_ATIVA", "Ativa") })
        {
            var empresa = Guid.CreateVersion7();
            await LinhasAsync(conexao, $"""
                insert into gestao."Empresa" ("Id", "Codigo", "Nome", "FusoHorario", "Status", "CriadaEm")
                values ('{empresa}', '{codigo}', 'Empresa {codigo}', 'America/Sao_Paulo', 'Ativa', now());
                insert into gestao."Licenca" ("Id", "EmpresaId", "Produto", "Plano", "PlanoId", "Status", "ValidaDe", "CriadaEm", "AlteradaEm")
                values ('{Guid.CreateVersion7()}', '{empresa}', 'TARSYSBOT', 'LEGADO', '{plano}', '{status}', now(), now(), now());
                """);
        }

        await contexto.Database.MigrateAsync(Ct);

        (await EscalarAsync(conexao, """
            select count(*) from information_schema.columns where table_schema = 'gestao' and
            ((table_name = 'Licenca' and column_name in ('DiaVencimento', 'ProximoVencimento', 'Isenta', 'IsentaAte', 'MotivoIsencao', 'MotivoSuspensao'))
             or (table_name = 'Plano' and column_name = 'PrecoMensal'))
            """)).Should().Be(7L);
        foreach (var tabela in new[] { "PrecoExtra", "Fatura", "ItemFatura", "CobrancaGateway", "PagamentoFatura" })
        {
            (await EscalarAsync(conexao, $"""select to_regclass('gestao."{tabela}"') is not null""")).Should().Be(true, tabela);
        }

        var parametros = await LinhasAsync(conexao, """
            select "Chave", "ValorPadrao"::text, "Modulo" from gestao."ParametroDefinicao" where "Chave" like 'cobranca.%' order by "Chave"
            """);
        parametros.Select(p => $"{p[0]}={p[1]} {p[2]}").Should().Equal(
            "cobranca.antecedenciaDias=5 BACKOFFICE.COBRANCA",
            "cobranca.diasPrimeiroVencimento=3 BACKOFFICE.COBRANCA",
            "cobranca.lembreteDias=3 BACKOFFICE.COBRANCA",
            "cobranca.toleranciaDias=7 BACKOFFICE.COBRANCA");

        var licencas = await LinhasAsync(conexao, """
            select e."Codigo", l."MotivoSuspensao", l."DiaVencimento", l."ProximoVencimento", l."Isenta"
            from gestao."Licenca" l join gestao."Empresa" e on e."Id" = l."EmpresaId" order by e."Codigo"
            """);
        licencas.Select(l => $"{l[0]} {l[1] ?? "-"} {l[2] ?? "-"} {l[3] ?? "-"} {l[4]}").Should().Equal(
            "MIG_ATIVA - - - False", "MIG_SUSP Staff - - False");
        (await EscalarAsync(conexao, """select count(*) from gestao."Fatura" """)).Should().Be(0L, "a migração não cobra ninguém (R17)");
        (await EscalarAsync(conexao, """select "PrecoMensal" is null from gestao."Plano" """)).Should().Be(true);

        await contexto.GetService<IMigrator>().MigrateAsync(_anterior, Ct);
        (await EscalarAsync(conexao, """select to_regclass('gestao."Fatura"') is null and to_regclass('gestao."PrecoExtra"') is null""")).Should()
            .Be(true, "o Down tira as tabelas");
        (await EscalarAsync(conexao, """
            select count(*) from information_schema.columns where table_schema = 'gestao' and table_name in ('Licenca', 'Plano')
            and column_name in ('DiaVencimento', 'MotivoSuspensao', 'PrecoMensal')
            """)).Should().Be(0L, "o Down tira as colunas");
        (await EscalarAsync(conexao, """select count(*) from gestao."ParametroDefinicao" where "Chave" like 'cobranca.%' """)).Should().Be(0L);
        (await EscalarAsync(conexao, """select count(*) from gestao."Licenca" """)).Should().Be(2L, "as licenças continuam");

        await contexto.Database.MigrateAsync(Ct);
        (await EscalarAsync(conexao, """select count(*) from gestao."Licenca" where "MotivoSuspensao" = 'Staff'""")).Should()
            .Be(1L, "sobe de novo e marca a suspensa outra vez");
    }
}
