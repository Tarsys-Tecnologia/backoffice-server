using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T006 (spec 008, research R1, R3, R9): licença com ciclo, isenção e motivo da suspensão; preço do plano e extras.</summary>
public sealed class LicencaCobrancaTests
{
    private static readonly DateTimeOffset _agora = PlanoTests.Agora;
    private static readonly DateOnly _hoje = new(2026, 12, 7);

    private static Licenca Ativa() =>
        Licenca.Registrar(Guid.CreateVersion7(), PlanoTests.Bot, PlanoTests.Inicial(), StatusLicenca.Ativa, _agora, null, null, _agora).Value;

    [Fact]
    public void IniciarCiclo_GravaDiaEProximoVencimento_SoUmaVez()
    {
        var licenca = Ativa();

        licenca.IniciarCiclo(7, new DateOnly(2027, 1, 7)).IsSuccess.Should().BeTrue();

        licenca.DiaVencimento.Should().Be(7);
        licenca.ProximoVencimento.Should().Be(new DateOnly(2027, 1, 7));
        licenca.IniciarCiclo(7, new DateOnly(2027, 1, 7)).Error!.Code.Should().Be(Error.Codigos.Conflito);
    }

    [Fact]
    public void IniciarCiclo_LicencaTrial_Conflito()
    {
        var trial = Licenca.Registrar(Guid.CreateVersion7(), PlanoTests.Bot, PlanoTests.Inicial(), StatusLicenca.Trial, _agora, null, null, _agora).Value;

        trial.IniciarCiclo(7, new DateOnly(2027, 1, 7)).Error!.Code.Should().Be(Error.Codigos.Conflito);
    }

    [Fact]
    public void AvancarCiclo_MesSeguinteComODiaGuardado()
    {
        var licenca = Ativa();
        licenca.IniciarCiclo(31, new DateOnly(2027, 1, 31));

        licenca.AvancarCiclo();
        licenca.ProximoVencimento.Should().Be(new DateOnly(2027, 2, 28));
        licenca.AvancarCiclo();
        licenca.ProximoVencimento.Should().Be(new DateOnly(2027, 3, 31));
    }

    [Fact]
    public void ReajustarCiclo_VencimentoNoPassado_PulaParaOPrimeiroFuturo()
    {
        var licenca = Ativa();
        licenca.IniciarCiclo(10, new DateOnly(2026, 10, 10));

        licenca.ReajustarCiclo(new DateOnly(2026, 12, 15));

        licenca.ProximoVencimento.Should().Be(new DateOnly(2027, 1, 10));
    }

    [Fact]
    public void Isentar_ComMotivoEData_EstaIsentaAteAData()
    {
        var licenca = Ativa();

        licenca.Isentar(" Parceiro piloto ", new DateOnly(2027, 3, 31), _hoje).IsSuccess.Should().BeTrue();

        licenca.MotivoIsencao.Should().Be("Parceiro piloto");
        licenca.EstaIsenta(new DateOnly(2027, 3, 31)).Should().BeTrue();
        licenca.EstaIsenta(new DateOnly(2027, 4, 1)).Should().BeFalse();
        licenca.RemoverIsencao();
        licenca.EstaIsenta(_hoje).Should().BeFalse();
    }

    [Fact]
    public void Isentar_SemDataFinal_SempreIsenta()
    {
        var licenca = Ativa();
        licenca.Isentar("Cortesia", null, _hoje);

        licenca.EstaIsenta(new DateOnly(2030, 1, 1)).Should().BeTrue();
    }

    [Fact]
    public void Isentar_MotivoCurtoOuDataPassada_Validacao()
    {
        Ativa().Isentar("x", null, _hoje).Error!.Campos.Should().ContainKey("motivo");
        Ativa().Isentar("Cortesia", _hoje.AddDays(-1), _hoje).Error!.Campos.Should().ContainKey("ate");
    }

    [Fact]
    public void Suspender_PeloStaff_GravaStaff_ReativarLimpa()
    {
        var licenca = Ativa();

        licenca.Aplicar(AcaoLicenca.Suspender, _agora);
        licenca.MotivoSuspensao.Should().Be(MotivoSuspensao.Staff);
        licenca.ReativarPorPagamento(_agora).Should().BeFalse();
        licenca.Status.Should().Be(StatusLicenca.Suspensa);

        licenca.Aplicar(AcaoLicenca.Reativar, _agora);
        licenca.MotivoSuspensao.Should().BeNull();
    }

    [Fact]
    public void SuspenderPorInadimplencia_SoAtiva_EVoltaPeloPagamento()
    {
        var licenca = Ativa();

        licenca.SuspenderPorInadimplencia(_agora).IsSuccess.Should().BeTrue();
        licenca.Status.Should().Be(StatusLicenca.Suspensa);
        licenca.MotivoSuspensao.Should().Be(MotivoSuspensao.Inadimplencia);
        licenca.SuspenderPorInadimplencia(_agora).Error!.Code.Should().Be(Error.Codigos.Conflito);

        licenca.ReativarPorPagamento(_agora).Should().BeTrue();
        licenca.Status.Should().Be(StatusLicenca.Ativa);
        licenca.MotivoSuspensao.Should().BeNull();
    }

    [Fact]
    public void Plano_DefinirPreco_NegativoValidacao_NuloRemove()
    {
        var plano = PlanoTests.Inicial();

        plano.DefinirPreco(-1, _agora).Error!.Campos.Should().ContainKey("precoMensal");
        plano.DefinirPreco(14990, _agora).IsSuccess.Should().BeTrue();
        plano.PrecoMensal.Should().Be(14990);
        plano.DefinirPreco(null, _agora);
        plano.PrecoMensal.Should().BeNull();
    }

    [Fact]
    public void PrecosExtras_Substituir_ValidaItensDoProduto()
    {
        ItemPrecoExtra[] itens =
        [
            new(TipoExtra.Limite, "MaxContatos", 100),
            new(TipoExtra.Modulo, "CRM.FUNIL", 100),
            new(TipoExtra.Limite, CatalogoLimites.MaxInstancias, -1),
            new(TipoExtra.Modulo, "BOT.ATENDIMENTO", 3990),
            new(TipoExtra.Modulo, "BOT.ATENDIMENTO", 3990),
        ];

        var erro = PrecosExtras.Substituir(PlanoTests.Bot.Codigo, itens, PlanoTests.ModulosBot, _agora).Error!;

        erro.Code.Should().Be(Error.Codigos.Validacao);
        erro.Campos.Keys.Should().BeEquivalentTo("itens[0].item", "itens[1].item", "itens[2].precoUnitario", "itens[4].item");
    }

    [Fact]
    public void PrecosExtras_Substituir_EVersaoEstavel()
    {
        ItemPrecoExtra[] itens = [new(TipoExtra.Modulo, "BOT.ATENDIMENTO", 3990), new(TipoExtra.Limite, CatalogoLimites.MaxInstancias, 5990)];

        var precos = PrecosExtras.Substituir(PlanoTests.Bot.Codigo, itens, PlanoTests.ModulosBot, _agora).Value;

        precos.Should().HaveCount(2).And.OnlyContain(p => p.Produto == "TARSYSBOT" && p.AlteradoEm == _agora);
        PrecosExtras.Versao(precos).Should().Be(PrecosExtras.Versao([.. precos.Reverse()]));
        PrecosExtras.Versao(precos).Should().NotBe(PrecosExtras.Versao(precos.Take(1).ToList()));
    }
}
