using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.CriarEmpresa;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.EditarEmpresa;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.MudarSituacaoEmpresa;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.Unidades;
using Tarsys.Backoffice.Application.Gestao.Features.Modulos;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros;

namespace Tarsys.Backoffice.Api.Controllers.Gestao;

/// <summary>Empresas clientes, operadas pelo staff da Tarsys (spec 002; contrato em staff-api.openapi.yaml).</summary>
[ApiController]
[AdministrativeAccess]
[Route("api/v1/empresas")]
public sealed class StaffEmpresasController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? busca, [FromQuery] string? status,
        [FromQuery] int pagina = 1, [FromQuery] int tamanhoPagina = 20, CancellationToken ct = default) =>
        this.ToHttp(await dispatcher.Query(new ListarEmpresasQuery(busca, status, pagina, tamanhoPagina), ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ObterEmpresaQuery(id), ct));

    [HttpPost]
    public async Task<IActionResult> Criar(CriarEmpresaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = new CriarEmpresaCommand(
            request.Codigo ?? string.Empty,
            request.Nome ?? string.Empty,
            request.NomeFantasia,
            request.Documento,
            request.Contato,
            request.FusoHorario,
            request.Segmento,
            request.Unidades?.Select(u => u.Nome ?? string.Empty).ToList() ?? []);
        var resultado = await dispatcher.Send(command, ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/empresas/{resultado.Value}", new IdCriado(resultado.Value))
            : this.ToHttp(resultado);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Editar(Guid id, EditarEmpresaRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        // O código não está no request: se vier no corpo, é ignorado (FR-004).
        return this.ToNoContent(await dispatcher.Send(new EditarEmpresaCommand(id, request.Nome ?? string.Empty,
            request.NomeFantasia, request.Documento, request.Contato, request.FusoHorario, request.Segmento,
            request.Versao ?? string.Empty), ct));
    }

    [HttpPost("{id:guid}/unidades")]
    public async Task<IActionResult> IncluirUnidade(Guid id, NomeUnidadeRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resultado = await dispatcher.Send(new IncluirUnidadeCommand(id, request.Nome ?? string.Empty), ct);
        return resultado.IsSuccess
            ? Created($"/api/v1/empresas/{id}/unidades/{resultado.Value}", new IdCriado(resultado.Value))
            : this.ToHttp(resultado);
    }

    [HttpPut("{id:guid}/unidades/{unidadeId:guid}")]
    public async Task<IActionResult> RenomearUnidade(Guid id, Guid unidadeId, NomeUnidadeRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new RenomearUnidadeCommand(id, unidadeId, request.Nome ?? string.Empty), ct));
    }

    [HttpPost("{id:guid}/unidades/{unidadeId:guid}/desativar")]
    public async Task<IActionResult> DesativarUnidade(Guid id, Guid unidadeId, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new MudarUnidadeCommand(id, unidadeId, AcaoUnidade.Desativar), ct));

    [HttpPost("{id:guid}/unidades/{unidadeId:guid}/reativar")]
    public async Task<IActionResult> ReativarUnidade(Guid id, Guid unidadeId, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new MudarUnidadeCommand(id, unidadeId, AcaoUnidade.Reativar), ct));

    /// <summary>Desativa a empresa: sessões de todos os acessos caem e os produtos são avisados (spec 004, US5).</summary>
    [HttpPost("{id:guid}/desativar")]
    public async Task<IActionResult> Desativar(Guid id, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new MudarSituacaoEmpresaCommand(id, AcaoEmpresa.Desativar), ct));

    /// <summary>Reativa a empresa; acessos, cargos e senhas ficam como estavam (spec 004, US5).</summary>
    [HttpPost("{id:guid}/reativar")]
    public async Task<IActionResult> Reativar(Guid id, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new MudarSituacaoEmpresaCommand(id, AcaoEmpresa.Reativar), ct));

    /// <summary>Módulos do produto na empresa, com a situação efetiva e a origem (spec 007, FR-012).</summary>
    [HttpGet("{id:guid}/modulos")]
    public async Task<IActionResult> Modulos(Guid id, [FromQuery] string? produto, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ListarModulosEmpresaQuery(id, produto ?? string.Empty), ct));

    /// <summary>Parâmetros do produto com o valor resolvido para a empresa e a origem (spec 007, FR-016).</summary>
    [HttpGet("{id:guid}/parametros")]
    public async Task<IActionResult> Parametros(Guid id, [FromQuery] string? produto, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ParametrosDaEmpresaQuery(id, produto ?? string.Empty), ct));

    /// <summary>Cria ou substitui a exceção de módulo (spec 007, FR-011).</summary>
    [HttpPut("{id:guid}/modulos/{modulo}")]
    public async Task<IActionResult> DefinirExcecaoModulo(Guid id, string modulo, ExcecaoModuloRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.ToNoContent(await dispatcher.Send(new DefinirExcecaoModuloCommand(id, modulo, request.Ligado), ct));
    }

    /// <summary>Remove a exceção; vale de novo o plano (idempotente).</summary>
    [HttpDelete("{id:guid}/modulos/{modulo}")]
    public async Task<IActionResult> RemoverExcecaoModulo(Guid id, string modulo, CancellationToken ct) =>
        this.ToNoContent(await dispatcher.Send(new RemoverExcecaoModuloCommand(id, modulo), ct));
}

public sealed record ExcecaoModuloRequest(bool? Ligado);

public sealed record NomeUnidadeRequest(string? Nome);

public sealed record EditarEmpresaRequest(
    string? Nome,
    string? NomeFantasia,
    string? Documento,
    ContatoDto? Contato,
    string? FusoHorario,
    string? Segmento,
    string? Versao);

public sealed record CriarEmpresaRequest(
    string? Codigo,
    string? Nome,
    string? NomeFantasia,
    string? Documento,
    ContatoDto? Contato,
    string? FusoHorario,
    string? Segmento,
    IReadOnlyList<NomeUnidadeRequest>? Unidades);

public sealed record IdCriado(Guid Id);
