using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.UnitTests.Domain.Identidade;

/// <summary>T008: Acesso (data-model.md <c>Acesso.*</c>, <c>AcessoUnidade</c>, <c>AcessoProduto</c>).</summary>
public sealed class AcessoTests
{
    private static readonly string[] ProdutosDeCliente = ["CRM", "TARSYSBOT"];
    private static readonly DateTimeOffset _agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _empresa = Guid.CreateVersion7();
    private static readonly Guid _loja1 = Guid.CreateVersion7();
    private static readonly Guid _loja2 = Guid.CreateVersion7();

    private static Pessoa ComEmail() => Pessoa.Criar("Ana", "ana@exemplo.test", false, _agora).Value;

    private static Pessoa SemEmail() => Pessoa.Criar("Beto", null, false, _agora).Value;

    private static Result<Acesso> Criar(Cargo cargo, Pessoa? pessoa = null, Guid[]? unidades = null, string[]? produtos = null) =>
        Acesso.Criar(pessoa ?? ComEmail(), _empresa, Usuario.Criar("ana").Value, cargo, unidades ?? [_loja1], produtos ?? ["CRM"], ProdutosDeCliente, _agora);

    [Fact]
    public void Criar_Colaborador_NascePendenteComUnidadesEProdutos()
    {
        var acesso = Criar(Cargo.Colaborador, SemEmail(), [_loja1, _loja2, _loja1], ["CRM", "TARSYSBOT"]).Value;

        acesso.Situacao.Should().Be(SituacaoAcesso.Pendente);
        acesso.EmpresaId.Should().Be(_empresa);
        acesso.Usuario.Should().Be("ana");
        acesso.Unidades.Should().BeEquivalentTo([_loja1, _loja2]);
        acesso.Produtos.Should().BeEquivalentTo(["CRM", "TARSYSBOT"]);
        acesso.TodasAsUnidades.Should().BeFalse();
        acesso.CriadoEm.Should().Be(_agora);
    }

    [Theory]
    [InlineData(Cargo.Gerente)]
    [InlineData(Cargo.Colaborador)]
    public void Criar_SemUnidadeParaGerenteOuColaborador_Validacao(Cargo cargo) =>
        Criar(cargo, unidades: []).Error!.Campos.Should().ContainKey("unidades");

    [Fact]
    public void Criar_Administrador_ValeTodasAsUnidadesEIgnoraALista()
    {
        var acesso = Criar(Cargo.Administrador, unidades: [_loja1]).Value;

        acesso.TodasAsUnidades.Should().BeTrue();
        acesso.Unidades.Should().BeEmpty();
    }

    [Fact]
    public void Criar_PrivilegiadoSemEmail_Validacao() =>
        Criar(Cargo.Gerente, SemEmail()).Error!.Campos.Should().ContainKey("email");

    [Fact]
    public void Criar_Staff_SoComBackoffice()
    {
        var staff = Criar(Cargo.StaffTarsys, produtos: ["BACKOFFICE"]).Value;
        staff.Produtos.Should().Equal("BACKOFFICE");
        staff.TodasAsUnidades.Should().BeTrue();

        Criar(Cargo.StaffTarsys, produtos: ["CRM"]).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
        Criar(Cargo.StaffTarsys, produtos: []).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);
    }

    [Theory]
    [InlineData("BACKOFFICE")]
    [InlineData("XYZ")]
    public void Criar_ClienteComProdutoForaDaListaPassada_RegraNegocio(string produto) =>
        Criar(Cargo.Colaborador, SemEmail(), produtos: [produto]).Error!.Code.Should().Be(Error.Codigos.RegraNegocio);

    [Fact]
    public void Transicoes_PendenteAtivoDesativadoReativado()
    {
        var acesso = Criar(Cargo.Colaborador, SemEmail()).Value;

        acesso.Ativar(_agora).IsSuccess.Should().BeTrue();
        acesso.Situacao.Should().Be(SituacaoAcesso.Ativo);
        acesso.Ativar(_agora).Error!.Code.Should().Be(Error.Codigos.Conflito);

        acesso.Desativar(_agora).IsSuccess.Should().BeTrue();
        acesso.Situacao.Should().Be(SituacaoAcesso.Desativado);
        acesso.RevogacaoPendente.Should().BeTrue();
        acesso.Desativar(_agora).Error!.Code.Should().Be(Error.Codigos.Conflito);

        acesso.Reativar(pessoaTemSenha: true, _agora).IsSuccess.Should().BeTrue();
        acesso.Situacao.Should().Be(SituacaoAcesso.Ativo);
        acesso.Reativar(true, _agora).Error!.Code.Should().Be(Error.Codigos.Conflito);
    }

    [Fact]
    public void Reativar_PessoaSemSenha_VoltaPendente()
    {
        var acesso = Criar(Cargo.Colaborador, SemEmail()).Value;
        acesso.Desativar(_agora);

        acesso.Reativar(pessoaTemSenha: false, _agora);

        acesso.Situacao.Should().Be(SituacaoAcesso.Pendente);
    }

    [Fact]
    public void Desativar_Pendente_Desativa() =>
        Criar(Cargo.Colaborador, SemEmail()).Value.Desativar(_agora).IsSuccess.Should().BeTrue();

    [Fact]
    public void Alterar_CargoUnidadesOuProdutos_PedeRevogacao()
    {
        var acesso = Criar(Cargo.Colaborador, SemEmail()).Value;
        acesso.RevogacaoPendente.Should().BeFalse();

        var resultado = acesso.Alterar(ComEmail(), Cargo.Gerente, [_loja2], ["CRM"], ProdutosDeCliente, _agora.AddHours(1));

        resultado.IsSuccess.Should().BeTrue();
        acesso.Cargo.Should().Be(Cargo.Gerente);
        acesso.Unidades.Should().Equal(_loja2);
        acesso.AlteradoEm.Should().Be(_agora.AddHours(1));
        acesso.RevogacaoPendente.Should().BeTrue();
    }

    [Fact]
    public void Alterar_SemMudanca_NaoPedeRevogacao()
    {
        var acesso = Criar(Cargo.Colaborador, SemEmail(), [_loja1], ["CRM"]).Value;

        acesso.Alterar(SemEmail(), Cargo.Colaborador, [_loja1], ["CRM"], ProdutosDeCliente, _agora).IsSuccess.Should().BeTrue();

        acesso.RevogacaoPendente.Should().BeFalse();
    }

    [Fact]
    public void Alterar_ParaGerenteSemEmail_Validacao() =>
        Criar(Cargo.Colaborador, SemEmail()).Value.Alterar(SemEmail(), Cargo.Gerente, [_loja1], ["CRM"], ProdutosDeCliente, _agora)
            .Error!.Campos.Should().ContainKey("email");

    [Theory]
    [InlineData(Cargo.StaffTarsys, true)]
    [InlineData(Cargo.Administrador, true)]
    [InlineData(Cargo.Gerente, true)]
    [InlineData(Cargo.Colaborador, false)]
    public void Cargo_Privilegiado(Cargo cargo, bool privilegiado) => cargo.Privilegiado().Should().Be(privilegiado);
}
