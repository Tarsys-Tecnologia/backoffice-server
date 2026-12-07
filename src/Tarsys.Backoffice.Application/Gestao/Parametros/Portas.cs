using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.Application.Gestao.Parametros;

/// <summary>Acesso de escrita aos parâmetros (porta; implementação na Infrastructure).</summary>
public interface IParametroRepositorio
{
    /// <summary>A definição sem rastreio (para gravar valores).</summary>
    Task<ParametroDefinicao?> ObterDefinicaoAsync(string chave, CancellationToken ct);

    /// <summary>A definição rastreada, para editar (spec 007, FR-013).</summary>
    Task<ParametroDefinicao?> ObterDefinicaoParaEditarAsync(string chave, CancellationToken ct);

    Task<bool> ChaveExisteAsync(string chave, CancellationToken ct);

    Task<Modulo?> ObterModuloAsync(string codigo, CancellationToken ct);

    Task<bool> EmpresaExisteAsync(Guid empresaId, CancellationToken ct);

    /// <summary>Produto do plano; nulo se o plano não existe.</summary>
    Task<string?> ProdutoDoPlanoAsync(Guid planoId, CancellationToken ct);

    Task<ParametroValor?> ObterValorEmpresaAsync(Guid definicaoId, Guid empresaId, CancellationToken ct);

    /// <summary>O valor rastreado no escopo, para alterar ou remover.</summary>
    Task<ParametroValor?> ObterValorAsync(Guid definicaoId, EscopoParametro escopo, Guid escopoId, CancellationToken ct);

    /// <summary>Valores gravados da definição, com o código do plano ou da empresa (FR-017).</summary>
    Task<IReadOnlyCollection<ValorGravado>> ValoresGravadosAsync(Guid definicaoId, CancellationToken ct);

    void AdicionarDefinicao(ParametroDefinicao definicao);

    void Adicionar(ParametroValor valor);

    void Remover(ParametroValor valor);
}
