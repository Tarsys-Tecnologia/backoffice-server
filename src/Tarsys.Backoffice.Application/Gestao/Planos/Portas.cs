using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Application.Gestao.Planos;

/// <summary>Escrita do agregado Plano (porta; implementação na Infrastructure, spec 007, R1).</summary>
public interface IPlanoRepositorio
{
    /// <summary>O plano rastreado, com os módulos, para alteração.</summary>
    Task<Plano?> ObterAsync(Guid id, CancellationToken ct);

    Task<bool> CodigoExisteAsync(string produto, string codigo, CancellationToken ct);

    Task<ProdutoTarsys?> ObterProdutoAsync(string codigo, CancellationToken ct);

    /// <summary>Códigos dos módulos do produto (catálogo fixo da 004, Q7).</summary>
    Task<IReadOnlyList<string>> ModulosDoProdutoAsync(string produto, CancellationToken ct);

    void Adicionar(Plano plano);

    /// <summary>Confere a versão lida pelo cliente (concorrência otimista).</summary>
    void DefinirVersaoEsperada(Plano plano, uint versao);
}
