using AwesomeAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Seguranca;

/// <summary>T011 (spec 003, research R12, SC-008): chaves do Data Protection no banco, compartilhadas entre instâncias.</summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class DataProtectionTests(BackofficeFactory factory)
{
    [Fact]
    public async Task OutraInstancia_ComOutroDiretorioLocal_LeOQueAPrimeiraProtegeu()
    {
        var protegido = factory.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("teste.003").Protect("conteudo-protegido");

        await using var outraInstancia = factory.WithWebHostBuilder(b => b.UseSetting(
            "DataProtection:DiretorioChaves", Path.Combine(Path.GetTempPath(), "outra-instancia", Guid.NewGuid().ToString("N"))));
        var lido = outraInstancia.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("teste.003").Unprotect(protegido);

        lido.Should().Be("conteudo-protegido");
        (await factory.ConsultarAsync<long>("select count(*) from comum.\"ChaveDataProtection\"")).Should().BeGreaterThan(0);
    }
}
