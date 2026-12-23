using System.Security.Cryptography;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Integracao;

namespace Tarsys.Backoffice.Application.Identidade.Features.Integracao;

/// <summary>Credenciais de integração (porta; implementação na Infrastructure, no contexto do Identidade).</summary>
public interface ICredenciaisIntegracaoRepositorio
{
    void Adicionar(CredencialIntegracao c);

    /// <summary>A credencial só se for da empresa: a de outra empresa é "não encontrada".</summary>
    Task<CredencialIntegracao?> ObterAsync(Guid empresaId, Guid id, CancellationToken ct);

    /// <summary>Todas da empresa, inclusive as revogadas, da mais recente para a mais antiga.</summary>
    Task<IReadOnlyList<CredencialIntegracao>> ListarAsync(Guid empresaId, CancellationToken ct);

    Task<CredencialIntegracao?> ObterPorClientIdAsync(string clientId, CancellationToken ct);
}

/// <summary>
/// Clientes OIDC das credenciais (adaptador sobre o OpenIddict na Infrastructure). Grava na transação do command
/// (spec 009, "Atomicidade"): uma falha depois desfaz o cliente também.
/// </summary>
public interface IClientesIntegracao
{
    /// <summary>Cria o cliente confidencial com <c>client_credentials</c> e o escopo, cadastrando o escopo se ainda não existe.</summary>
    Task CriarAsync(string clientId, string segredo, string escopo, CancellationToken ct);

    Task TrocarSegredoAsync(string clientId, string segredo, CancellationToken ct);

    Task RemoverAsync(string clientId, CancellationToken ct);
}

public sealed record CriarCredencialIntegracaoCommand(Guid EmpresaId, string Produto, string Descricao) : ICommand<CredencialCriadaDto>;

public sealed record CredencialCriadaDto(Guid Id, string ClientId, string Segredo)
{
    // O segredo não pode vazar por log nem por mensagem de exceção.
    public override string ToString() => $"CredencialCriadaDto {{ Id = {Id}, ClientId = {ClientId}, Segredo = *** }}";
}

public sealed record RevogarCredencialIntegracaoCommand(Guid EmpresaId, Guid Id) : ICommand<Unit>;

public sealed record TrocarSegredoCredencialCommand(Guid EmpresaId, Guid Id) : ICommand<SegredoDto>;

public sealed record SegredoDto(string Segredo)
{
    public override string ToString() => "SegredoDto { Segredo = *** }";
}

public sealed record ListarCredenciaisIntegracaoQuery(Guid EmpresaId) : IQuery<IReadOnlyList<CredencialIntegracaoDto>>;

public sealed record CredencialIntegracaoDto(Guid Id, string ClientId, string Produto, string Descricao, string Situacao, DateTimeOffset CriadaEm,
    DateTimeOffset? RevogadaEm, DateTimeOffset? SegredoTrocadoEm);

/// <summary><c>client_id</c>, segredo e escopo das credenciais (spec 009, "Minhas decisões").</summary>
internal static class GeradorCredencial
{
    public static string ClientId(string produto) => $"int-{produto.ToLowerInvariant()}-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6))}";

    /// <summary>32 bytes aleatórios em base64url sem padding (43 caracteres).</summary>
    public static string Segredo() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Escopo(string produto) => $"{produto.ToLowerInvariant()}.integracao";
}

internal static class RegrasCredencial
{
    public const string Entidade = "CredencialIntegracao";

    public static Error NaoEncontrada() => new(Error.Codigos.NaoEncontrado, "Credencial de integração não encontrada.");

    /// <summary>Detalhe da auditoria: nunca o segredo.</summary>
    public static object Detalhe(CredencialIntegracao c) => new { produto = c.Produto, clientId = c.ClientId, descricao = c.Descricao };
}

public sealed class CriarCredencialIntegracaoCommandValidator : AbstractValidator<CriarCredencialIntegracaoCommand>
{
    public CriarCredencialIntegracaoCommandValidator() =>
        RuleFor(x => x.Descricao)
            .Must(d => (d ?? string.Empty).Trim().Length is >= CredencialIntegracao.DescricaoMinima and <= CredencialIntegracao.DescricaoMaxima)
            .WithMessage($"A descrição precisa ter de {CredencialIntegracao.DescricaoMinima} a {CredencialIntegracao.DescricaoMaxima} caracteres.");
}

