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

    /// <summary>Módulos efetivos da empresa no produto: plano da licença mais as exceções (spec 007, R5, R11), em ordem ordinal.</summary>
    Task<IReadOnlyList<string>> ModulosEfetivosAsync(Guid empresaId, Guid? planoId, string produto, CancellationToken ct);

    /// <summary>Empresas com licença não cancelada no plano (spec 007, R10).</summary>
    Task<IReadOnlyList<Guid>> EmpresasDoPlanoAsync(Guid planoId, CancellationToken ct);

    /// <summary>Empresas com licença não cancelada do produto (spec 007, R10).</summary>
    Task<IReadOnlyList<Guid>> EmpresasDoProdutoAsync(string produto, CancellationToken ct);

    /// <summary>Empresas com licença não cancelada no plano e sem valor próprio da definição (spec 007, R10).</summary>
    Task<IReadOnlyList<Guid>> EmpresasDoPlanoSemValorAsync(Guid planoId, Guid definicaoId, CancellationToken ct);

    /// <summary>
    /// Empresas com licença não cancelada do produto cujo valor da definição vem do Sistema: sem valor próprio e sem valor no
    /// plano da licença (spec 007, R10).
    /// </summary>
    Task<IReadOnlyList<Guid>> EmpresasNoPadraoAsync(string produto, Guid definicaoId, CancellationToken ct);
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
public sealed class AvisosProdutos(IOutbox outbox, IProdutosDaEmpresa produtos, TimeProvider relogio, ICatalogoProdutos catalogo)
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
    /// Valor de parâmetro mudou (research R12): avisa o produto dono do módulo (pelo prefixo do catálogo; <c>CRM.</c> → CRM)
    /// se ele tem licença não cancelada; parâmetro de outro módulo (ex.: <c>auth.*</c>) não avisa ninguém.
    /// </summary>
    public async Task ParametroAlteradoAsync(Guid empresaId, string modulo, CancellationToken ct)
    {
        if (await ProdutoDoModuloAsync(modulo, ct).ConfigureAwait(false) is { } produto && (await produtos.LicenciadosAsync(empresaId, ct).ConfigureAwait(false)).Contains(produto, StringComparer.Ordinal))
        {
            ConfiguracaoAlterada(empresaId, produto);
        }
    }

    /// <summary>Código do produto licenciável dono do módulo (<c>CRM.</c> → CRM); outro módulo (ex.: <c>BACKOFFICE.AUTH</c>) → nulo.</summary>
    public async Task<string?> ProdutoDoModuloAsync(string modulo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(modulo);
        return (await catalogo.DoModuloAsync(modulo, ct).ConfigureAwait(false))?.Codigo;
    }

    /// <summary>
    /// Definição criada ou com escopos mudados (spec 007, R10): cada empresa com licença não cancelada do produto do módulo.
    /// Padrão mudado: só as empresas cujo valor vem do Sistema. Descrição, faixa ou enum: ninguém.
    /// </summary>
    public async Task DefinicaoAlteradaAsync(Guid definicaoId, string modulo, bool criadaOuEscopos, bool padraoMudou, CancellationToken ct)
    {
        if ((!criadaOuEscopos && !padraoMudou) || await ProdutoDoModuloAsync(modulo, ct).ConfigureAwait(false) is not { } produto)
        {
            return;
        }

        var empresas = criadaOuEscopos
            ? await produtos.EmpresasDoProdutoAsync(produto, ct).ConfigureAwait(false)
            : await produtos.EmpresasNoPadraoAsync(produto, definicaoId, ct).ConfigureAwait(false);
        foreach (var empresaId in empresas)
        {
            ConfiguracaoAlterada(empresaId, produto);
        }
    }

    /// <summary>Valor no plano gravado ou removido (spec 007, R10): as empresas do plano sem valor próprio.</summary>
    public async Task ValorDoPlanoAlteradoAsync(Guid planoId, Guid definicaoId, string modulo, CancellationToken ct)
    {
        if (await ProdutoDoModuloAsync(modulo, ct).ConfigureAwait(false) is not { } produto)
        {
            return;
        }

        foreach (var empresaId in await produtos.EmpresasDoPlanoSemValorAsync(planoId, definicaoId, ct).ConfigureAwait(false))
        {
            ConfiguracaoAlterada(empresaId, produto);
        }
    }

    /// <summary>Módulos ou limites do plano mudaram (spec 007, R10): cada empresa com licença não cancelada nele, no produto do plano.</summary>
    public async Task PlanoAlteradoAsync(Guid planoId, string produto, CancellationToken ct)
    {
        foreach (var empresaId in await produtos.EmpresasDoPlanoAsync(planoId, ct).ConfigureAwait(false))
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
        var modulos = await produtos.ModulosEfetivosAsync(licenca.EmpresaId, licenca.PlanoId, licenca.Produto, ct).ConfigureAwait(false);
        var dados = new DadosTenantProvisionado(
            new EmpresaEvento(empresa.Codigo, empresa.Nome, empresa.FusoHorario),
            new LicencaEvento(licenca.Produto, licenca.Plano, licenca.Status.ToString(), licenca.ValidaDe, licenca.ValidaAte),
            modulos,
            empresa.Unidades.Select(u => new UnidadeEvento(u.Id, u.Nome, u.Ativa)).ToList());
        return outbox.Gravar(new EventoIntegracao(EventosProdutos.TenantProvisionado, EventosProdutos.VersaoTenantProvisionado,
            empresa.Id, licenca.Produto, dados));
    }
}
