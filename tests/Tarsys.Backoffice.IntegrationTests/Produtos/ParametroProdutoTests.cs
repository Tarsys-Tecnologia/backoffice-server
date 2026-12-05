using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;
using Tarsys.Backoffice.Domain.Gestao.Parametros;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>
/// T027 (spec 004, US4, research R12): valor de parâmetro de módulo de produto avisa o produto (se licenciado); parâmetro
/// <c>auth.*</c> não avisa ninguém. Não há definição de produto no seed: a do teste é criada aqui.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ParametroProdutoTests(BackofficeFactory factory)
{
    private readonly Identidades _identidades = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<long> EventosAsync(Guid empresaId, string destino) =>
        factory.ConsultarAsync<long>(
            $"select count(*) from comum.\"OutboxMensagem\" where \"EventType\" = 'ConfiguracaoTenantAlterada' and \"EmpresaId\" = '{empresaId}' and \"Destino\" = '{destino}'");

    private async Task<string> DefinicaoAsync(string modulo)
    {
        var chave = $"{modulo.ToLowerInvariant()}.t{Guid.NewGuid():N}"[..30];
        await using var escopo = factory.Services.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<GestaoDbContext>();
        contexto.Add(ParametroDefinicao.Criar(Guid.CreateVersion7(), chave, TipoParametro.Int, "5", modulo,
            [EscopoParametro.Sistema, EscopoParametro.Empresa], "Parâmetro de teste", 0, 100, somenteStaff: false));
        await contexto.SaveChangesAsync(Ct);
        return chave;
    }

    private async Task DefinirAsync(string chave, Guid empresaId, string valor)
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var resultado = await escopo.ServiceProvider.GetRequiredService<IDispatcher>()
            .Send(new DefinirValorParametroCommand(chave, empresaId, valor), Ct);
        resultado.IsSuccess.Should().BeTrue(resultado.Error?.Message);
    }

    [Fact]
    public async Task ParametroDoCrm_EventoSoParaOCrm_NaCriacaoENaAlteracao()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var chave = await DefinicaoAsync("CRM.FUNIL");

        await DefinirAsync(chave, empresa.Id, "7");
        (await EventosAsync(empresa.Id, "CRM")).Should().Be(1);
        await DefinirAsync(chave, empresa.Id, "8");

        (await EventosAsync(empresa.Id, "CRM")).Should().Be(2);
        (await EventosAsync(empresa.Id, "TARSYSBOT")).Should().Be(0);
    }

    [Fact]
    public async Task ParametroDoBot_EventoParaOBot()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");
        var chave = await DefinicaoAsync("BOT.ATENDIMENTO");

        await DefinirAsync(chave, empresa.Id, "3");

        (await EventosAsync(empresa.Id, "TARSYSBOT")).Should().Be(1);
        (await EventosAsync(empresa.Id, "CRM")).Should().Be(0);
    }

    [Fact]
    public async Task ParametroDeProdutoSemLicenca_NenhumEvento()
    {
        var empresa = await _identidades.EmpresaAsync("TARSYSBOT");
        var chave = await DefinicaoAsync("CRM.FUNIL");

        await DefinirAsync(chave, empresa.Id, "7");

        (await EventosAsync(empresa.Id, "CRM")).Should().Be(0);
        (await EventosAsync(empresa.Id, "TARSYSBOT")).Should().Be(0);
    }

    [Fact]
    public async Task ParametroAuth_NenhumEvento()
    {
        var empresa = await _identidades.EmpresaAsync("CRM", "TARSYSBOT");

        await DefinirAsync("auth.bloqueio.tentativas", empresa.Id, "7");

        (await EventosAsync(empresa.Id, "CRM")).Should().Be(0);
        (await EventosAsync(empresa.Id, "TARSYSBOT")).Should().Be(0);
    }
}
