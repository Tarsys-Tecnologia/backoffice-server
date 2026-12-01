using AwesomeAssertions;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Tarsys.Backoffice.Application;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.UnitTests.Application;

public sealed class DispatcherTests
{
    public sealed record ComandoTeste(string Nome) : ICommand<string>;
    public sealed record ConsultaTeste(int Numero) : IQuery<int>;

    public sealed class ComandoTesteHandler(List<string> registro) : ICommandHandler<ComandoTeste, string>
    {
        public Task<Result<string>> Handle(ComandoTeste command, CancellationToken ct)
        {
            registro.Add("handler");
            return Task.FromResult(Result<string>.Success($"ok:{command.Nome}"));
        }
    }

    public sealed class ConsultaTesteHandler(List<string> registro) : IQueryHandler<ConsultaTeste, int>
    {
        public Task<Result<int>> Handle(ConsultaTeste query, CancellationToken ct)
        {
            registro.Add("handler");
            return Task.FromResult(Result<int>.Success(query.Numero * 2));
        }
    }

    public sealed class ComandoTesteValidator : AbstractValidator<ComandoTeste>
    {
        public ComandoTesteValidator() => RuleFor(x => x.Nome).NotEmpty();
    }

    private sealed class UnidadeDeTrabalhoFalsa(List<string> registro) : IUnidadeDeTrabalho
    {
        public Task IniciarAsync(CancellationToken ct) { registro.Add("transacao:inicio"); return Task.CompletedTask; }
        public Task<Error?> ConfirmarAsync(CancellationToken ct) { registro.Add("transacao:commit"); return Task.FromResult<Error?>(null); }
        public Task DesfazerAsync(CancellationToken ct) { registro.Add("transacao:rollback"); return Task.CompletedTask; }
    }

    private static (IDispatcher Dispatcher, List<string> Registro) Montar()
    {
        var registro = new List<string>();
        var services = new ServiceCollection();
        services.AddSingleton(registro);
        services.AddSingleton(Substitute.For<IRegistroCasoDeUso>());
        services.AddSingleton<IUnidadeDeTrabalho>(new UnidadeDeTrabalhoFalsa(registro));
        services.AddSingleton(Substitute.For<IUsuarioAtual>());
        services.AddApplication(typeof(DispatcherTests).Assembly);
        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<IDispatcher>(), registro);
    }

    [Fact]
    public async Task Send_ComandoValido_PassaPelaTransacaoEChegaAoHandler()
    {
        var (dispatcher, registro) = Montar();

        var resultado = await dispatcher.Send(new ComandoTeste("a"), CancellationToken.None);

        resultado.Value.Should().Be("ok:a");
        registro.Should().Equal("transacao:inicio", "handler", "transacao:commit");
    }

    [Fact]
    public async Task Send_ComandoInvalido_RetornaVALIDACAOSemAbrirTransacaoNemChamarHandler()
    {
        var (dispatcher, registro) = Montar();

        var resultado = await dispatcher.Send(new ComandoTeste(""), CancellationToken.None);

        resultado.IsSuccess.Should().BeFalse();
        resultado.Error!.Code.Should().Be(Error.Codigos.Validacao);
        resultado.Error.Campos.Should().ContainKey("nome");
        registro.Should().BeEmpty();
    }

    [Fact]
    public async Task Query_NaoAbreTransacao()
    {
        var (dispatcher, registro) = Montar();

        var resultado = await dispatcher.Query(new ConsultaTeste(21), CancellationToken.None);

        resultado.Value.Should().Be(42);
        registro.Should().Equal("handler");
    }
}
