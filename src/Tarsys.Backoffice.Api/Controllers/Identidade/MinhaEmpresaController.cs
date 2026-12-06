using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Identidade.Features.Acessos;

namespace Tarsys.Backoffice.Api.Controllers.Identidade;

/// <summary>Dados da empresa de quem pede, para os seletores da área "Minha empresa" (spec 005, FR-016).</summary>
[ApiController]
[Authorize(Policy = MinhaEmpresa.Politica)]
[Route("api/v1/empresa")]
public sealed class MinhaEmpresaController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obter(CancellationToken ct)
    {
        var (empresaId, solicitante) = MinhaEmpresa.QuemPede(User);
        return this.ToHttp(await dispatcher.Query(new ObterEmpresaDoAtorQuery(empresaId, solicitante), ct));
    }
}
