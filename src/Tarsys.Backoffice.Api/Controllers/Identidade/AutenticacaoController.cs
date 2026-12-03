using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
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
    private static readonly TimeSpan _intervaloReenvio = TimeSpan.FromSeconds(60);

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
            situacao.CodigoEmpresa, situacao.EmailMascarado,
            situacao.TamanhoMinimoSenha is { } minimo ? new RegrasSenhaResponse(minimo, SituacaoSessao.TamanhoMaximoSenha) : null, csrf!));
    }

    [HttpPost("entrar")]
    [ExigeCsrf]
    public async Task<IActionResult> Entrar(EntrarRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new EntrarCommand(request.CodigoEmpresa ?? string.Empty, request.Usuario ?? string.Empty,
            request.Senha ?? string.Empty), ct);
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
        return Ok(new EtapaResponse(entrada.Etapa ?? "Concluido", entrada.EmailMascarado,
            entrada.EmailMascarado is null ? null : (int)_intervaloReenvio.TotalSeconds));
    }

    [HttpPost("codigo")]
    [ExigeCsrf]
    public async Task<IActionResult> Codigo(CodigoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await SessaoLoginCookie.SessaoIdAsync(HttpContext) is not { } sessaoId)
        {
            return SemSessao();
        }

        var resultado = await dispatcher.Send(new ConfirmarCodigoCommand(sessaoId, request.Codigo ?? string.Empty), ct);
        if (!resultado.IsSuccess)
        {
            return this.ToHttp(resultado);
        }

        return resultado.Value.Recusado
            ? this.ToHttp(Result<Unit>.Failure(new Error(Error.Codigos.CodigoInvalido, "Código incorreto ou vencido.")))
            : Ok(new EtapaResponse(resultado.Value.Etapa ?? "Concluido", null, null));
    }

    [HttpPost("codigo/reenviar")]
    [ExigeCsrf]
    public async Task<IActionResult> ReenviarCodigo(CancellationToken ct)
    {
        if (await SessaoLoginCookie.SessaoIdAsync(HttpContext) is not { } sessaoId)
        {
            return SemSessao();
        }

        var resultado = await dispatcher.Send(new ReenviarCodigoCommand(sessaoId), ct);
        if (!resultado.IsSuccess)
        {
            return this.ToHttp(resultado);
        }

        if (resultado.Value.EsperaSegundos > 0)
        {
            Response.Headers.RetryAfter = resultado.Value.EsperaSegundos.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return this.ToHttp(Result<Unit>.Failure(new Error(Error.Codigos.MuitasTentativas,
                $"Espere {resultado.Value.EsperaSegundos} segundos para pedir outro código.")));
        }

        return Accepted();
    }

    [HttpPost("convite")]
    [ExigeCsrf]
    public async Task<IActionResult> Convite(TokenRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Query(new ConsultarConviteQuery(request.Token ?? string.Empty), ct);
        return resultado.IsSuccess
            ? Ok(new ConviteResponse(resultado.Value.Nome, resultado.Value.Usuario, resultado.Value.CodigoEmpresa,
                new RegrasSenhaResponse(resultado.Value.TamanhoMinimoSenha, resultado.Value.TamanhoMaximoSenha), resultado.Value.ValidaAte))
            : this.ToHttp(resultado);
    }

    [HttpPost("ativar")]
    [ExigeCsrf]
    public async Task<IActionResult> Ativar(AtivarRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new AtivarCommand(request.Token ?? string.Empty, request.NovaSenha ?? string.Empty), ct));
    }

    /// <summary>
    /// Tempo mínimo de resposta do esqueci a senha: o caminho de quem existe (gera link e enfileira e-mail) é mais lento,
    /// e o tempo não pode denunciar se o acesso existe (revisão da 003, T079). Relógio real, não o <c>TimeProvider</c>.
    /// </summary>
    internal static readonly TimeSpan TempoMinimoEsqueciSenha = TimeSpan.FromMilliseconds(300);

    /// <summary>Esqueci a senha (fluxo 06): 202 sempre, exista ou não o acesso, sempre em pelo menos 300 ms.</summary>
    [HttpPost("esqueci-senha")]
    [ExigeCsrf]
    public async Task<IActionResult> EsqueciSenha(EsqueciSenhaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var inicio = System.Diagnostics.Stopwatch.GetTimestamp();
        var resultado = await dispatcher.Send(new EsqueciSenhaCommand(request.CodigoEmpresa ?? string.Empty, request.Usuario ?? string.Empty), ct);
        var restante = TempoMinimoEsqueciSenha - System.Diagnostics.Stopwatch.GetElapsedTime(inicio);
        if (restante > TimeSpan.Zero)
        {
            await Task.Delay(restante, ct);
        }

        return resultado.IsSuccess ? Accepted() : this.ToHttp(resultado);
    }

    [HttpPost("redefinir-senha")]
    [ExigeCsrf]
    public async Task<IActionResult> RedefinirSenha(AtivarRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new RedefinirSenhaCommand(request.Token ?? string.Empty, request.NovaSenha ?? string.Empty), ct));
    }

    [HttpPost("trocar-senha")]
    [ExigeCsrf]
    public async Task<IActionResult> TrocarSenha(TrocarSenhaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await SessaoLoginCookie.SessaoIdAsync(HttpContext) is not { } sessaoId)
        {
            return SemSessao();
        }

        var resultado = await dispatcher.Send(new TrocarSenhaCommand(sessaoId, request.SenhaAtual, request.NovaSenha ?? string.Empty), ct);
        return resultado.IsSuccess ? Ok(new EtapaResponse(resultado.Value.Etapa ?? "Concluido", null, null)) : this.ToHttp(resultado);
    }

    [HttpPost("sair")]
    [ExigeCsrf]
    public async Task<IActionResult> Sair(CancellationToken ct)
    {
        var resultado = await dispatcher.Send(new EncerrarSessaoCommand(await SessaoLoginCookie.SessaoIdAsync(HttpContext)), ct);
        await HttpContext.SignOutAsync(SessaoLoginCookie.Esquema);
        return this.ToNoContent(resultado);
    }

    private IActionResult SemSessao() =>
        this.ToHttp(Result<Unit>.Failure(new Error(Error.Codigos.NaoAutorizado, "Sessão de login vencida. Entre de novo.")));
}

public sealed record EntrarRequest(string? CodigoEmpresa, string? Usuario, string? Senha);

public sealed record CodigoRequest(string? Codigo);

public sealed record TokenRequest(string? Token);

public sealed record AtivarRequest(string? Token, string? NovaSenha);

public sealed record EsqueciSenhaRequest(string? CodigoEmpresa, string? Usuario);

public sealed record TrocarSenhaRequest(string? SenhaAtual, string? NovaSenha);

public sealed record RegrasSenhaResponse(int TamanhoMinimo, int TamanhoMaximo);

public sealed record ConviteResponse(string Nome, string Usuario, string CodigoEmpresa, RegrasSenhaResponse RegrasSenha, DateTimeOffset ValidaAte);

/// <summary><c>EmailMascarado</c> e <c>ReenvioEmSegundos</c> só na etapa <c>CodigoEmail</c>.</summary>
public sealed record EtapaResponse(string Etapa, string? EmailMascarado, int? ReenvioEmSegundos);

public sealed record SessaoResponse(bool Autenticado, string? Etapa, string? Nome, string? Usuario, string? CodigoEmpresa,
    string? EmailMascarado, RegrasSenhaResponse? RegrasSenha, string Csrf);
