using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;

namespace Tarsys.Backoffice.Application.Identidade.Features.Acessos;

/// <summary>
/// Confere <c>MaxUsuarios</c> antes de liberar produtos num acesso (spec 007, FR-019, FR-022, R8): trava cada produto da
/// empresa, conta os acessos Pendente ou Ativo com o produto e recusa com <c>LIMITE_LICENCA_ATINGIDO</c> se não cabe mais um.
/// Baixar o limite não tira ninguém (Q4): só a próxima liberação é recusada.
/// </summary>
public sealed class VagasDeUsuario(ITravaLimites trava, IGestaoConsulta gestao, IConsultasAcessos consultas, IRegistroCasoDeUso registro)
{
    /// <summary>Nulo se todos os produtos pedidos cabem; o staff (<c>BACKOFFICE</c>) não tem limite.</summary>
    public async Task<Error?> ConferirAsync(Guid empresaId, IEnumerable<string> produtosLiberados, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(produtosLiberados);
        var produtos = produtosLiberados.Where(p => p != Acesso.ProdutoBackoffice).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToList();
        if (produtos.Count == 0)
        {
            return null;
        }

        await trava.TravarAsync(produtos.Select(p => $"MaxUsuarios:{empresaId}:{p}"), ct).ConfigureAwait(false);
        var limites = await gestao.LimitesAsync(empresaId, ct).ConfigureAwait(false);
        var usadas = await consultas.ContarPorProdutoAsync(empresaId, ct).ConfigureAwait(false);
        var estourados = new List<string>();
        foreach (var produto in produtos)
        {
            var limite = limites.GetValueOrDefault(produto)?.MaxUsuarios;
            var emUso = usadas.GetValueOrDefault(produto);
            if (limite is { } maximo && emUso + 1 > maximo)
            {
                registro.LimiteAtingido(empresaId, "MaxUsuarios", produto, maximo, emUso);
                estourados.Add(produto);
            }
        }

        return estourados.Count == 0
            ? null
            : new Error(Error.Codigos.LimiteLicencaAtingido,
                $"A licença não tem vaga de usuário para {string.Join(", ", estourados)}. Libere uma vaga ou peça um limite maior.")
            {
                Campos = new Dictionary<string, string[]> { ["produtos"] = [.. estourados] },
            };
    }
}
