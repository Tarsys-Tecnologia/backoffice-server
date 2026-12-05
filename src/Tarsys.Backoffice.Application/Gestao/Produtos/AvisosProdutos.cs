using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Produtos;

/// <summary>Leituras da Gestao para montar os avisos aos produtos (porta; implementação na Infrastructure).</summary>
public interface IProdutosDaEmpresa
{
    /// <summary>Produtos com licença não cancelada da empresa, como está no banco.</summary>
    Task<IReadOnlyList<string>> LicenciadosAsync(Guid empresaId, CancellationToken ct);

    /// <summary>Códigos dos módulos do produto, na ordem do catálogo.</summary>
    Task<IReadOnlyList<string>> ModulosAsync(string produto, CancellationToken ct);
}

public sealed record EmpresaEvento(string Codigo, string Nome, string FusoHorario);

public sealed record LicencaEvento(string Produto, string Plano, string Status, DateTimeOffset ValidaDe, DateTimeOffset? ValidaAte);

public sealed record UnidadeEvento(Guid Id, string Nome, bool Ativa);

/// <summary>Corpo de <c>TenantProvisionado</c> v2 além do envelope (schema <c>TenantProvisionado.v2</c>).</summary>
public sealed record DadosTenantProvisionado(EmpresaEvento Empresa, LicencaEvento Licenca, IReadOnlyList<string> Modulos,
    IReadOnlyList<UnidadeEvento> Unidades);

/// <summary>Corpo de <c>ConfiguracaoTenantAlterada</c> v1 além do envelope.</summary>
public sealed record DadosConfiguracaoAlterada(string Produto, DateTimeOffset AlteradoEm);

/// <summary>
/// Grava na outbox, na transação do command, os avisos da Gestao aos produtos (spec 004, research R2): provisionamento
/// e configuração alterada. Quem recebe: data-model "Regras de quem recebe".
/// </summary>
public sealed class AvisosProdutos(IOutbox outbox, IProdutosDaEmpresa produtos, TimeProvider relogio)
{
    /// <summary>Configuração mudou para todos os produtos com licença não cancelada (empresa, unidades, parâmetro).</summary>
    public async Task ConfiguracaoAlteradaAsync(Guid empresaId, CancellationToken ct)
    {
        foreach (var produto in await produtos.LicenciadosAsync(empresaId, ct).ConfigureAwait(false))
        {
            ConfiguracaoAlterada(empresaId, produto);
        }
    }

    /// <summary>
    /// Valor de parâmetro mudou (research R12): avisa o produto dono do módulo (<c>CRM.</c> → CRM, <c>BOT.</c> → TARSYSBOT)
    /// se ele tem licença não cancelada; parâmetro de outro módulo (ex.: <c>auth.*</c>) não avisa ninguém.
    /// </summary>
    public async Task ParametroAlteradoAsync(Guid empresaId, string modulo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(modulo);
        string? produto = modulo.StartsWith("CRM.", StringComparison.Ordinal) ? ProdutoTarsys.Crm
            : modulo.StartsWith("BOT.", StringComparison.Ordinal) ? ProdutoTarsys.TarsysBot
            : null;
        if (produto is not null && (await produtos.LicenciadosAsync(empresaId, ct).ConfigureAwait(false)).Contains(produto, StringComparer.Ordinal))
        {
            ConfiguracaoAlterada(empresaId, produto);
        }
    }

    /// <summary>Configuração mudou só para um produto (licença dele, inclusive cancelada).</summary>
    public void ConfiguracaoAlterada(Guid empresaId, string produto) =>
        outbox.Gravar(new EventoIntegracao(EventosProdutos.ConfiguracaoTenantAlterada, EventosProdutos.VersaoConfiguracaoTenantAlterada,
            empresaId, produto, new DadosConfiguracaoAlterada(produto, relogio.GetUtcNow())));

    /// <summary><c>TenantProvisionado</c> v2 para o produto da licença; devolve o <c>eventId</c>.</summary>
    public async Task<Guid> ProvisionarAsync(Empresa empresa, Licenca licenca, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        ArgumentNullException.ThrowIfNull(licenca);
        var modulos = await produtos.ModulosAsync(licenca.Produto, ct).ConfigureAwait(false);
        var dados = new DadosTenantProvisionado(
            new EmpresaEvento(empresa.Codigo, empresa.Nome, empresa.FusoHorario),
            new LicencaEvento(licenca.Produto, licenca.Plano, licenca.Status.ToString(), licenca.ValidaDe, licenca.ValidaAte),
            modulos,
            empresa.Unidades.Select(u => new UnidadeEvento(u.Id, u.Nome, u.Ativa)).ToList());
        return outbox.Gravar(new EventoIntegracao(EventosProdutos.TenantProvisionado, EventosProdutos.VersaoTenantProvisionado,
            empresa.Id, licenca.Produto, dados));
    }
}
