using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Planos;

/// <summary>
/// T007 (spec 007, FR-009, SC-004, research R4, Art. VIII): a migração <c>AdicionarPlanos</c> liga as licenças em texto livre
/// a planos legados (todos os módulos, sem limites), desce e sobe de novo, num banco à parte.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class MigracaoPlanosTests(BackofficeFactory factory)
{
    private const string _anterior = "20261203163317_AdicionarModulosProduto";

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

    private static async Task ExecutarAsync(string conexao, string sql) => await LinhasAsync(conexao, sql);

    [Fact]
    public async Task LicencasEmTextoLivre_GanhamPlanoLegado_DesceESobe()
    {
        var nome = $"migracao_007_{Guid.NewGuid():N}"[..30];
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

        // Duas empresas; planos em texto livre como a 002 aceitava (caixa, acento e dígito no começo).
        (string Plano, string Produto)[] licencas =
        [
            ("Trial", "CRM"), ("trial ", "CRM"), ("Plano Básico 2", "CRM"), ("2025", "TARSYSBOT"), ("Trial", "TARSYSBOT"),
        ];
        for (var i = 0; i < licencas.Length; i++)
        {
            var empresa = Guid.CreateVersion7();
            await ExecutarAsync(conexao, $"""
                insert into gestao."Empresa" ("Id", "Codigo", "Nome", "FusoHorario", "Status", "CriadaEm")
                values ('{empresa}', 'MIG{i}', 'Empresa {i}', 'America/Araguaina', 'Ativa', now());
                insert into gestao."Licenca" ("Id", "EmpresaId", "Produto", "Plano", "Status", "ValidaDe", "CriadaEm", "AlteradaEm")
                values ('{Guid.CreateVersion7()}', '{empresa}', '{licencas[i].Produto}', '{licencas[i].Plano}', 'Trial', now(), now(), now());
                """);
        }

        await contexto.Database.MigrateAsync(Ct);

        var planos = await LinhasAsync(conexao,
            """select "Produto", "Codigo", "Situacao", "Limites"::text from gestao."Plano" order by "Produto", "Codigo" """);
        planos.Select(p => $"{p[0]} {p[1]} {p[2]} {p[3]}").Should().Equal(
            "CRM PLANO_BASICO_2 Ativo {}", "CRM TRIAL Ativo {}", "TARSYSBOT P_2025 Ativo {}", "TARSYSBOT TRIAL Ativo {}");
        var nomes = await LinhasAsync(conexao, """select "Nome" from gestao."Plano" where "Codigo" = 'PLANO_BASICO_2' """);
        nomes.Single()[0].Should().Be("Plano Básico 2", "o nome guarda o texto original");

        var modulos = await LinhasAsync(conexao, """
            select p."Produto", count(*) from gestao."PlanoModulo" pm join gestao."Plano" p on p."Id" = pm."PlanoId"
            group by p."Id", p."Produto" order by 1
            """);
        modulos.Select(m => $"{m[0]} {m[1]}").Should().Equal("CRM 5", "CRM 5", "TARSYSBOT 5", "TARSYSBOT 5");

        var ligadas = await LinhasAsync(conexao, """
            select l."Plano", p."Codigo", l."LimitesSobrescritos"::text from gestao."Licenca" l
            left join gestao."Plano" p on p."Id" = l."PlanoId"
            join gestao."Empresa" e on e."Id" = l."EmpresaId" order by e."Codigo"
            """);
        ligadas.Select(l => $"{l[0]}={l[1]} {l[2]}").Should().Equal(
            "TRIAL=TRIAL {}", "TRIAL=TRIAL {}", "PLANO_BASICO_2=PLANO_BASICO_2 {}", "P_2025=P_2025 {}", "TRIAL=TRIAL {}");

        await contexto.GetService<IMigrator>().MigrateAsync(_anterior, Ct);
        (await LinhasAsync(conexao, """select to_regclass('gestao."Plano"') is null and to_regclass('gestao."ModuloEmpresa"') is null""")).Single()[0]
            .Should().Be(true, "o Down tira as tabelas");
        (await LinhasAsync(conexao, """
            select count(*) from information_schema.columns where table_schema = 'gestao' and table_name = 'Licenca'
            and column_name in ('PlanoId', 'LimitesSobrescritos')
            """)).Single()[0].Should().Be(0L, "o Down tira as colunas");
        (await LinhasAsync(conexao, """select l."Plano" from gestao."Licenca" l join gestao."Empresa" e on e."Id" = l."EmpresaId" order by e."Codigo" """)).Select(l => l[0])
            .Should().Equal("TRIAL", "TRIAL", "PLANO_BASICO_2", "P_2025", "TRIAL");

        await contexto.Database.MigrateAsync(Ct);
        (await LinhasAsync(conexao, """select count(*) from gestao."Licenca" where "PlanoId" is null""")).Single()[0]
            .Should().Be(0L, "sobe de novo e liga as licenças outra vez");
    }
}
