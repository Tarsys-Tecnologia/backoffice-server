using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Integracao;

namespace Tarsys.Backoffice.UnitTests.Domain.Identidade;

/// <summary>Spec 009 ("Credenciais"): credencial de integração por empresa e produto.</summary>
public sealed class CredencialIntegracaoTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _empresa = Guid.CreateVersion7();
    private static readonly Guid _staff = Guid.CreateVersion7();

    private static CredencialIntegracao Nova() =>
        CredencialIntegracao.Criar(_empresa, "CRM", "int-crm-0123456789ab", "  CRM do piloto  ", _staff, _agora);

    [Fact]
    public void Criar_GuardaOsCamposENasceAtiva()
    {
        var credencial = Nova();

        credencial.EmpresaId.Should().Be(_empresa);
        credencial.Produto.Should().Be("CRM");
        credencial.ClientId.Should().Be("int-crm-0123456789ab");
        credencial.Descricao.Should().Be("CRM do piloto");
        credencial.CriadaEm.Should().Be(_agora);
        credencial.CriadaPor.Should().Be(_staff);
        credencial.RevogadaEm.Should().BeNull();
        credencial.SegredoTrocadoEm.Should().BeNull();
        credencial.Ativa.Should().BeTrue();
    }

    [Fact]
    public void Revogar_MarcaDataEAutor_ESegundaChamadaNaoMuda()
    {
        var credencial = Nova();
        var outro = Guid.CreateVersion7();

        credencial.Revogar(_staff, _agora.AddHours(1));
        credencial.Revogar(outro, _agora.AddHours(2));

        credencial.Ativa.Should().BeFalse();
        credencial.RevogadaEm.Should().Be(_agora.AddHours(1));
        credencial.RevogadaPor.Should().Be(_staff);
    }

    [Fact]
    public void TrocarSegredo_Ativa_MarcaAData()
    {
        var credencial = Nova();

        credencial.TrocarSegredo(_agora.AddMinutes(5)).IsSuccess.Should().BeTrue();

        credencial.SegredoTrocadoEm.Should().Be(_agora.AddMinutes(5));
    }

    [Fact]
    public void TrocarSegredo_Revogada_RegraNegocio()
    {
        var credencial = Nova();
        credencial.Revogar(_staff, _agora);

        var resultado = credencial.TrocarSegredo(_agora.AddMinutes(5));

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        credencial.SegredoTrocadoEm.Should().BeNull();
    }
}
