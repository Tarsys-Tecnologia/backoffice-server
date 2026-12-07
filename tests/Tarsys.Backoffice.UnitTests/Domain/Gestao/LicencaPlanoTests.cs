using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>T005 (spec 007, research R3, R5): licença com plano do catálogo e exceção de módulo.</summary>
public sealed class LicencaPlanoTests
{
    private static readonly DateTimeOffset _agora = PlanoTests.Agora;

    private static Result<Licenca> Registrar(Plano plano, IReadOnlyDictionary<string, int>? limites = null) =>
        Licenca.Registrar(Guid.CreateVersion7(), PlanoTests.Bot, plano, StatusLicenca.Trial, _agora, null, limites, _agora);

    [Fact]
    public void Registrar_GuardaPlanoIdECodigo()
    {
        var plano = PlanoTests.Inicial();

        var licenca = Registrar(plano, new Dictionary<string, int> { [CatalogoLimites.MaxUsuarios] = 5 }).Value;

        licenca.PlanoId.Should().Be(plano.Id);
        licenca.Plano.Should().Be("BOT_INICIAL");
        licenca.LimitesSobrescritos.Should().BeEquivalentTo(new Dictionary<string, int> { ["MaxUsuarios"] = 5 });
        licenca.LimitesEfetivos(plano).Should().BeEquivalentTo(new Dictionary<string, int> { ["MaxUsuarios"] = 5 });
    }

    [Fact]
    public void Registrar_PlanoDeOutroProduto_ValidacaoNoPlano()
    {
        var doCrm = Plano.Criar(PlanoTests.Crm, "CRM_BASICO", "CRM básico", null, ["CRM.CORE"], ["CRM.CORE"], null, _agora).Value;

        var resultado = Registrar(doCrm);

        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey("plano");
    }

    [Fact]
    public void Registrar_PlanoArquivado_RegraNegocio()
    {
        var plano = PlanoTests.Inicial();
        plano.Arquivar(_agora);

        Registrar(plano).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Fact]
    public void Registrar_SobrescritaForaDoCatalogo_Validacao() =>
        Registrar(PlanoTests.Inicial(), new Dictionary<string, int> { ["MaxContatos"] = 1 }).Error!.Campos
            .Should().ContainKey("limites.MaxContatos");

    [Fact]
    public void Editar_TrocaDePlano_ArquivadoSoSeForOMesmo()
    {
        var atual = PlanoTests.Inicial();
        var licenca = Registrar(atual).Value;
        var outro = PlanoTests.Inicial(codigo: "BOT_PRO");
        atual.Arquivar(_agora);
        outro.Arquivar(_agora);

        licenca.Editar(atual, _agora.AddDays(30), new Dictionary<string, int>(), _agora).IsSuccess.Should().BeTrue("mesmo plano, arquivado");
        licenca.Editar(outro, null, null, _agora).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        licenca.PlanoId.Should().Be(atual.Id);

        outro.Reativar(_agora);
        licenca.Editar(outro, null, new Dictionary<string, int> { [CatalogoLimites.MaxUnidades] = 3 }, _agora.AddHours(1)).IsSuccess
            .Should().BeTrue();
        licenca.PlanoId.Should().Be(outro.Id);
        licenca.Plano.Should().Be("BOT_PRO");
        licenca.LimitesSobrescritos.Should().BeEquivalentTo(new Dictionary<string, int> { ["MaxUnidades"] = 3 });
    }

    [Fact]
    public void ModuloEmpresa_DesligarOCore_RegraNegocio()
    {
        var empresa = Guid.CreateVersion7();

        ModuloEmpresa.Definir(empresa, "BOT.CORE", ligado: false, _agora).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        ModuloEmpresa.Definir(empresa, "BOT.CORE", ligado: true, _agora).IsSuccess.Should().BeTrue();

        var excecao = ModuloEmpresa.Definir(empresa, "BOT.CAMPANHAS", ligado: true, _agora).Value;
        excecao.Alterar(ligado: false, _agora.AddHours(1)).IsSuccess.Should().BeTrue();
        excecao.Ligado.Should().BeFalse();
        excecao.AlteradoEm.Should().Be(_agora.AddHours(1));
    }
}
