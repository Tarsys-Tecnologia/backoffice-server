using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Application.Gestao.Licencas;

/// <summary>Escrita do agregado Licenca (porta; implementação na Infrastructure).</summary>
public interface ILicencaRepositorio
{
    /// <summary>A empresa com as unidades, só para leitura (monta o <c>TenantProvisionado</c>).</summary>
    Task<Empresa?> ObterEmpresaAsync(Guid empresaId, CancellationToken ct);

    /// <summary>A licença não cancelada da empresa no produto (no máximo uma, <c>IX_Licenca_Vigente</c>).</summary>
    Task<Licenca?> ObterVigenteAsync(Guid empresaId, string produto, CancellationToken ct);

    Task<ProdutoTarsys?> ObterProdutoAsync(string codigo, CancellationToken ct);

    /// <summary>Carrega a licença rastreada para alteração.</summary>
    Task<Licenca?> ObterAsync(Guid id, CancellationToken ct);

    /// <summary>Plano do produto pelo código, só para leitura (spec 007, research R3).</summary>
    Task<Plano?> ObterPlanoAsync(string produto, string codigo, CancellationToken ct);

    void Adicionar(Licenca licenca);

    /// <summary>Confere a versão lida pelo cliente (concorrência otimista, research R4).</summary>
    void DefinirVersaoEsperada(Licenca licenca, uint versao);
}
