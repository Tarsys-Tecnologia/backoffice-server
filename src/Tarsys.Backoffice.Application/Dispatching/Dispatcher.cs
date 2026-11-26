using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Dispatching;

/// <summary>Dispatcher CQRS próprio (ADR-0012 → ADR-0005 do CRM). Monta o pipeline com os comportamentos registrados.</summary>
public sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    private static readonly ConcurrentDictionary<(Type, Type), object> _executores = new();

    public Task<Result<TResult>> Send<TResult>(ICommand<TResult> command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var executor = (IExecutor<TResult>)_executores.GetOrAdd(
            (command.GetType(), typeof(TResult)),
            chave => Activator.CreateInstance(typeof(ExecutorComando<,>).MakeGenericType(chave.Item1, chave.Item2))!);
        return executor.Executar(command, services, ct);
    }

    public Task<Result<TResult>> Query<TResult>(IQuery<TResult> query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var executor = (IExecutor<TResult>)_executores.GetOrAdd(
            (query.GetType(), typeof(TResult)),
            chave => Activator.CreateInstance(typeof(ExecutorConsulta<,>).MakeGenericType(chave.Item1, chave.Item2))!);
        return executor.Executar(query, services, ct);
    }

    private interface IExecutor<TResult>
    {
        Task<Result<TResult>> Executar(object request, IServiceProvider services, CancellationToken ct);
    }

    private sealed class ExecutorComando<TCommand, TResult> : IExecutor<TResult>
        where TCommand : ICommand<TResult>
    {
        public Task<Result<TResult>> Executar(object request, IServiceProvider services, CancellationToken ct)
        {
            var command = (TCommand)request;
            var handler = services.GetRequiredService<ICommandHandler<TCommand, TResult>>();
            return Encadear(command, services, () => handler.Handle(command, ct), ct);
        }
    }

    private sealed class ExecutorConsulta<TQuery, TResult> : IExecutor<TResult>
        where TQuery : IQuery<TResult>
    {
        public Task<Result<TResult>> Executar(object request, IServiceProvider services, CancellationToken ct)
        {
            var query = (TQuery)request;
            var handler = services.GetRequiredService<IQueryHandler<TQuery, TResult>>();
            return Encadear(query, services, () => handler.Handle(query, ct), ct);
        }
    }

    private static Task<Result<TResult>> Encadear<TRequest, TResult>(
        TRequest request, IServiceProvider services, Func<Task<Result<TResult>>> handler, CancellationToken ct)
    {
        var comportamentos = services.GetServices<IComportamento<TRequest, TResult>>().Reverse();
        var proximo = handler;
        foreach (var comportamento in comportamentos)
        {
            var seguinte = proximo;
            proximo = () => comportamento.Handle(request, seguinte, ct);
        }

        return proximo();
    }
}
