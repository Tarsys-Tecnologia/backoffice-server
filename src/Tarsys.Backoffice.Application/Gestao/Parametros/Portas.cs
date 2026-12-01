using Tarsys.Backoffice.Domain.Gestao.Parametros;

namespace Tarsys.Backoffice.Application.Gestao.Parametros;

/// <summary>Acesso de escrita aos parâmetros (porta; implementação na Infrastructure).</summary>
public interface IParametroRepositorio
{
    Task<ParametroDefinicao?> ObterDefinicaoAsync(string chave, CancellationToken ct);

    Task<ParametroValor?> ObterValorEmpresaAsync(Guid definicaoId, Guid empresaId, CancellationToken ct);

    void Adicionar(ParametroValor valor);
}
