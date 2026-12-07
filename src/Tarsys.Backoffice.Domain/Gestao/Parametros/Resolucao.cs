namespace Tarsys.Backoffice.Domain.Gestao.Parametros;

/// <summary>De onde veio o valor resolvido (spec 007, FR-016).</summary>
public enum OrigemParametro
{
    Empresa,
    Plano,
    Sistema,
}

public sealed record ParametroResolvido(string Valor, OrigemParametro Origem);

/// <summary>Cascata Empresa → Plano → Sistema (visão §8.2; o nível Unidade fica no CRM).</summary>
public static class ResolucaoParametro
{
    public static ParametroResolvido Resolver(string? empresa, string? plano, string padrao) =>
        empresa is not null ? new(empresa, OrigemParametro.Empresa)
        : plano is not null ? new(plano, OrigemParametro.Plano)
        : new(padrao, OrigemParametro.Sistema);
}

/// <summary>O que uma edição de definição mudou na configuração dos produtos (research R10).</summary>
public sealed record MudancaDefinicao(bool PadraoMudou, bool EscoposMudaram);

/// <summary>Valor gravado num escopo, com o nome para a mensagem de conflito (código do plano ou da empresa).</summary>
public sealed record ValorGravado(EscopoParametro Escopo, string Nome, string Valor);
