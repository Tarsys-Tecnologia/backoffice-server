using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Features.Configuracao;
using Tarsys.Backoffice.Application.Identidade.Features.Oidc;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Api.Controllers.Integracao;

/// <summary>
/// Configuração da empresa para o serviço de um produto (spec 004, US1; contracts/configuracao-api.openapi.yaml):
/// ETag fraco igual a <c>versao</c> e 304 quando o <c>If-None-Match</c> bate.
/// </summary>
[ApiController]
[Authorize(Policy = ServicoConfiguracao.Politica)]
[Route("api/v1/tenants/{tenantId:guid}/configuracao")]
public sealed class ConfiguracaoController(IDispatcher dispatcher, ICatalogoProdutos catalogo, IClientesProduto clientes) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obter(Guid tenantId, [FromQuery] string? produto, CancellationToken ct)
    {
        // Produto conhecido de outro serviço: 403 antes de ler (FR-002). Ausente ou desconhecido: 400 pelo validator.
        if (await catalogo.DeClienteAsync(produto, ct)
            && produto != clientes.ProdutoDoServico(ServicoConfiguracao.ClienteDe(User) ?? string.Empty))
        {
            return this.ToHttp(Result<ConfiguracaoDto>.Failure(
                new Error(Error.Codigos.Proibido, "Este serviço não lê a configuração deste produto.")));
        }

        var resultado = await dispatcher.Query(new ObterConfiguracaoQuery(tenantId, produto), ct);
        if (!resultado.IsSuccess)
        {
            return this.ToHttp(resultado);
        }

        var etag = EntityTagHeaderValue.Parse(resultado.Value.Versao);
        Response.Headers.ETag = etag.ToString();
        return Bate(etag) ? StatusCode(StatusCodes.Status304NotModified) : Ok(resultado.Value);
    }

    /// <summary>Comparação fraca com cada tag do <c>If-None-Match</c>, ou <c>*</c> (RFC 9110 §13.1.2).</summary>
    private bool Bate(EntityTagHeaderValue etag) =>
        EntityTagHeaderValue.TryParseList(Request.Headers.IfNoneMatch, out var tags)
        && tags.Any(t => t.Equals(EntityTagHeaderValue.Any) || t.Compare(etag, useStrongComparison: false));
}
