using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.CriarEmpresa;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>US1: caso de uso CriarEmpresa.</summary>
public sealed class CriarEmpresaHandlerTests
{
    private readonly IEmpresaRepositorio _repositorio = Substitute.For<IEmpresaRepositorio>();
    private readonly FakeTimeProvider _relogio = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    private static CriarEmpresaCommand Comando(string codigo = "exemplo") =>
        new(codigo, "Depósito Exemplo", null, null, null, "America/Araguaina", null, ["Loja Centro"]);

    [Fact]
    public async Task Handle_CodigoJaExiste_CodigoEmpresaDuplicadoSemAdicionar()
    {
        _repositorio.CodigoExisteAsync("EXEMPLO", Arg.Any<CancellationToken>()).Returns(true);

        var resultado = await new CriarEmpresaHandler(_repositorio, _relogio).Handle(Comando(), CancellationToken.None);

        resultado.Error!.Code.Should().Be(Error.Codigos.CodigoEmpresaDuplicado);
        _repositorio.DidNotReceive().Adicionar(Arg.Any<Empresa>());
    }

    [Fact]
    public async Task Handle_CodigoLivre_AdicionaEDevolveOId()
    {
        var resultado = await new CriarEmpresaHandler(_repositorio, _relogio).Handle(Comando(), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        _repositorio.Received(1).Adicionar(Arg.Is<Empresa>(e => e.Id == resultado.Value && e.Codigo == "EXEMPLO"));
    }

    [Fact]
    public void Validator_CamposObrigatoriosEFormatos()
    {
        var invalido = new CriarEmpresaCommand("a b", "", null, "123", new ContatoDto(null, "nao-email", "x"), "Fuso/Errado", null, []);

        var erros = new CriarEmpresaValidator().Validate(invalido).Errors.Select(e => e.PropertyName).ToList();

        erros.Should().Contain(["Codigo", "Nome", "Documento", "Contato.Email", "Contato.Telefone", "FusoHorario", "Unidades"]);
    }
}
