using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Licencas;

/// <summary>Escrita do agregado Licenca (porta; implementação na Infrastructure).</summary>
public interface ILicencaRepositorio
{
    Task<bool> EmpresaExisteAsync(Guid empresaId, CancellationToken ct);

    Task<ProdutoTarsys?> ObterProdutoAsync(string codigo, CancellationToken ct);

    /// <summary>Carrega a licença rastreada para alteração.</summary>
    Task<Licenca?> ObterAsync(Guid id, CancellationToken ct);

    void Adicionar(Licenca licenca);

    /// <summary>Confere a versão lida pelo cliente (concorrência otimista, research R4).</summary>
    void DefinirVersaoEsperada(Licenca licenca, uint versao);
}
