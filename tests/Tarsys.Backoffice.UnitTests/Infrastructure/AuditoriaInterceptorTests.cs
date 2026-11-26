using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Interceptors;

namespace Tarsys.Backoffice.UnitTests.Infrastructure;

/// <summary>FR-008 e edge cases: campos sensíveis fora do antes/depois; nada gravado sem alteração.</summary>
public sealed class AuditoriaInterceptorTests
{
    private sealed class Pessoa
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Nome { get; set; } = string.Empty;
        public string HashSenha { get; set; } = string.Empty;
    }

    private sealed class ContextoTeste(DbContextOptions<ContextoTeste> options) : ContextoDeModulo(options)
    {
        public DbSet<Pessoa> Pessoas => Set<Pessoa>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<Pessoa>(e =>
            {
                e.ToTable("Pessoa", "teste");
                e.Property(x => x.HashSenha).Sensivel();
            });
        }
    }

    private static (ContextoTeste Contexto, AuditoriaInterceptor Interceptor) Montar()
    {
        var usuario = Substitute.For<IUsuarioAtual>();
        usuario.Nome.Returns("sistema");
        var correlacao = Substitute.For<ICorrelacao>();
        correlacao.Id.Returns("corr-1");
        var interceptor = new AuditoriaInterceptor(usuario, correlacao, new FakeTimeProvider(DateTimeOffset.Parse("2026-12-01T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture)));
        var options = new DbContextOptionsBuilder<ContextoTeste>()
            .UseNpgsql("Host=nao-conecta;Database=x")
            .Options;
        return (new ContextoTeste(options), interceptor);
    }

    [Fact]
    public void CriarRegistros_EntidadeComCampoSensivel_ExcluiOCampoDoDepois()
    {
        var (contexto, interceptor) = Montar();
        contexto.Pessoas.Add(new Pessoa { Nome = "Ana", HashSenha = "segredo-que-nao-pode-vazar" });

        var registros = interceptor.CriarRegistros(contexto);

        registros.Should().ContainSingle();
        registros[0].Acao.Should().Be("Criado");
        registros[0].Depois.Should().Contain("Ana").And.NotContain("HashSenha").And.NotContain("segredo-que-nao-pode-vazar");
        registros[0].CorrelationId.Should().Be("corr-1");
        registros[0].UsuarioNome.Should().Be("sistema");
    }

    [Fact]
    public void CriarRegistros_EntidadeAlterada_GuardaAntesEDepoisSemSensivel()
    {
        var (contexto, interceptor) = Montar();
        var pessoa = new Pessoa { Nome = "Ana", HashSenha = "h1" };
        contexto.Attach(pessoa);
        pessoa.Nome = "Ana Maria";
        pessoa.HashSenha = "h2";

        var registros = interceptor.CriarRegistros(contexto);

        registros.Should().ContainSingle();
        registros[0].Acao.Should().Be("Alterado");
        registros[0].Antes.Should().Contain("\"Ana\"").And.NotContain("h1");
        registros[0].Depois.Should().Contain("Ana Maria").And.NotContain("h2");
    }

    [Fact]
    public void CriarRegistros_SemAlteracao_NaoGeraNada()
    {
        var (contexto, interceptor) = Montar();
        contexto.Attach(new Pessoa { Nome = "Ana" });

        interceptor.CriarRegistros(contexto).Should().BeEmpty();
    }
}
