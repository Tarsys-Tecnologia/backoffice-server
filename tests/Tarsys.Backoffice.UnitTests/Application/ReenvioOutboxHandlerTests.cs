using AwesomeAssertions;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Outbox;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.UnitTests.Application;

/// <summary>Spec 004, US6: reenvio da outbox pelo staff (FR-019).</summary>
public sealed class ReenvioOutboxHandlerTests
{
    private readonly IOutboxAdministracao _outbox = Substitute.For<IOutboxAdministracao>();
    private readonly IAuditoria _auditoria = Substitute.For<IAuditoria>();

    [Theory]
    [InlineData(DesfechoReenvio.NaoEncontrado, Error.Codigos.NaoEncontrado)]
    [InlineData(DesfechoReenvio.NaoFalhou, Error.Codigos.RegraNegocio)]
    public async Task Reenviar_ItemQueNaoVolta_ErroSemAuditoria(DesfechoReenvio desfecho, string codigo)
    {
        var id = Guid.CreateVersion7();
        _outbox.ReenviarAsync(id, Arg.Any<CancellationToken>()).Returns(desfecho);

        var resultado = await new ReenviarOutboxHandler(_outbox, _auditoria).Handle(new ReenviarOutboxCommand(id), CancellationToken.None);

        resultado.Error!.Code.Should().Be(codigo);
        _auditoria.DidNotReceiveWithAnyArgs().Registrar(default!, default!, default!, default);
    }

    [Fact]
    public async Task Reenviar_Falhou_SucessoAuditado()
    {
        var id = Guid.CreateVersion7();
        _outbox.ReenviarAsync(id, Arg.Any<CancellationToken>()).Returns(DesfechoReenvio.Reenviado);

        var resultado = await new ReenviarOutboxHandler(_outbox, _auditoria).Handle(new ReenviarOutboxCommand(id), CancellationToken.None);

        resultado.IsSuccess.Should().BeTrue();
        _auditoria.Received(1).Registrar("Comum.Outbox", id.ToString(), "Reenviar", null);
    }

    [Fact]
    public async Task ReenviarDestino_DevolveAQuantidadeEAudita()
    {
        _outbox.ReenviarDestinoAsync("CRM", Arg.Any<CancellationToken>()).Returns(3);

        var resultado = await new ReenviarOutboxDestinoHandler(_outbox, _auditoria)
            .Handle(new ReenviarOutboxDestinoCommand(" CRM "), CancellationToken.None);

        resultado.Value.Should().Be(3);
        _auditoria.Received(1).Registrar("Comum.Outbox", "CRM", "ReenviarDestino", Arg.Any<object?>());
    }

    [Fact]
    public void Validators_RecusamEntradasForaDoContrato()
    {
        new ListarFalhasOutboxValidator().Validate(new ListarFalhasOutboxQuery(new string('x', 51), "Sms", null, 0, 101))
            .Errors.Select(e => e.PropertyName).Should().Contain(["Destino", "Tipo", "Pagina", "TamanhoPagina"]);
        new ReenviarOutboxDestinoValidator().Validate(new ReenviarOutboxDestinoCommand(""))
            .Errors.Select(e => e.PropertyName).Should().Contain("Destino");
    }
}
