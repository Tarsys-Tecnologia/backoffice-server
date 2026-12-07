using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Parametros;

/// <summary>US3: catálogo auth.* em seed e leitura Empresa → Sistema (cenários US3-1 a US3-5, SC-003).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ParametrosTests(BackofficeFactory factory)
{
    public static TheoryData<string, int, int, int> Seed => new()
    {
        { "auth.tokenAcesso.minutos", 10, 5, 15 },
        { "auth.sessao.colaborador.maximoHoras", 12, 1, 16 },
        { "auth.sessao.colaborador.ociosoMinutos", 120, 5, 240 },
        { "auth.sessao.privilegiada.maximoHoras", 12, 1, 12 },
        { "auth.sessao.privilegiada.ociosoMinutos", 30, 5, 60 },
        { "auth.codigoEmail.validadeMinutos", 10, 5, 15 },
        { "auth.bloqueio.tentativas", 5, 3, 10 },
        { "auth.bloqueio.minutos", 15, 5, 60 },
        { "auth.senhaProvisoria.validadeHoras", 72, 1, 168 },
        { "auth.convite.validadeHoras", 72, 1, 168 },
        { "auth.senha.tamanhoMinimo", 8, 8, 64 },
        { "auth.suporte.duracaoMinutos", 60, 15, 240 },
    };

    [Theory]
    [MemberData(nameof(Seed))]
    public async Task Seed_CriaCadaAuthComPadraoFaixaModuloEscoposEStaff(string chave, int padrao, int minimo, int maximo)
    {
        var linha = await factory.ConsultarAsync<string>($"""
            select concat_ws('|', "ValorPadrao"::text, "Minimo"::int, "Maximo"::int, "Modulo", array_to_string("EscoposPermitidos", ','), "SomenteStaff"::text, "Tipo")
              from gestao."ParametroDefinicao" where "Chave" = '{chave}'
            """);

        linha.Should().Be($"{padrao}|{minimo}|{maximo}|BACKOFFICE.AUTH|Sistema,Empresa|true|int");
    }

    [Fact]
    public async Task Seed_TemExatamenteAs12DefinicoesAuth()
    {
        (await factory.ConsultarAsync<long>("select count(*) from gestao.\"ParametroDefinicao\" where \"Chave\" like 'auth.%'"))
            .Should().Be(12);
    }

    [Fact]
    public async Task Leitura_EmpresaSemValor_UsaOPadraoDoSistema()
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var parametros = escopo.ServiceProvider.GetRequiredService<IParametros>();

        var valor = await parametros.ObterAsync<int>("auth.sessao.privilegiada.ociosoMinutos", Guid.NewGuid(), TestContext.Current.CancellationToken);

        valor.Should().Be(30);
    }

    [Fact]
    public async Task Leitura_EmpresaComValor_UsaODaEmpresa_EGravacaoEhAuditada()
    {
        var empresa = (await new Identidades(factory).EmpresaAsync()).Id; // a gravação confere a empresa (007)
        var resultado = await DefinirAsync("auth.sessao.privilegiada.ociosoMinutos", empresa, "45");
        resultado.IsSuccess.Should().BeTrue();

        await using var escopo = factory.Services.CreateAsyncScope();
        var parametros = escopo.ServiceProvider.GetRequiredService<IParametros>();
        (await parametros.ObterAsync<int>("auth.sessao.privilegiada.ociosoMinutos", empresa, TestContext.Current.CancellationToken)).Should().Be(45);
        (await parametros.ObterAsync<int>("auth.sessao.privilegiada.ociosoMinutos", Guid.NewGuid(), TestContext.Current.CancellationToken)).Should().Be(30);
        (await factory.ConsultarAsync<long>(
            $"select count(*) from comum.\"Auditoria\" where \"Entidade\" = 'Gestao.ParametroValor' and \"Depois\"::text like '%{empresa}%'"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Gravacao_ForaDaFaixa_RetornaParametroForaDaFaixaENaoGrava()
    {
        var empresa = (await new Identidades(factory).EmpresaAsync()).Id; // a gravação confere a empresa (007)

        var resultado = await DefinirAsync("auth.sessao.privilegiada.ociosoMinutos", empresa, "61");

        resultado.Error!.Code.Should().Be(Error.Codigos.ParametroForaDaFaixa);
        (await factory.ConsultarAsync<long>($"select count(*) from gestao.\"ParametroValor\" where \"EscopoId\" = '{empresa}'")).Should().Be(0);
    }

    [Fact]
    public async Task Leitura_ChaveInexistente_LancaExcecao()
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var parametros = escopo.ServiceProvider.GetRequiredService<IParametros>();

        var ler = () => parametros.ObterAsync<int>("auth.nao.existe", null, TestContext.Current.CancellationToken);

        await ler.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Migracao_RodandoDeNovo_NaoDuplicaNemAlteraValoresDasEmpresas()
    {
        var empresa = (await new Identidades(factory).EmpresaAsync()).Id; // a gravação confere a empresa (007)
        (await DefinirAsync("auth.bloqueio.tentativas", empresa, "7")).IsSuccess.Should().BeTrue();

        await using (var escopo = factory.Services.CreateAsyncScope())
        {
            await escopo.ServiceProvider.GetRequiredService<GestaoDbContext>().Database.MigrateAsync(TestContext.Current.CancellationToken);
        }

        (await factory.ConsultarAsync<long>("select count(*) from gestao.\"ParametroDefinicao\" where \"Chave\" like 'auth.%'")).Should().Be(12);
        (await factory.ConsultarAsync<string>(
            $"select \"Valor\"::text from gestao.\"ParametroValor\" where \"EscopoId\" = '{empresa}'")).Should().Be("7");
    }

    private async Task<Result<Unit>> DefinirAsync(string chave, Guid empresa, string valor)
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var dispatcher = escopo.ServiceProvider.GetRequiredService<IDispatcher>();
        return await dispatcher.Send(new DefinirValorParametroCommand(chave, empresa, valor), TestContext.Current.CancellationToken);
    }
}
