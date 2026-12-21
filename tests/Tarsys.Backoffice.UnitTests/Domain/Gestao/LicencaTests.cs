using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>Agregado Licenca: registro, edição e transições (data-model.md, FR-008 a FR-011).</summary>
public sealed class LicencaTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly ProdutoTarsys _crm = new(ProdutoTarsys.Crm, "Tarsys CRM", licenciavel: true, "CRM.");
    private static readonly ProdutoTarsys _backoffice = new(ProdutoTarsys.Backoffice, "Backoffice", licenciavel: false, "BACKOFFICE.");
    private static readonly Plano _piloto = PlanoCrm("PILOTO");
    private static readonly Plano _estendido = PlanoCrm("PILOTO_ESTENDIDO");

    private static Plano PlanoCrm(string codigo) => Plano.Criar(_crm, codigo, codigo, null, ["CRM.CORE"], ["CRM.CORE"], null, _agora).Value;

    private static Licenca Nova(StatusLicenca status) =>
        Licenca.Registrar(Guid.CreateVersion7(), _crm, _piloto, status, _agora, _agora.AddDays(60), null, _agora).Value;

    [Fact]
    public void Registrar_Trial_GravaOsDados()
    {
        var empresaId = Guid.CreateVersion7();

        var licenca = Licenca.Registrar(empresaId, _crm, _piloto, StatusLicenca.Trial, _agora, null, null, _agora).Value;

        licenca.EmpresaId.Should().Be(empresaId);
        licenca.Produto.Should().Be(ProdutoTarsys.Crm);
        licenca.Plano.Should().Be("PILOTO");
        licenca.PlanoId.Should().Be(_piloto.Id);
        licenca.Status.Should().Be(StatusLicenca.Trial);
        licenca.ValidaAte.Should().BeNull();
        licenca.CriadaEm.Should().Be(_agora);
        licenca.AlteradaEm.Should().Be(_agora);
    }

    [Fact]
    public void RegistrarEEditar_DatasComFuso_GuardaEmUtcNoMesmoInstante()
    {
        var inicio = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(-3));

        var licenca = Licenca.Registrar(Guid.CreateVersion7(), _crm, _piloto, StatusLicenca.Trial, inicio, inicio.AddDays(1), null, _agora).Value;
        licenca.Editar(_piloto, inicio.AddDays(2), null, _agora);

        licenca.ValidaDe.Offset.Should().Be(TimeSpan.Zero);
        licenca.ValidaDe.Should().Be(inicio);
        licenca.ValidaAte!.Value.Offset.Should().Be(TimeSpan.Zero);
        licenca.ValidaAte.Should().Be(inicio.AddDays(2));
    }

    [Fact]
    public void Registrar_ProdutoNaoLicenciavel_RegraNegocio()
    {
        var resultado = Licenca.Registrar(Guid.CreateVersion7(), _backoffice, _piloto, StatusLicenca.Trial, _agora, null, null, _agora);

        resultado.Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Theory]
    [InlineData(StatusLicenca.Suspensa)]
    [InlineData(StatusLicenca.Cancelada)]
    public void Registrar_SituacaoInicialQueNaoETrialNemAtiva_Validacao(StatusLicenca status)
    {
        var resultado = Licenca.Registrar(Guid.CreateVersion7(), _crm, _piloto, status, _agora, null, null, _agora);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Registrar_ValidaAteNaoPosteriorAValidaDe_Validacao(int dias)
    {
        var resultado = Licenca.Registrar(Guid.CreateVersion7(), _crm, _piloto, StatusLicenca.Trial, _agora, _agora.AddDays(dias), null, _agora);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey("validaAte");
    }

    [Theory]
    [InlineData(StatusLicenca.Trial, AcaoLicenca.Ativar, StatusLicenca.Ativa)]
    [InlineData(StatusLicenca.Trial, AcaoLicenca.Suspender, StatusLicenca.Suspensa)]
    [InlineData(StatusLicenca.Trial, AcaoLicenca.Cancelar, StatusLicenca.Cancelada)]
    [InlineData(StatusLicenca.Ativa, AcaoLicenca.Suspender, StatusLicenca.Suspensa)]
    [InlineData(StatusLicenca.Ativa, AcaoLicenca.Cancelar, StatusLicenca.Cancelada)]
    public void Aplicar_TransicaoValida_MudaASituacao(StatusLicenca inicial, AcaoLicenca acao, StatusLicenca final)
    {
        var licenca = Nova(inicial);

        var resultado = licenca.Aplicar(acao, _agora.AddHours(1));

        resultado.IsSuccess.Should().BeTrue();
        licenca.Status.Should().Be(final);
        licenca.AlteradaEm.Should().Be(_agora.AddHours(1));
    }

    [Fact]
    public void Aplicar_SuspensaReativadaECancelada_NaoVoltaMais()
    {
        var licenca = Nova(StatusLicenca.Ativa);

        licenca.Aplicar(AcaoLicenca.Suspender, _agora).IsSuccess.Should().BeTrue();
        licenca.Aplicar(AcaoLicenca.Reativar, _agora).IsSuccess.Should().BeTrue();
        licenca.Status.Should().Be(StatusLicenca.Ativa);
        licenca.Aplicar(AcaoLicenca.Cancelar, _agora).IsSuccess.Should().BeTrue();

        foreach (var acao in Enum.GetValues<AcaoLicenca>())
        {
            licenca.Aplicar(acao, _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
        }

        licenca.Status.Should().Be(StatusLicenca.Cancelada);
    }

    [Theory]
    [InlineData(StatusLicenca.Trial, AcaoLicenca.Reativar)]
    [InlineData(StatusLicenca.Ativa, AcaoLicenca.Ativar)]
    [InlineData(StatusLicenca.Ativa, AcaoLicenca.Reativar)]
    public void Aplicar_TransicaoInvalida_ConflitoSemMudar(StatusLicenca inicial, AcaoLicenca acao)
    {
        var licenca = Nova(inicial);

        licenca.Aplicar(acao, _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
        licenca.Status.Should().Be(inicial);
    }

    [Fact]
    public void Aplicar_SuspensaAtivar_Conflito()
    {
        var licenca = Nova(StatusLicenca.Ativa);
        licenca.Aplicar(AcaoLicenca.Suspender, _agora);

        licenca.Aplicar(AcaoLicenca.Ativar, _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
        licenca.Aplicar(AcaoLicenca.Suspender, _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
    }

    [Fact]
    public void Editar_ProrrogaOTrial()
    {
        var licenca = Nova(StatusLicenca.Trial);

        var resultado = licenca.Editar(_estendido, _agora.AddDays(90), null, _agora.AddDays(1));

        resultado.IsSuccess.Should().BeTrue();
        licenca.Plano.Should().Be("PILOTO_ESTENDIDO");
        licenca.ValidaAte.Should().Be(_agora.AddDays(90));
        licenca.AlteradaEm.Should().Be(_agora.AddDays(1));
    }

    [Fact]
    public void Editar_ValidaAteAntesDeValidaDe_Validacao()
    {
        var licenca = Nova(StatusLicenca.Trial);

        licenca.Editar(_piloto, _agora.AddDays(-1), null, _agora).Error!.Code.Should().Be(Error.Codigos.Validacao);
        licenca.ValidaAte.Should().Be(_agora.AddDays(60));
    }

    [Fact]
    public void Editar_Cancelada_Conflito()
    {
        var licenca = Nova(StatusLicenca.Trial);
        licenca.Aplicar(AcaoLicenca.Cancelar, _agora);

        licenca.Editar(_estendido, null, null, _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
    }
}
