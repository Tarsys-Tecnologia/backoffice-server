using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Gestao;

/// <summary>T005 (spec 004, research R5, FR-006): catálogo fixo de módulos por produto, gravado pela migração.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class ModulosTests(BackofficeFactory factory)
{
    [Fact]
    public async Task Catalogo_TemOsModulosDoCrmEDoBot_CadaUmNoSeuProduto()
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var modulos = await escopo.ServiceProvider.GetRequiredService<GestaoDbContext>().Set<Modulo>().AsNoTracking()
            .OrderBy(m => m.Produto).ThenBy(m => m.Ordem)
            .Select(m => new { m.Produto, m.Codigo })
            .ToListAsync(TestContext.Current.CancellationToken);

        modulos.Where(m => m.Produto == ProdutoTarsys.Crm).Select(m => m.Codigo).Should().Equal(
            "CRM.CORE", "CRM.VENDA_RAPIDA", "CRM.IMPORTACAO", "CRM.FUNIL", "CRM.INTERACOES");
        modulos.Where(m => m.Produto == ProdutoTarsys.TarsysBot).Select(m => m.Codigo).Should().Equal(
            "BOT.CORE", "BOT.ATENDIMENTO", "BOT.AUTOMACOES", "BOT.CAMPANHAS", "BOT.FLUXOS");
        modulos.Where(m => m.Produto is ProdutoTarsys.Crm or ProdutoTarsys.TarsysBot).Should().HaveCount(10, "o seed tem só os módulos do CRM e do Bot (outros testes criam produtos pela API)");
    }
}
