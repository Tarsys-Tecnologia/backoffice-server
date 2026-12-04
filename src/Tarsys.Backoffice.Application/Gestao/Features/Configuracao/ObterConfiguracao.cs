using System.Security.Cryptography;
using System.Text.Json;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Gestao.Features.Configuracao;

public sealed record EmpresaConfiguracaoDto(string Codigo, string Nome, string FusoHorario, bool Ativa);

public sealed record LicencaConfiguracaoDto(string Status, string Plano, DateTimeOffset ValidaDe, DateTimeOffset? ValidaAte);

/// <param name="Chave">Chave da definição.</param>
/// <param name="Valor">Valor resolvido, no tipo da definição (JSON como está no banco).</param>
/// <param name="EscoposPermitidos">Nomes do contrato: <c>Empresa</c> vira <c>Tenant</c>.</param>
public sealed record ParametroConfiguracaoDto(string Chave, JsonElement Valor, IReadOnlyList<string> EscoposPermitidos);

public sealed record UnidadeConfiguracaoDto(Guid Id, string Nome, bool Ativa);

/// <summary>O que entra no ETag: a configuração sem <c>versao</c> e <c>geradoEm</c> (research R3).</summary>
public sealed record ConteudoConfiguracao(
    Guid TenantId,
    string Produto,
    EmpresaConfiguracaoDto Empresa,
    LicencaConfiguracaoDto Licenca,
    IReadOnlyList<string> Modulos,
    IReadOnlyDictionary<string, int> Limites,
    IReadOnlyList<ParametroConfiguracaoDto> Parametros,
    IReadOnlyList<UnidadeConfiguracaoDto> Unidades);

/// <summary>Resposta de <c>GET /api/v1/tenants/{tenantId}/configuracao</c> (schema <c>configuracao.v1</c>).</summary>
public sealed record ConfiguracaoDto(
    Guid TenantId,
    string Produto,
    string Versao,
    DateTimeOffset GeradoEm,
    EmpresaConfiguracaoDto Empresa,
    LicencaConfiguracaoDto Licenca,
    IReadOnlyList<string> Modulos,
    IReadOnlyDictionary<string, int> Limites,
    IReadOnlyList<ParametroConfiguracaoDto> Parametros,
    IReadOnlyList<UnidadeConfiguracaoDto> Unidades);

/// <summary>Leitura da configuração por projeção, sem rastreamento e em ordem estável (porta; Infrastructure).</summary>
public interface IConsultaConfiguracao
{
    /// <summary>Nulo quando a empresa não existe ou nunca teve licença do produto.</summary>
    Task<ConteudoConfiguracao?> ObterAsync(Guid tenantId, string produto, CancellationToken ct);
}

/// <summary>Configuração da empresa para um produto (spec 004, US1; FR-001 a FR-006).</summary>
public sealed record ObterConfiguracaoQuery(Guid TenantId, string? Produto) : IQuery<ConfiguracaoDto>;

public sealed class ObterConfiguracaoValidator : AbstractValidator<ObterConfiguracaoQuery>
{
    public ObterConfiguracaoValidator() =>
        RuleFor(x => x.Produto).Must(p => p is not null && EventosProdutos.ProdutosDeCliente.Contains(p, StringComparer.Ordinal))
            .WithMessage("Informe o produto: CRM ou TARSYSBOT.");
}

public sealed class ObterConfiguracaoHandler(IConsultaConfiguracao consulta, TimeProvider relogio)
    : IQueryHandler<ObterConfiguracaoQuery, ConfiguracaoDto>
{
    public async Task<Result<ConfiguracaoDto>> Handle(ObterConfiguracaoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await consulta.ObterAsync(query.TenantId, query.Produto!, ct).ConfigureAwait(false) is not { } c)
        {
            return new Error(Error.Codigos.NaoEncontrado, "Empresa não encontrada ou sem licença deste produto.");
        }

        return Result<ConfiguracaoDto>.Success(new ConfiguracaoDto(c.TenantId, c.Produto, VersaoConfiguracao.Calcular(c),
            relogio.GetUtcNow(), c.Empresa, c.Licenca, c.Modulos, c.Limites, c.Parametros, c.Unidades));
    }
}

/// <summary>
/// ETag da configuração (research R3): <c>W/"&lt;base64url dos 16 primeiros bytes do SHA-256&gt;"</c> do conteúdo em
/// JSON. Muda exatamente quando o conteúdo muda, sem coluna de versão nem relógio.
/// </summary>
public static class VersaoConfiguracao
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static string Calcular(ConteudoConfiguracao conteudo)
    {
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(conteudo, _json));
        var base64 = Convert.ToBase64String(hash, 0, 16).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"W/\"{base64}\"";
    }
}