public sealed class CriarCredencialIntegracaoCommandHandler(
    IGestaoConsulta gestao,
    ICatalogoProdutos catalogo,
    ICredenciaisIntegracaoRepositorio repositorio,
    IClientesIntegracao clientes,
    IAuditoria auditoria,
    IUsuarioAtual usuario,
    TimeProvider relogio) : ICommandHandler<CriarCredencialIntegracaoCommand, CredencialCriadaDto>
{
    public async Task<Result<CredencialCriadaDto>> Handle(CriarCredencialIntegracaoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await gestao.ObterEmpresaAsync(command.EmpresaId, ct).ConfigureAwait(false) is null)
        {
            return new Error(Error.Codigos.NaoEncontrado, "Empresa não encontrada.");
        }

        if (string.IsNullOrWhiteSpace(command.Produto)
            || await catalogo.ObterAsync(command.Produto, ct).ConfigureAwait(false) is not { Licenciavel: true } produto)
        {
            return new Error(Error.Codigos.RegraNegocio, "Produto inexistente ou não licenciável.");
        }

        var segredo = GeradorCredencial.Segredo();
        var credencial = CredencialIntegracao.Criar(command.EmpresaId, produto.Codigo, GeradorCredencial.ClientId(produto.Codigo), command.Descricao,
            usuario.AcessoId, relogio.GetUtcNow());
        await clientes.CriarAsync(credencial.ClientId, segredo, GeradorCredencial.Escopo(produto.Codigo), ct).ConfigureAwait(false);
        repositorio.Adicionar(credencial);
        // A entidade é SemAuditoria: o registro vai explícito, com a empresa dona (spec 009, "Auditoria das ações").
        auditoria.Registrar(RegrasCredencial.Entidade, credencial.Id.ToString(), "Criado", RegrasCredencial.Detalhe(credencial), credencial.EmpresaId);
        return Result<CredencialCriadaDto>.Success(new CredencialCriadaDto(credencial.Id, credencial.ClientId, segredo));
    }
}

public sealed class RevogarCredencialIntegracaoCommandHandler(
    ICredenciaisIntegracaoRepositorio repositorio,
    IClientesIntegracao clientes,
    IAuditoria auditoria,
    IUsuarioAtual usuario,
    TimeProvider relogio) : ICommandHandler<RevogarCredencialIntegracaoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RevogarCredencialIntegracaoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterAsync(command.EmpresaId, command.Id, ct).ConfigureAwait(false) is not { } credencial)
        {
            return RegrasCredencial.NaoEncontrada();
        }

        if (!credencial.Ativa)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        credencial.Revogar(usuario.AcessoId, relogio.GetUtcNow());
        await clientes.RemoverAsync(credencial.ClientId, ct).ConfigureAwait(false);
        auditoria.Registrar(RegrasCredencial.Entidade, credencial.Id.ToString(), "Revogado", RegrasCredencial.Detalhe(credencial), credencial.EmpresaId);
        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class TrocarSegredoCredencialCommandHandler(
    ICredenciaisIntegracaoRepositorio repositorio,
    IClientesIntegracao clientes,
    IAuditoria auditoria,
    TimeProvider relogio) : ICommandHandler<TrocarSegredoCredencialCommand, SegredoDto>
{
    public async Task<Result<SegredoDto>> Handle(TrocarSegredoCredencialCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterAsync(command.EmpresaId, command.Id, ct).ConfigureAwait(false) is not { } credencial)
        {
            return RegrasCredencial.NaoEncontrada();
        }

        var trocado = credencial.TrocarSegredo(relogio.GetUtcNow());
        if (!trocado.IsSuccess)
        {
            return trocado.Error!;
        }

        var segredo = GeradorCredencial.Segredo();
        await clientes.TrocarSegredoAsync(credencial.ClientId, segredo, ct).ConfigureAwait(false);
        auditoria.Registrar(RegrasCredencial.Entidade, credencial.Id.ToString(), "SegredoTrocado", RegrasCredencial.Detalhe(credencial), credencial.EmpresaId);
        return Result<SegredoDto>.Success(new SegredoDto(segredo));
    }
}

public sealed class ListarCredenciaisIntegracaoQueryHandler(IGestaoConsulta gestao, ICredenciaisIntegracaoRepositorio repositorio)
    : IQueryHandler<ListarCredenciaisIntegracaoQuery, IReadOnlyList<CredencialIntegracaoDto>>
{
    public async Task<Result<IReadOnlyList<CredencialIntegracaoDto>>> Handle(ListarCredenciaisIntegracaoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await gestao.ObterEmpresaAsync(query.EmpresaId, ct).ConfigureAwait(false) is null)
        {
            return new Error(Error.Codigos.NaoEncontrado, "Empresa não encontrada.");
        }

        var credenciais = await repositorio.ListarAsync(query.EmpresaId, ct).ConfigureAwait(false);
        return Result<IReadOnlyList<CredencialIntegracaoDto>>.Success(credenciais
            .Select(c => new CredencialIntegracaoDto(c.Id, c.ClientId, c.Produto, c.Descricao, c.Ativa ? "Ativa" : "Revogada", c.CriadaEm, c.RevogadaEm,
                c.SegredoTrocadoEm))
            .ToList());
    }
}
