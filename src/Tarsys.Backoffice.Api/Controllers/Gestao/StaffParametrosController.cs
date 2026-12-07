using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>Definições e valores de parâmetro dos produtos, pelo staff (spec 007, US5; contrato em planos-parametros-api.openapi.yaml).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/parametros")]
public sealed class StaffParametrosController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? produto, [FromQuery] string? modulo, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ListarDefinicoesQuery(produto, modulo), ct));

    [HttpPost]
    public async Task<IActionResult> Criar(DefinicaoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new CriarDefinicaoParametroCommand(request.Chave ?? string.Empty, request.Tipo ?? string.Empty,
            request.Modulo ?? string.Empty, Bruto(request.ValorPadrao), request.EscoposPermitidos ?? [], request.Descricao ?? string.Empty,
            request.Minimo, request.Maximo, request.ValoresPermitidos), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/parametros/{resultado.Value}", new { chave = resultado.Value })
            : this.ToHttp(resultado);
    }

    [HttpGet("{chave}")]
    public async Task<IActionResult> Obter(string chave, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ObterDefinicaoQuery(chave), ct));

    [HttpPut("{chave}")]
    public async Task<IActionResult> Editar(string chave, DefinicaoRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new EditarDefinicaoParametroCommand(chave, request.Tipo ?? string.Empty,
            request.Modulo ?? string.Empty, Bruto(request.ValorPadrao), request.EscoposPermitidos ?? [], request.Descricao ?? string.Empty,
            request.Minimo, request.Maximo, request.ValoresPermitidos), ct));
    }

    [HttpPut("{chave}/valores/planos/{planoId:guid}")]
    public async Task<IActionResult> ValorNoPlano(string chave, Guid planoId, ValorRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new DefinirValorParametroPlanoCommand(chave, planoId, Bruto(request.Valor)), ct));
    }

    [HttpDelete("{chave}/valores/planos/{planoId:guid}")]
    public async Task<IActionResult> RemoverDoPlano(string chave, Guid planoId, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new RemoverValorParametroCommand(chave, EscopoValor.Plano, planoId), ct));

    /// <summary>Também para os <c>auth.*</c> (só o staff chega aqui, Art. IV).</summary>
    [HttpPut("{chave}/valores/empresas/{empresaId:guid}")]
    public async Task<IActionResult> ValorNaEmpresa(string chave, Guid empresaId, ValorRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new DefinirValorParametroCommand(chave, empresaId, Bruto(request.Valor)), ct));
    }

    [HttpDelete("{chave}/valores/empresas/{empresaId:guid}")]
    public async Task<IActionResult> RemoverDaEmpresa(string chave, Guid empresaId, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new RemoverValorParametroCommand(chave, EscopoValor.Empresa, empresaId), ct));

    /// <summary>O valor como chegou (JSON); ausente ou <c>null</c> vira vazio e cai no validator (400).</summary>
    private static string Bruto(JsonElement? valor) =>
        valor is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } presente ? presente.GetRawText() : string.Empty;
}

public sealed record DefinicaoRequest(string? Chave, string? Tipo, string? Modulo, JsonElement? ValorPadrao, IReadOnlyList<string>? EscoposPermitidos,
    string? Descricao, decimal? Minimo, decimal? Maximo, IReadOnlyList<string>? ValoresPermitidos);

public sealed record ValorRequest(JsonElement? Valor);
