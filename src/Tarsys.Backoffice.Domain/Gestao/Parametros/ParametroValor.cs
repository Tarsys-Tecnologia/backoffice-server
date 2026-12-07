using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Parametros;

/// <summary>Valor de um parâmetro num escopo Plano ou Empresa (o Sistema é o padrão; a Unidade fica no CRM). Sempre dentro da faixa da definição.</summary>
public sealed class ParametroValor : Entity
{
    private ParametroValor()
    {
    }

    public Guid DefinicaoId { get; private set; }
    public EscopoParametro Escopo { get; private set; }
    public Guid EscopoId { get; private set; }
    public string Valor { get; private set; } = string.Empty;
    public DateTimeOffset AlteradoEm { get; private set; }

    public static Result<ParametroValor> Criar(
        ParametroDefinicao definicao, EscopoParametro escopo, Guid escopoId, string valor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(definicao);
        if (!definicao.PermiteEscopo(escopo) || escopo is EscopoParametro.Sistema or EscopoParametro.Unidade)
        {
            return new Error(Error.Codigos.RegraNegocio, $"{definicao.Chave} não aceita valor no escopo {escopo}.");
        }

        if (definicao.ValidarValor(valor) is { } erro)
        {
            return erro;
        }

        return Result<ParametroValor>.Success(new ParametroValor
        {
            DefinicaoId = definicao.Id,
            Escopo = escopo,
            EscopoId = escopoId,
            Valor = valor,
            AlteradoEm = agora,
        });
    }

    /// <summary>Troca o valor; fora da faixa ou do tipo, devolve o erro e não muda nada.</summary>
    public Error? Alterar(ParametroDefinicao definicao, string valor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(definicao);
        if (definicao.ValidarValor(valor) is { } erro)
        {
            return erro;
        }

        Valor = valor;
        AlteradoEm = agora;
        return null;
    }
}
