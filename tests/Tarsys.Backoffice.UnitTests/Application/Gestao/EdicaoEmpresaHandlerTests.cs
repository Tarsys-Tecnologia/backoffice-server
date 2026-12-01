using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.CriarEmpresa;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.EditarEmpresa;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.Unidades;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>US3: editar empresa e manter unidades.</summary>
public sealed class EdicaoEmpresaHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly IEmpresaRepositorio _repositorio = Substitute.For<IEmpresaRepositorio>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    private Empresa Existente(params string[] unidades)
    {
        var empresa = Empresa.Criar(new DadosEmpresa { Codigo = "exemplo", Nome = "Exemplo", Unidades = unidades }, _agora).Value;
        _repositorio.ObterAsync(empresa.Id, Arg.Any<CancellationToken>()).Returns(empresa);
        return empresa;
    }

    private static EditarEmpresaCommand Edicao(Guid id, string versao = "7") =>
        new(id, "Novo Nome", null, null, new ContatoDto("Ana", null, null), "America/Sao_Paulo", null, versao);

    [Fact]
    public async Task Editar_Inexistente_NaoEncontrado()
    {
        var resultado = await new EditarEmpresaHandler(_repositorio).Handle(Edicao(Guid.CreateVersion7()), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
    }

    [Fact]
    public async Task Editar_ConfereAVersaoEAplicaOsDados()
    {
        var empresa = Existente("Matriz");

        var resultado = await new EditarEmpresaHandler(_repositorio).Handle(Edicao(empresa.Id, "4242"), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        _repositorio.Received(1).DefinirVersaoEsperada(empresa, 4242u);
        empresa.Nome.Should().Be("Novo Nome");
        empresa.ContatoNome.Should().Be("Ana");
        empresa.Codigo.Should().Be("EXEMPLO");
    }

    [Fact]
    public async Task IncluirUnidade_DevolveOIdDaNova()
    {
        var empresa = Existente("Matriz");

        var resultado = await new IncluirUnidadeHandler(_repositorio, _relogio)
            .Handle(new IncluirUnidadeCommand(empresa.Id, "Filial"), CancellationToken.None);

        resultado.Value.Should().Be(empresa.Unidades.Single(u => u.Nome == "Filial").Id);
    }

    [Fact]
    public async Task DesativarUnidade_UltimaAtiva_RegraNegocio()
    {
        var empresa = Existente("Matriz");

        var resultado = await new MudarUnidadeHandler(_repositorio)
            .Handle(new MudarUnidadeCommand(empresa.Id, empresa.Unidades[0].Id, AcaoUnidade.Desativar), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public async Task Unidades_EmpresaInexistente_NaoEncontrado()
    {
        var resultado = await new RenomearUnidadeHandler(_repositorio)
            .Handle(new RenomearUnidadeCommand(Guid.CreateVersion7(), Guid.CreateVersion7(), "X"), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
    }

    [Fact]
    public void Validators_RecusamEntradasForaDoContrato()
    {
        new EditarEmpresaValidator().Validate(new EditarEmpresaCommand(Guid.CreateVersion7(), "", null, "123",
                new ContatoDto(null, "nao-email", "x"), "Fuso/Errado", null, "abc"))
            .Errors.Select(e => e.PropertyName).Should().Contain(["Nome", "Documento", "Contato.Email", "Contato.Telefone", "FusoHorario", "Versao"]);
        new IncluirUnidadeValidator().Validate(new IncluirUnidadeCommand(Guid.CreateVersion7(), ""))
            .Errors.Select(e => e.PropertyName).Should().Contain("Nome");
    }
}
