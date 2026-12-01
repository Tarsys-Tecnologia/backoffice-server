using Microsoft.AspNetCore.Mvc;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Api.Seguranca;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

// Exemplos SÓ DE TESTE para a fundação da 002: unicidade traduzida (research R2) e acesso do staff (US5).

public sealed class ExemploUnico : Entity
{
    public string Codigo { get; set; } = string.Empty;
}

public sealed record CriarUnicoCommand(string Codigo) : ICommand<Guid>;

/// <summary>Grava sem checar antes: só o índice único decide (simula a corrida).</summary>
public sealed class CriarUnicoHandler(ExemploDbContext contexto) : ICommandHandler<CriarUnicoCommand, Guid>
{
    public Task<Result<Guid>> Handle(CriarUnicoCommand command, CancellationToken ct)
    {
        var entidade = new ExemploUnico { Codigo = command.Codigo };
        contexto.Unicos.Add(entidade);
        return Task.FromResult(Result<Guid>.Success(entidade.Id));
    }
}

public sealed record QuemSouEuQuery : IQuery<string>;

public sealed class QuemSouEuHandler(IUsuarioAtual usuario) : IQueryHandler<QuemSouEuQuery, string>
{
    public Task<Result<string>> Handle(QuemSouEuQuery query, CancellationToken ct) =>
        Task.FromResult(Result<string>.Success(usuario.Nome));
}

public sealed record CodigoRequest(string Codigo);

[ApiController]
[Route("api/v1/exemplos/unicos")]
public sealed class ExemploUnicoController(IDispatcher dispatcher) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Criar(CodigoRequest request, CancellationToken ct) =>
        this.ToCreated(await dispatcher.Send(new CriarUnicoCommand(request.Codigo), ct), id => $"/api/v1/exemplos/unicos/{id}");
}

[ApiController]
[AdministrativeAccess]
[Route("api/v1/exemplos/staff")]
public sealed class ExemploStaffController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet("quem-sou-eu")]
    public async Task<IActionResult> QuemSouEu(CancellationToken ct) => this.ToHttp(await dispatcher.Query(new QuemSouEuQuery(), ct));

    [HttpPost("exemplos")]
    public async Task<IActionResult> Criar(CriarExemploRequest request, CancellationToken ct) =>
        this.ToCreated(await dispatcher.Send(new CriarExemploCommand(request.Nome), ct), id => $"/api/v1/exemplos/{id}");
}
