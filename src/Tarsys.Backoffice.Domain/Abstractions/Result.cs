namespace Tarsys.Backoffice.Domain.Abstractions;

/// <summary>Resultado de uma operação: sucesso com valor ou falha com <see cref="Error"/>.</summary>
public class Result
{
    protected Result(bool isSuccess, Error? error) => (IsSuccess, Error) = (isSuccess, error);

    public bool IsSuccess { get; }

    public Error? Error { get; }
}

/// <inheritdoc />
public sealed class Result<T> : Result
{
    private readonly T? _value;

    private Result(bool isSuccess, T? value, Error? error) : base(isSuccess, error) => _value = value;

    /// <summary>Valor do sucesso. Ler o valor de uma falha é erro de programação.</summary>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Resultado de falha ({Error!.Code}) não tem valor.");

    public static Result<T> Success(T value) => new(true, value, null);

    public static Result<T> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(false, default, error);
    }

    public static implicit operator Result<T>(Error error) => Failure(error);
}

/// <summary>Retorno vazio de um command que não devolve dado.</summary>
public readonly record struct Unit
{
    public static readonly Unit Value;
}
