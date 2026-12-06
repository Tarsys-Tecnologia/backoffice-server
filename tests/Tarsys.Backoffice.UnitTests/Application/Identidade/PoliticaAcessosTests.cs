using AwesomeAssertions;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>T003 (spec 005, research R1, R4, R6; data-model "PoliticaAcessos"): quem pode o quê, por ator.</summary>
public sealed class PoliticaAcessosTests
{
    private static readonly Guid _a1 = Guid.CreateVersion7();
    private static readonly Guid _a2 = Guid.CreateVersion7();
    private static readonly Guid _a3 = Guid.CreateVersion7();
    private static readonly Guid _idAdmin = Guid.CreateVersion7();
    private static readonly Guid _idGerente = Guid.CreateVersion7();
    private static readonly AtorAcessos _admin = new AtorAcessos.Administrador(_idAdmin);
    private static readonly AtorAcessos _gerente = new AtorAcessos.Gerente(_idGerente, [_a1, _a2]);

    [Theory]
    [InlineData(Cargo.Administrador)]
    [InlineData(Cargo.Gerente)]
    [InlineData(Cargo.Colaborador)]
    public void PodeVer_StaffEAdministrador_VeemTodos(Cargo cargo)
    {
        PoliticaAcessos.PodeVer(AtorAcessos.Staff, cargo, [_a3]).Should().BeTrue();
        PoliticaAcessos.PodeVer(_admin, cargo, []).Should().BeTrue();
    }

    [Fact]
    public void PodeVer_Gerente_SoColaboradorComUnidadeDele()
    {
        PoliticaAcessos.PodeVer(_gerente, Cargo.Colaborador, [_a3, _a1]).Should().BeTrue("ao menos uma unidade é dele");
        PoliticaAcessos.PodeVer(_gerente, Cargo.Colaborador, [_a3]).Should().BeFalse();
        PoliticaAcessos.PodeVer(_gerente, Cargo.Gerente, [_a1]).Should().BeFalse("o Gerente só vê colaboradores");
        PoliticaAcessos.PodeVer(_gerente, Cargo.Administrador, []).Should().BeFalse();
    }

    [Fact]
    public void EhOProprio_SoParaOClienteComOMesmoId()
    {
        PoliticaAcessos.EhOProprio(_admin, _idAdmin).Should().BeTrue();
        PoliticaAcessos.EhOProprio(_gerente, _idGerente).Should().BeTrue();
        PoliticaAcessos.EhOProprio(_gerente, _idAdmin).Should().BeFalse();
        PoliticaAcessos.EhOProprio(AtorAcessos.Staff, _idAdmin).Should().BeFalse();
    }

    [Theory]
    [InlineData(Cargo.Administrador)]
    [InlineData(Cargo.Gerente)]
    [InlineData(Cargo.Colaborador)]
    public void ConferirCriacao_Administrador_QualquerCargoDaEmpresa(Cargo cargo) =>
        PoliticaAcessos.ConferirCriacao(_admin, cargo, [_a3]).Should().BeNull();

    [Fact]
    public void ConferirCriacao_Gerente_SoColaboradorNasUnidadesDele()
    {
        PoliticaAcessos.ConferirCriacao(_gerente, Cargo.Colaborador, [_a1, _a2]).Should().BeNull();
        PoliticaAcessos.ConferirCriacao(_gerente, Cargo.Gerente, [_a1])!.Code.Should().Be(Error.Codigos.CargoNaoPermitido);
        PoliticaAcessos.ConferirCriacao(_gerente, Cargo.Administrador, [])!.Code.Should().Be(Error.Codigos.CargoNaoPermitido);
        PoliticaAcessos.ConferirCriacao(_gerente, Cargo.Colaborador, [_a1, _a3])!.Code.Should().Be(Error.Codigos.CargoNaoPermitido);
    }

    [Fact]
    public void ConferirAlteracao_GerenteNaoMudaCargo_AdministradorEStaffMudam()
    {
        PoliticaAcessos.ConferirAlteracao(_gerente, Cargo.Colaborador, Cargo.Colaborador).Should().BeNull();
        PoliticaAcessos.ConferirAlteracao(_gerente, Cargo.Colaborador, Cargo.Gerente)!.Code.Should().Be(Error.Codigos.CargoNaoPermitido);
        PoliticaAcessos.ConferirAlteracao(_admin, Cargo.Colaborador, Cargo.Gerente).Should().BeNull();
        PoliticaAcessos.ConferirAlteracao(AtorAcessos.Staff, Cargo.Gerente, Cargo.Administrador).Should().BeNull();
    }

    [Fact]
    public void MesclarUnidades_AdministradorEStaff_Substituem()
    {
        PoliticaAcessos.MesclarUnidades(_admin, [_a1, _a3], [_a2]).Value.Should().Equal(_a2);
        PoliticaAcessos.MesclarUnidades(AtorAcessos.Staff, [_a1], [_a3]).Value.Should().Equal(_a3);
    }

    [Fact]
    public void MesclarUnidades_Gerente_MantemAsQueNaoSaoDele()
    {
        PoliticaAcessos.MesclarUnidades(_gerente, [_a1, _a3], [_a2]).Value.Should().BeEquivalentTo([_a3, _a2]);
        PoliticaAcessos.MesclarUnidades(_gerente, [_a1, _a3], []).Value.Should().Equal(_a3);
        PoliticaAcessos.MesclarUnidades(_gerente, [_a1], []).Value.Should().BeEmpty("o domínio recusa acesso sem unidade");
    }

    [Fact]
    public void MesclarUnidades_GerentePedindoUnidadeQueNaoEDele_CargoNaoPermitido() =>
        PoliticaAcessos.MesclarUnidades(_gerente, [_a1], [_a1, _a3]).Error!.Code.Should().Be(Error.Codigos.CargoNaoPermitido);
}
