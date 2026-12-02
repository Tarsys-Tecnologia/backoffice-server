using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Controllers.Identidade;

/// <summary>API do front de login (spec 003; contracts/autenticacao-api.openapi.yaml; docs/front/02).</summary>
[ApiController]
[Route("api/v1/autenticacao")]
public sealed class AutenticacaoController(IDispatcher dispatcher, IAntiforgery antiforgery) : ControllerBase
{
    [HttpGet("sessao")]
    public async Task<IActionResult> Sessao(CancellationToken ct)
    {
        var sessaoId = await SessaoLoginCookie.SessaoIdAsync(HttpContext);
        var resultado = await dispatcher.Query(new ObterSessaoQuery(sessaoId), ct);
        if (!resultado.IsSuccess)
        {
            return this.ToHttp(resultado);
        }

        var situacao = resultado.Value;
        var csrf = antiforgery.GetAndStoreTokens(HttpContext).RequestToken;
        return Ok(new SessaoResponse(situacao.Autenticado, situacao.Etapa, situacao.Nome, situacao.Usuario,
            situacao.CodigoEmpresa, situacao.EmailMascarado, csrf!));
    }

    [HttpPost("entrar")]
    [ExigeCsrf]
    public async Task<IActionResult> Entrar(EntrarRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new EntrarCommand(request.CodigoEmpresa ?? string.Empty, request.Usuario ?? string.Empty,
            request.Senha ?? string.Empty, HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString()), ct);
        if (!resultado.IsSuccess)
        {
            return this.ToHttp(resultado);
        }

        if (resultado.Value is not { Recusado: false, SessaoId: { } sessaoId } entrada)
        {
            // Mesma resposta para qualquer motivo (FR-007); o motivo fica só no registro de autenticação.
            return this.ToHttp(Result<Unit>.Failure(new Error(Error.Codigos.CredenciaisInvalidas,
                "Código da empresa, usuário ou senha incorretos.")));
        }

        await SessaoLoginCookie.GravarAsync(HttpContext, sessaoId);
        return Ok(new EtapaResponse(entrada.Etapa ?? "Concluido"));
    }
}

public sealed record EntrarRequest(string? CodigoEmpresa, string? Usuario, string? Senha);

public sealed record EtapaResponse(string Etapa);

public sealed record SessaoResponse(bool Autenticado, string? Etapa, string? Nome, string? Usuario, string? CodigoEmpresa,
    string? EmailMascarado, string Csrf);
