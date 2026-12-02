using System.Security.Cryptography.X509Certificates;
using AwesomeAssertions;
using Npgsql;
using Tarsys.Backoffice.Api.Comandos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>T048 (spec 003, FR-031, research R9): comandos de linha criar-staff e gerar-certificado.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ComandosTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CriarStaff_BancoSemStaff_CriaPendenteComConvite_ESegundaVezRecusa()
    {
        // Banco próprio: os outros testes criam staff no banco compartilhado.
        var banco = $"comando_{Guid.NewGuid():N}";
        await using (var conexao = new NpgsqlConnection(factory.ConnectionString))
        {
            await conexao.OpenAsync(Ct);
            await using var criar = new NpgsqlCommand($"create database {banco}", conexao);
            await criar.ExecuteNonQueryAsync(Ct);
        }

        var cs = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = banco }.ConnectionString;
        await using var isolado = factory.WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Backoffice", cs));
        _ = isolado.Server;
        var usuario = $"stf{Guid.NewGuid():N}"[..12];
        using var saida = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(isolado.Services, ["criar-staff", "--nome", "Lucas", "--usuario", usuario, "--email", $"{usuario}@exemplo.test"], saida, Ct);

        codigo.Should().Be(0, saida.ToString());
        await using (var conexao = new NpgsqlConnection(cs))
        {
            await conexao.OpenAsync(Ct);
            await using var consulta = new NpgsqlCommand($"select \"Situacao\" || '/' || \"Cargo\" from identidade.\"Acesso\" where \"Usuario\" = '{usuario}'", conexao);
            (await consulta.ExecuteScalarAsync(Ct)).Should().Be("Pendente/StaffTarsys");
            await using var ativar = new NpgsqlCommand($"update identidade.\"Acesso\" set \"Situacao\" = 'Ativo' where \"Usuario\" = '{usuario}'", conexao);
            await ativar.ExecuteNonQueryAsync(Ct);
        }

        (await factory.Mailpit.AguardarMensagemParaAsync($"{usuario}@exemplo.test", "Seu acesso Tarsys: defina sua senha", TimeSpan.FromSeconds(15), Ct))
            .Should().NotBeNull("o convite sai pela fila quando a API roda");
        using var segunda = new StringWriter();
        (await Comandos.ExecutarAsync(isolado.Services, ["criar-staff", "--nome", "Outro", "--usuario", "outro", "--email", "outro@exemplo.test"], segunda, Ct))
            .Should().NotBe(0);
        segunda.ToString().Should().Contain("staff ativo");
    }

    [Fact]
    public async Task CriarStaff_ArgumentosFaltando_CodigoDeErroComAjuda()
    {
        using var saida = new StringWriter();

        (await Comandos.ExecutarAsync(factory.Services, ["criar-staff", "--nome", "X"], saida, Ct)).Should().NotBe(0);
        saida.ToString().Should().Contain("--usuario");
    }

    [Fact]
    public async Task GerarCertificado_PfxEmBase64ComSenhaEChavePrivada()
    {
        using var saida = new StringWriter();

        (await Comandos.ExecutarAsync(factory.Services, ["gerar-certificado", "--nome", "assinatura"], saida, Ct)).Should().Be(0);

        var linhas = saida.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToList();
        var pfx = linhas.Single(l => l.StartsWith("Pfx=", StringComparison.Ordinal))[4..];
        var senha = linhas.Single(l => l.StartsWith("Senha=", StringComparison.Ordinal))[6..];
        using var certificado = X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(pfx), senha);
        certificado.HasPrivateKey.Should().BeTrue();
        certificado.NotAfter.Should().BeAfter(DateTime.UtcNow.AddYears(1));
    }
}
