using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.UnitTests.Application.Gestao;

/// <summary>Plano mínimo (só o núcleo, sem limites) para os testes de licença dos casos de uso.</summary>
internal static class PlanosDeTeste
{
    public static Plano Piloto(ProdutoTarsys produto, DateTimeOffset agora, string codigo = "PILOTO")
    {
        string[] core = [$"{Plano.PrefixoModulo(produto.Codigo)}CORE"];
        return Plano.Criar(produto, codigo, codigo, null, core, core, null, agora).Value;
    }
}
