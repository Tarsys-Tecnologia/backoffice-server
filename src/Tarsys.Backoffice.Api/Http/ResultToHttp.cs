using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Http;

/// <summary>Mapeia <see cref="Result{T}"/> para HTTP (padrão do CRM): 200, 201 + Location, 204 ou o status do <c>code</c>.</summary>
public static class ResultToHttp
{
    public static IActionResult ToHttp<T>(this ControllerBase controller, Result<T> resultado)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(resultado);
        return resultado.IsSuccess ? controller.Ok(resultado.Value) : Falha(controller, resultado.Error!);
    }

    public static IActionResult ToCreated<T>(this ControllerBase controller, Result<T> resultado, Func<T, string> location)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(resultado);
        ArgumentNullException.ThrowIfNull(location);
        return resultado.IsSuccess
            ? controller.Created(location(resultado.Value), resultado.Value)
            : Falha(controller, resultado.Error!);
    }

    public static IActionResult ToNoContent<T>(this ControllerBase controller, Result<T> resultado)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(resultado);
        return resultado.IsSuccess ? controller.NoContent() : Falha(controller, resultado.Error!);
    }

    private static ObjectResult Falha(ControllerBase controller, Error erro)
    {
        var problema = Problemas.Criar(controller.HttpContext, erro);
        return new ObjectResult(problema)
        {
            StatusCode = problema.Status,
            ContentTypes = { "application/problem+json" },
        };
    }
}
