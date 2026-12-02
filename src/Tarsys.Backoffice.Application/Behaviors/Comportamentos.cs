using System.Diagnostics;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Behaviors;

/// <summary>Registra nome do caso de uso, duração e o código em caso de falha. Nunca o conteúdo (Art. XI).
/// O registro em si fica na Infrastructure (porta <see cref="IRegistroCasoDeUso"/>).</summary>
public sealed class LogComportamento<TRequest, TResult>(IRegistroCasoDeUso registro) : IComportamento<TRequest, TResult>
{
    public async Task<Result<TResult>> Handle(TRequest request, Func<Task<Result<TResult>>> proximo, CancellationToken ct)
    {
        var nome = typeof(TRequest).Name;
        var inicio = Stopwatch.GetTimestamp();
        var resultado = await proximo().ConfigureAwait(false);
        var ms = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;

        if (resultado.IsSuccess)
        {
            registro.Concluido(nome, ms);
        }
        else
        {
            registro.Falhou(nome, resultado.Error!.Code, ms);
        }

        return resultado;
    }
}

/// <summary>Executa todos os validadores do request; falha vira <c>VALIDACAO</c> com os campos.</summary>
public sealed class ValidacaoComportamento<TRequest, TResult>(IEnumerable<IValidator<TRequest>> validadores)
    : IComportamento<TRequest, TResult>
{
    public async Task<Result<TResult>> Handle(TRequest request, Func<Task<Result<TResult>>> proximo, CancellationToken ct)
    {
        var falhas = new List<FluentValidation.Results.ValidationFailure>();
        foreach (var validador in validadores)
        {
            var resultado = await validador.ValidateAsync(request, ct).ConfigureAwait(false);
            falhas.AddRange(resultado.Errors);
        }

        if (falhas.Count == 0)
        {
            return await proximo().ConfigureAwait(false);
        }

        var campos = falhas
            .GroupBy(f => NomeDoCampo(f.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());
        return Error.Validacao(campos);
    }

    /// <summary>Nome do campo como o front vê no JSON: camelCase em cada parte (<c>Contato.Email</c> → <c>contato.email</c>).</summary>
    private static string NomeDoCampo(string propriedade) =>
        string.Join('.', propriedade.Split('.').Select(parte =>
            string.IsNullOrEmpty(parte) ? parte : char.ToLowerInvariant(parte[0]) + parte[1..]));
}

/// <summary>Só para commands: abre a transação, confirma no sucesso e desfaz na falha ou exceção.</summary>
public sealed class TransacaoComportamento<TRequest, TResult>(IUnidadeDeTrabalho unidadeDeTrabalho)
    : IComportamento<TRequest, TResult>
{
    private static readonly bool _ehComando = typeof(TRequest).GetInterfaces()
        .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommand<>));

    public async Task<Result<TResult>> Handle(TRequest request, Func<Task<Result<TResult>>> proximo, CancellationToken ct)
    {
        if (!_ehComando)
        {
            return await proximo().ConfigureAwait(false);
        }

        await unidadeDeTrabalho.IniciarAsync(ct).ConfigureAwait(false);
        Result<TResult> resultado;
        try
        {
            resultado = await proximo().ConfigureAwait(false);
        }
        catch
        {
            await unidadeDeTrabalho.DesfazerAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        if (resultado.IsSuccess)
        {
            if (await unidadeDeTrabalho.ConfirmarAsync(ct).ConfigureAwait(false) is { } erro)
            {
                return erro;
            }
        }
        else
        {
            await unidadeDeTrabalho.DesfazerAsync(ct).ConfigureAwait(false);
        }

        return resultado;
    }
}
