using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Pipeline;

/// <summary>
/// T006 (spec 004, research R10): registro explícito na auditoria para o que não muda entidade auditada (reenvio da
/// outbox, reprovisionamento). Grava na transação do caso de uso: sem confirmar, não fica nada.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class AuditoriaExplicitaTests(BackofficeFactory factory)
{
    [Fact]
    public async Task Registrar_ComTransacaoConfirmada_GravaComEntidadeAcaoEDetalhe()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid().ToString();
        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>();
            await unidade.IniciarAsync(ct);
            escopo.ServiceProvider.GetRequiredService<IAuditoria>().Registrar("Outbox", id, "Reenviar", new { quantidade = 3 });
            (await unidade.ConfirmarAsync(ct)).Should().BeNull();
        }

        var linha = await factory.ConsultarAsync<string>(
            $"select \"Entidade\" || '|' || \"Acao\" || '|' || \"UsuarioNome\" || '|' || \"Depois\" from comum.\"Auditoria\" where \"EntidadeId\" = '{id}'");
        var partes = linha.Split('|');
        partes[..3].Should().Equal("Outbox", "Reenviar", "sistema");
        JsonDocument.Parse(partes[3]).RootElement.GetProperty("quantidade").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task Registrar_TransacaoDesfeita_NaoGravaNada()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid().ToString();
        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>();
            await unidade.IniciarAsync(ct);
            escopo.ServiceProvider.GetRequiredService<IAuditoria>().Registrar("Outbox", id, "Reenviar", null);
            await unidade.DesfazerAsync(ct);
        }

        (await factory.ConsultarAsync<long>($"select count(*) from comum.\"Auditoria\" where \"EntidadeId\" = '{id}'")).Should().Be(0);
    }

    [Fact]
    public async Task Registrar_ComEmpresaInformada_GravaAEmpresaAfetada()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid().ToString();
        var afetada = Guid.NewGuid();
        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>();
            await unidade.IniciarAsync(ct);
            escopo.ServiceProvider.GetRequiredService<IAuditoria>().Registrar("Gestao.Licenca", id, "Reprovisionar", null, afetada);
            (await unidade.ConfirmarAsync(ct)).Should().BeNull();
        }

        (await factory.ConsultarAsync<string>($"select \"EmpresaId\"::text from comum.\"Auditoria\" where \"EntidadeId\" = '{id}'"))
            .Should().Be(afetada.ToString());
    }
}
