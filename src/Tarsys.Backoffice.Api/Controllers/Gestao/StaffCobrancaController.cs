using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Cobranca;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>Preços, extras e mensalidade das licenças (spec 008, US1; contrato em cobranca-api.openapi.yaml).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1")]
public sealed class StaffCobrancaController(IDispatcher dispatcher) : ControllerBase
{
    [HttpPut("planos/{id:guid}/preco")]
    public async Task<IActionResult> DefinirPreco(Guid id, PrecoPlanoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new DefinirPrecoPlanoCommand(id, request.PrecoMensal, request.Versao ?? string.Empty), ct));
    }

    [HttpGet("produtos/{produto}/precos-extras")]
    public async Task<IActionResult> Extras(string produto, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ObterPrecosExtrasQuery(produto), ct));

    [HttpPut("produtos/{produto}/precos-extras")]
    public async Task<IActionResult> SubstituirExtras(string produto, CatalogoExtrasRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new SubstituirPrecosExtrasCommand(produto,
            [.. (request.Itens ?? []).Select(i => new ItemPrecoExtraEntrada(i.Tipo, i.Item, i.PrecoUnitario))], request.Versao), ct));
    }

    [HttpPut("licencas/{id:guid}/isencao")]
    public async Task<IActionResult> Isentar(Guid id, IsencaoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new IsentarLicencaCommand(id, request.Motivo, request.Ate), ct));
    }

    [HttpDelete("licencas/{id:guid}/isencao")]
    public async Task<IActionResult> RemoverIsencao(Guid id, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new RemoverIsencaoCommand(id), ct));

    [HttpPost("licencas/{id:guid}/cobranca/iniciar")]
    public async Task<IActionResult> IniciarCobranca(Guid id, IniciarCobrancaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new IniciarCobrancaCommand(id, request.PrimeiroVencimento), ct));
    }

    [HttpGet("licencas/{id:guid}/mensalidade")]
    public async Task<IActionResult> Mensalidade(Guid id, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new PreviaMensalidadeQuery(id), ct));
}

public sealed record IniciarCobrancaRequest(DateOnly? PrimeiroVencimento);

public sealed record PrecoPlanoRequest(long? PrecoMensal, string? Versao);

public sealed record ItemExtraRequest(string? Tipo, string? Item, long? PrecoUnitario);

public sealed record CatalogoExtrasRequest(IReadOnlyList<ItemExtraRequest>? Itens, string? Versao);

public sealed record IsencaoRequest(string? Motivo, DateOnly? Ate);
