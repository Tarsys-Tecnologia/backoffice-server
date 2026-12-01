using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Api.Http;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure.Persistence;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

// Command, query, entidade e controller de EXEMPLO: existem só no projeto de testes (spec 001, Assumptions).

public sealed class ExemploEntidade : Entity
{
    public string Nome { get; set; } = string.Empty;

    public string? Segredo { get; set; }
}

public sealed class ExemploDbContext(DbContextOptions<ExemploDbContext> options) : ContextoDeModulo(options)
{
    public const string Esquema = "teste";

    public DbSet<ExemploEntidade> Exemplos => Set<ExemploEntidade>();

    public DbSet<ExemploUnico> Unicos => Set<ExemploUnico>();

    public const string IndiceUnico = "IX_Teste_Unico_Codigo";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<ExemploEntidade>(e =>
        {
            e.ToTable("Exemplo");
            e.HasKey(x => x.Id);
            e.Property(x => x.Nome).HasMaxLength(100);
        });
        modelBuilder.Entity<ExemploUnico>(e =>
        {
            e.ToTable("Unico");
            e.HasKey(x => x.Id);
        });
    }

    public const string SqlCriacao = """
        CREATE SCHEMA IF NOT EXISTS teste;
        CREATE TABLE IF NOT EXISTS teste."Exemplo" ("Id" uuid PRIMARY KEY, "Nome" varchar(100) NOT NULL, "Segredo" text NULL);
        CREATE TABLE IF NOT EXISTS teste."Unico" ("Id" uuid PRIMARY KEY, "Codigo" varchar(50) NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_Teste_Unico_Codigo" ON teste."Unico" ("Codigo");
        """;
}

public sealed record CriarExemploCommand(string Nome, string? Segredo = null, string? DestinoEvento = null) : ICommand<Guid>;

public sealed record FalharExemploCommand(string Nome, string? DestinoEvento = null) : ICommand<Guid>;

public sealed record ObterExemploQuery(Guid Id) : IQuery<ExemploResponse>;

public sealed record ExemploResponse(Guid Id, string Nome);

public sealed class CriarExemploValidator : AbstractValidator<CriarExemploCommand>
{
    public CriarExemploValidator() => RuleFor(x => x.Nome).NotEmpty().MaximumLength(100);
}

public sealed class CriarExemploHandler(ExemploDbContext contexto, IOutbox outbox) : ICommandHandler<CriarExemploCommand, Guid>
{
    public Task<Result<Guid>> Handle(CriarExemploCommand command, CancellationToken ct)
    {
        var entidade = new ExemploEntidade { Nome = command.Nome, Segredo = command.Segredo };
        contexto.Exemplos.Add(entidade);
        if (command.DestinoEvento is not null)
        {
            outbox.Gravar(new EventoIntegracao("ExemploCriado", 1, null, command.DestinoEvento, new { exemploId = entidade.Id, nome = entidade.Nome }));
        }

        return Task.FromResult(Result<Guid>.Success(entidade.Id));
    }
}

public sealed class FalharExemploHandler(ExemploDbContext contexto, IOutbox outbox) : ICommandHandler<FalharExemploCommand, Guid>
{
    public async Task<Result<Guid>> Handle(FalharExemploCommand command, CancellationToken ct)
    {
        contexto.Exemplos.Add(new ExemploEntidade { Nome = command.Nome });
        if (command.DestinoEvento is not null)
        {
            outbox.Gravar(new EventoIntegracao("ExemploCriado", 1, null, command.DestinoEvento, new { nome = command.Nome }));
        }

        await contexto.SaveChangesAsync(ct);
        throw new InvalidOperationException("Falha proposital do teste depois de gravar.");
    }
}

public sealed class ObterExemploHandler(ExemploDbContext contexto) : IQueryHandler<ObterExemploQuery, ExemploResponse>
{
    public async Task<Result<ExemploResponse>> Handle(ObterExemploQuery query, CancellationToken ct)
    {
        var item = await contexto.Exemplos.AsNoTracking()
            .Where(x => x.Id == query.Id)
            .Select(x => new ExemploResponse(x.Id, x.Nome))
            .SingleOrDefaultAsync(ct);
        return item is null ? new Error(Error.Codigos.NaoEncontrado, "Exemplo não encontrado.") : Result<ExemploResponse>.Success(item);
    }
}

public sealed record CriarExemploRequest(string Nome, string? Segredo, string? DestinoEvento);

[ApiController]
[Route("api/v1/exemplos")]
public sealed class ExemploController(IDispatcher dispatcher) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Criar(CriarExemploRequest request, CancellationToken ct) =>
        this.ToCreated(await dispatcher.Send(new CriarExemploCommand(request.Nome, request.Segredo, request.DestinoEvento), ct), id => $"/api/v1/exemplos/{id}");

    [HttpPost("falhar")]
    public async Task<IActionResult> Falhar(CriarExemploRequest request, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Send(new FalharExemploCommand(request.Nome, request.DestinoEvento), ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct) =>
        this.ToHttp(await dispatcher.Query(new ObterExemploQuery(id), ct));
}
