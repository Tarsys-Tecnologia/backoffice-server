using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Produtos;

/// <summary>Porta <see cref="ICatalogoProdutos"/> sobre o seed de produtos (BACKOFFICE, CRM, TARSYSBOT).</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class CatalogoProdutosTests(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<T> ComCatalogoAsync<T>(Func<ICatalogoProdutos, Task<T>> acao)
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        return await acao(escopo.ServiceProvider.GetRequiredService<ICatalogoProdutos>());
    }

    [Fact]
    public async Task Listar_TrazOsTresDoSeed()
    {
        var doSeed = new[] { "BACKOFFICE", "CRM", "TARSYSBOT" };
        var produtos = (await ComCatalogoAsync(c => c.ListarAsync(Ct))).Where(p => doSeed.Contains(p.Codigo)).ToList();

        produtos.Select(p => (p.Codigo, p.PrefixoModulo)).Should().Equal(
            ("BACKOFFICE", "BACKOFFICE."), ("CRM", "CRM."), ("TARSYSBOT", "BOT."));
    }

    [Fact]
    public async Task DoModulo_CrmCore_DevolveCrm()
    {
        var produto = await ComCatalogoAsync(c => c.DoModuloAsync("CRM.CORE", Ct));

        produto.Should().NotBeNull();
        produto!.Codigo.Should().Be("CRM");
    }

    [Fact]
    public async Task DoModulo_BackofficeAuth_Nulo()
    {
        (await ComCatalogoAsync(c => c.DoModuloAsync("BACKOFFICE.AUTH", Ct))).Should().BeNull();
    }

    [Fact]
    public async Task DeCliente_Backoffice_Falso()
    {
        (await ComCatalogoAsync(c => c.DeClienteAsync("BACKOFFICE", Ct))).Should().BeFalse();
        (await ComCatalogoAsync(c => c.DeClienteAsync("CRM", Ct))).Should().BeTrue();
    }

    [Fact]
    public async Task DeCliente_Nulo_Falso()
    {
        (await ComCatalogoAsync(c => c.DeClienteAsync(null, Ct))).Should().BeFalse();
        (await ComCatalogoAsync(c => c.ExisteAsync("", Ct))).Should().BeFalse();
    }
}
