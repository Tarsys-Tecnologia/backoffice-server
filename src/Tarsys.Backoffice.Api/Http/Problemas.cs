using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Middlewares;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Http;

/// <summary>
/// Monta ProblemDetails no formato de <c>docs/front/00-referencia-comum.md</c> §5:
/// <c>type</c>, <c>title</c>, <c>status</c>, <c>instance</c>, <c>code</c>, <c>correlationId</c> e <c>errors</c> (em VALIDACAO e em
/// todo erro com campos, como o <c>LIMITE_LICENCA_ATINGIDO</c> da spec 007).
/// </summary>
public static class Problemas
{
    private static readonly Dictionary<string, (int Status, string Titulo)> _catalogo = new(StringComparer.Ordinal)
    {
        [Error.Codigos.Validacao] = (StatusCodes.Status400BadRequest, "Dados inválidos"),
        [Error.Codigos.NaoAutorizado] = (StatusCodes.Status401Unauthorized, "Não autorizado"),
        [Error.Codigos.Proibido] = (StatusCodes.Status403Forbidden, "Proibido"),
        [Error.Codigos.NaoEncontrado] = (StatusCodes.Status404NotFound, "Não encontrado"),
        [Error.Codigos.Conflito] = (StatusCodes.Status409Conflict, "Conflito"),
        [Error.Codigos.CodigoEmpresaDuplicado] = (StatusCodes.Status409Conflict, "Código da empresa já existe"),
        [Error.Codigos.RegraNegocio] = (StatusCodes.Status422UnprocessableEntity, "Regra de negócio"),
        [Error.Codigos.CredenciaisInvalidas] = (StatusCodes.Status401Unauthorized, "Credenciais inválidas"),
        [Error.Codigos.CodigoInvalido] = (StatusCodes.Status401Unauthorized, "Código inválido"),
        [Error.Codigos.MuitasTentativas] = (StatusCodes.Status429TooManyRequests, "Muitas tentativas"),
        [Error.Codigos.LinkInvalido] = (StatusCodes.Status410Gone, "Link inválido"),
        [Error.Codigos.UsuarioDuplicado] = (StatusCodes.Status409Conflict, "Usuário já existe"),
        [Error.Codigos.CargoNaoPermitido] = (StatusCodes.Status403Forbidden, "Cargo não permitido"),
        [Error.Codigos.ParametroForaDaFaixa] = (StatusCodes.Status422UnprocessableEntity, "Parâmetro fora da faixa"),
        [Error.Codigos.LimiteLicencaAtingido] = (StatusCodes.Status422UnprocessableEntity, "Limite da licença atingido"),
        [Error.Codigos.GatewayIndisponivel] = (StatusCodes.Status503ServiceUnavailable, "Meio de pagamento indisponível"),
        [Error.Codigos.ErroInterno] = (StatusCodes.Status500InternalServerError, "Erro interno"),
    };

    public static int StatusDe(string code) =>
        _catalogo.TryGetValue(code, out var item) ? item.Status : StatusCodes.Status422UnprocessableEntity;

    public static ProblemDetails Criar(HttpContext context, Error erro)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(erro);
        var (status, titulo) = _catalogo.TryGetValue(erro.Code, out var item)
            ? item
            : (StatusCodes.Status422UnprocessableEntity, erro.Code);

        var problema = new ProblemDetails
        {
            Type = $"https://tarsys.com.br/erros/{erro.Code}",
            Title = titulo,
            Status = status,
            Detail = erro.Code == Error.Codigos.ErroInterno ? null : erro.Message,
            Instance = context.Request.Path,
        };
        problema.Extensions["code"] = erro.Code;
        problema.Extensions["correlationId"] = context.Items[CorrelacaoMiddleware.ChaveItem] as string ?? context.TraceIdentifier;
        if (erro.Code == Error.Codigos.Validacao || erro.Campos.Count > 0)
        {
            problema.Extensions["errors"] = erro.Campos;
        }

        return problema;
    }
}
