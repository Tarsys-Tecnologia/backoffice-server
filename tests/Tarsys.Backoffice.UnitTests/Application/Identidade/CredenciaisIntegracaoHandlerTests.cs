using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Identidade.Features.Integracao;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Integracao;

namespace Tarsys.Backoffice.UnitTests.Application.Identidade;

/// <summary>Spec 009 ("Credenciais", "Auditoria das ações"): criar, revogar e trocar o segredo da credencial de integração.</summary>
public sealed class CredenciaisIntegracaoHandlerTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly EmpresaConsulta _empresa = new(Guid.CreateVersion7(), "PILOTO", "Piloto", true);
    private static readonly Guid _staff = Guid.CreateVersion7();

    private readonly IGestaoConsulta _gestao = Substitute.For<IGestaoConsulta>();
    private readonly ICatalogoProdutos _catalogo = Substitute.For<ICatalogoProdutos>();
    private readonly ICredenciaisIntegracaoRepositorio _repositorio = Substitute.For<ICredenciaisIntegracaoRepositorio>();
    private readonly IClientesIntegracao _clientes = Substitute.For<IClientesIntegracao>();
    private readonly IAuditoria _auditoria = Substitute.For<IAuditoria>();
    private readonly IUsuarioAtual _usuario = Substitute.For<IUsuarioAtual>();
    private readonly FakeTimeProvider _relogio = new(_agora);

    public CredenciaisIntegracaoHandlerTests()
    {
        _gestao.ObterEmpresaAsync(_empresa.Id, Arg.Any<CancellationToken>()).Returns(_empresa);
        _catalogo.ObterAsync("CRM", Arg.Any<CancellationToken>()).Returns(new ProdutoCatalogo("CRM", "Tarsys CRM", true, "CRM."));
        _catalogo.ObterAsync("BACKOFFICE", Arg.Any<CancellationToken>()).Returns(new ProdutoCatalogo("BACKOFFICE", "Backoffice", false, "BACKOFFICE."));
        _usuario.AcessoId.Returns(_staff);
    }

    private CriarCredencialIntegracaoCommandHandler Criar => new(_gestao, _catalogo, _repositorio, _clientes, _auditoria, _usuario, _relogio);

    private RevogarCredencialIntegracaoCommandHandler Revogar => new(_repositorio, _clientes, _auditoria, _usuario, _relogio);

    private TrocarSegredoCredencialCommandHandler Trocar => new(_repositorio, _clientes, _auditoria, _relogio);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CredencialIntegracao Existente(Guid? empresa = null)
    {
        var credencial = CredencialIntegracao.Criar(empresa ?? _empresa.Id, "CRM", "int-crm-0123456789ab", "CRM do piloto", _staff, _agora);
        _repositorio.ObterAsync(credencial.EmpresaId, credencial.Id, Arg.Any<CancellationToken>()).Returns(credencial);
        return credencial;
    }

    [Fact]
    public async Task Criar_EmpresaInexistente_NaoEncontrado()
    {
        var resultado = await Criar.Handle(new CriarCredencialIntegracaoCommand(Guid.CreateVersion7(), "CRM", "CRM do piloto"), Ct);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
        await _clientes.DidNotReceiveWithAnyArgs().CriarAsync(default!, default!, default!, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("NAOEXISTE")]
    [InlineData("BACKOFFICE")]
    public async Task Criar_ProdutoInexistenteOuNaoLicenciavel_RegraNegocio(string produto)
    {
        var resultado = await Criar.Handle(new CriarCredencialIntegracaoCommand(_empresa.Id, produto, "CRM do piloto"), Ct);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        await _clientes.DidNotReceiveWithAnyArgs().CriarAsync(default!, default!, default!, Arg.Any<CancellationToken>());
        _repositorio.DidNotReceiveWithAnyArgs().Adicionar(default!);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(150, true)]
    [InlineData(151, false)]
    public void Validador_DescricaoDe3a150(int tamanho, bool valida) =>
        new CriarCredencialIntegracaoCommandValidator()
            .Validate(new CriarCredencialIntegracaoCommand(_empresa.Id, "CRM", new string('a', tamanho))).IsValid.Should().Be(valida);

    [Fact]
    public async Task Criar_Sucesso_GeraClienteGravaEAuditaSemOSegredo()
    {
        object? detalhe = null;
        _auditoria.Registrar(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Do<object?>(d => detalhe = d), Arg.Any<Guid?>());

        var resultado = await Criar.Handle(new CriarCredencialIntegracaoCommand(_empresa.Id, "CRM", " CRM do piloto "), Ct);

        resultado.IsSuccess.Should().BeTrue();
        var criada = resultado.Value;
        criada.ClientId.Should().MatchRegex("^int-crm-[0-9a-f]{12}$");
        criada.Segredo.Should().MatchRegex("^[A-Za-z0-9_-]{43}$");
        await _clientes.Received(1).CriarAsync(criada.ClientId, criada.Segredo, "crm.integracao", Arg.Any<CancellationToken>());
        _repositorio.Received(1).Adicionar(Arg.Is<CredencialIntegracao>(c =>
            c.Id == criada.Id && c.EmpresaId == _empresa.Id && c.Produto == "CRM" && c.ClientId == criada.ClientId
            && c.Descricao == "CRM do piloto" && c.CriadaPor == _staff && c.CriadaEm == _agora));
        _auditoria.Received(1).Registrar("CredencialIntegracao", criada.Id.ToString(), "Criado", Arg.Any<object?>(), _empresa.Id);
        var json = JsonSerializer.Serialize(detalhe);
        json.Should().Contain(criada.ClientId).And.Contain("CRM do piloto").And.NotContain(criada.Segredo);
    }

    [Fact]
    public async Task Criar_DuasVezes_GeraClientIdESegredoDiferentes()
    {
        var a = (await Criar.Handle(new CriarCredencialIntegracaoCommand(_empresa.Id, "CRM", "primeira"), Ct)).Value;
        var b = (await Criar.Handle(new CriarCredencialIntegracaoCommand(_empresa.Id, "CRM", "segunda"), Ct)).Value;

        a.ClientId.Should().NotBe(b.ClientId);
        a.Segredo.Should().NotBe(b.Segredo);
    }

    [Fact]
    public async Task Revogar_DeOutraEmpresa_NaoEncontradoSemChamarOAdaptador()
    {
        var credencial = Existente(Guid.CreateVersion7());

        var resultado = await Revogar.Handle(new RevogarCredencialIntegracaoCommand(_empresa.Id, credencial.Id), Ct);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
        await _clientes.DidNotReceiveWithAnyArgs().RemoverAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Revogar_DuasVezes_SucessoERemoveSoNaPrimeira()
    {
        var credencial = Existente();

        (await Revogar.Handle(new RevogarCredencialIntegracaoCommand(_empresa.Id, credencial.Id), Ct)).IsSuccess.Should().BeTrue();
        (await Revogar.Handle(new RevogarCredencialIntegracaoCommand(_empresa.Id, credencial.Id), Ct)).IsSuccess.Should().BeTrue();

        credencial.Ativa.Should().BeFalse();
        credencial.RevogadaPor.Should().Be(_staff);
        await _clientes.Received(1).RemoverAsync(credencial.ClientId, Arg.Any<CancellationToken>());
        _auditoria.Received(1).Registrar("CredencialIntegracao", credencial.Id.ToString(), "Revogado", Arg.Any<object?>(), _empresa.Id);
    }

    [Fact]
    public async Task TrocarSegredo_Ativa_AtualizaNoAdaptadorEAudita()
    {
        var credencial = Existente();

        var resultado = await Trocar.Handle(new TrocarSegredoCredencialCommand(_empresa.Id, credencial.Id), Ct);

        resultado.Value.Segredo.Should().MatchRegex("^[A-Za-z0-9_-]{43}$");
        credencial.SegredoTrocadoEm.Should().Be(_agora);
        await _clientes.Received(1).TrocarSegredoAsync(credencial.ClientId, resultado.Value.Segredo, Arg.Any<CancellationToken>());
        _auditoria.Received(1).Registrar("CredencialIntegracao", credencial.Id.ToString(), "SegredoTrocado",
            Arg.Is<object?>(d => !JsonSerializer.Serialize(d, (JsonSerializerOptions?)null).Contains(resultado.Value.Segredo, StringComparison.Ordinal)),
            _empresa.Id);
    }

    [Fact]
    public async Task TrocarSegredo_Revogada_RegraNegocio()
    {
        var credencial = Existente();
        credencial.Revogar(_staff, _agora);

        var resultado = await Trocar.Handle(new TrocarSegredoCredencialCommand(_empresa.Id, credencial.Id), Ct);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        await _clientes.DidNotReceiveWithAnyArgs().TrocarSegredoAsync(default!, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TrocarSegredo_DeOutraEmpresa_NaoEncontrado()
    {
        var credencial = Existente(Guid.CreateVersion7());

        var resultado = await Trocar.Handle(new TrocarSegredoCredencialCommand(_empresa.Id, credencial.Id), Ct);

        resultado.Error!.Code.Should().Be(Error.Codigos.NaoEncontrado);
    }

    [Fact]
    public void ToString_DosDtosComSegredo_NaoTrazOSegredo()
    {
        const string segredo = "segredo-super-secreto";

        new CredencialCriadaDto(Guid.NewGuid(), "int-crm-abc", segredo).ToString().Should().NotContain(segredo);
        new SegredoDto(segredo).ToString().Should().NotContain(segredo);
    }
}
