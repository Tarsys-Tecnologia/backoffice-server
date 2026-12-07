using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.UnitTests.Domain.Identidade;

/// <summary>T004 (spec 006, research R1; data-model "SessaoSuporte"): motivo, prazo e encerramento.</summary>
public sealed class SessaoSuporteTests
{
    private static readonly DateTimeOffset _agora = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _staff = Guid.CreateVersion7();
    private static readonly Guid _empresa = Guid.CreateVersion7();
    private static readonly TimeSpan _hora = TimeSpan.FromMinutes(60);

    private static SessaoSuporte Aberta() =>
        SessaoSuporte.Abrir(_staff, "Ana Staff", _empresa, "TARSYSBOT", "chamado 123: campanha parada", _hora, _agora).Value;

    [Fact]
    public void Abrir_GuardaTudoEOFimPrevisto()
    {
        var sessao = SessaoSuporte.Abrir(_staff, " Ana Staff ", _empresa, "CRM", "  chamado 123: funil travado  ", _hora, _agora).Value;

        sessao.StaffAcessoId.Should().Be(_staff);
        sessao.StaffNome.Should().Be("Ana Staff");
        sessao.EmpresaId.Should().Be(_empresa);
        sessao.Produto.Should().Be("CRM");
        sessao.Motivo.Should().Be("chamado 123: funil travado", "o motivo é guardado sem os espaços das pontas");
        sessao.IniciadaEm.Should().Be(_agora);
        sessao.FimPrevisto.Should().Be(_agora.AddMinutes(60));
        sessao.EncerradaEm.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("          ")]
    [InlineData("curto")]
    [InlineData("   nove ch   ")]
    public void Abrir_MotivoCurto_Validacao(string motivo) =>
        SessaoSuporte.Abrir(_staff, "Ana", _empresa, "CRM", motivo, _hora, _agora).Error!.Campos.Should().ContainKey("motivo");

    [Fact]
    public void Abrir_MotivoNoLimite_AceitaDezEQuinhentos()
    {
        SessaoSuporte.Abrir(_staff, "Ana", _empresa, "CRM", new string('a', 10), _hora, _agora).IsSuccess.Should().BeTrue();
        SessaoSuporte.Abrir(_staff, "Ana", _empresa, "CRM", new string('a', 500), _hora, _agora).IsSuccess.Should().BeTrue();
        SessaoSuporte.Abrir(_staff, "Ana", _empresa, "CRM", new string('a', 501), _hora, _agora).Error!.Code.Should().Be(Error.Codigos.Validacao);
    }

    [Theory]
    [InlineData("BACKOFFICE")]
    [InlineData("crm")]
    [InlineData("")]
    public void Abrir_ProdutoForaDeCrmEBot_Validacao(string produto) =>
        SessaoSuporte.Abrir(_staff, "Ana", _empresa, produto, "chamado 123: teste", _hora, _agora).Error!.Campos.Should().ContainKey("produto");

    [Fact]
    public void Abrir_DuracaoNaoPositiva_Recusa() =>
        SessaoSuporte.Abrir(_staff, "Ana", _empresa, "CRM", "chamado 123: teste", TimeSpan.Zero, _agora).IsSuccess.Should().BeFalse();

    [Fact]
    public void Situacao_AtivaAteOFim_ExpiradaNoFimEDepois()
    {
        var sessao = Aberta();

        sessao.Situacao(_agora).Should().Be(SituacaoSessaoSuporte.Ativa);
        sessao.Situacao(_agora.AddMinutes(60).AddTicks(-1)).Should().Be(SituacaoSessaoSuporte.Ativa);
        sessao.Situacao(_agora.AddMinutes(60)).Should().Be(SituacaoSessaoSuporte.Expirada);
        sessao.Situacao(_agora.AddDays(1)).Should().Be(SituacaoSessaoSuporte.Expirada);
    }

    [Fact]
    public void Encerrar_GravaQuemQuandoEPorque_EFicaEncerrada()
    {
        var sessao = Aberta();
        var outroStaff = Guid.CreateVersion7();

        sessao.Encerrar(outroStaff, "Bruno Staff", MotivoEncerramentoSuporte.Manual, _agora.AddMinutes(5)).IsSuccess.Should().BeTrue();

        sessao.EncerradaEm.Should().Be(_agora.AddMinutes(5));
        sessao.EncerradaPorAcessoId.Should().Be(outroStaff, "qualquer staff encerra (Q4)");
        sessao.EncerradaPorNome.Should().Be("Bruno Staff");
        sessao.MotivoEncerramento.Should().Be(MotivoEncerramentoSuporte.Manual);
        sessao.Situacao(_agora.AddMinutes(6)).Should().Be(SituacaoSessaoSuporte.Encerrada);
        sessao.Situacao(_agora.AddDays(1)).Should().Be(SituacaoSessaoSuporte.Encerrada, "encerrada não vira expirada");
    }

    [Fact]
    public void Encerrar_PeloSistema_SemAutor()
    {
        var sessao = Aberta();

        sessao.Encerrar(null, null, MotivoEncerramentoSuporte.AcessoDoStaffRevogado, _agora).IsSuccess.Should().BeTrue();

        sessao.EncerradaPorAcessoId.Should().BeNull();
        sessao.EncerradaPorNome.Should().BeNull();
        sessao.MotivoEncerramento.Should().Be(MotivoEncerramentoSuporte.AcessoDoStaffRevogado);
    }

    [Fact]
    public void Encerrar_JaEncerradaOuExpirada_Conflito()
    {
        var encerrada = Aberta();
        encerrada.Encerrar(_staff, "Ana", MotivoEncerramentoSuporte.Manual, _agora);

        encerrada.Encerrar(_staff, "Ana", MotivoEncerramentoSuporte.Manual, _agora.AddMinutes(1)).Error!.Code.Should().Be(Error.Codigos.Conflito);
        Aberta().Encerrar(_staff, "Ana", MotivoEncerramentoSuporte.Manual, _agora.AddMinutes(60)).Error!.Code.Should().Be(Error.Codigos.Conflito);
        encerrada.EncerradaEm.Should().Be(_agora, "a segunda tentativa não muda nada");
    }
}
