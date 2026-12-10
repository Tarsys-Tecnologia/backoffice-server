namespace Tarsys.Backoffice.Domain.Abstractions;

/// <summary>
/// Erro esperado de um caso de uso. <see cref="Code"/> é o código estável do catálogo
/// (<c>docs/contratos/erros.md</c>); a API usa o código para escolher o status HTTP.
/// </summary>
public sealed record Error(string Code, string Message)
{
    /// <summary>Mensagens por campo, só em <see cref="Codigos.Validacao"/>.</summary>
    public IReadOnlyDictionary<string, string[]> Campos { get; init; } = new Dictionary<string, string[]>();

    public static Error Validacao(IReadOnlyDictionary<string, string[]> campos) =>
        new(Codigos.Validacao, "Dados inválidos.") { Campos = campos };

    /// <summary>Códigos do catálogo usados pelo Backoffice.</summary>
    public static class Codigos
    {
        public const string Validacao = "VALIDACAO";
        public const string NaoAutorizado = "NAO_AUTORIZADO";
        public const string Proibido = "PROIBIDO";
        public const string NaoEncontrado = "NAO_ENCONTRADO";
        public const string Conflito = "CONFLITO";
        public const string CodigoEmpresaDuplicado = "CODIGO_EMPRESA_DUPLICADO";
        public const string RegraNegocio = "REGRA_NEGOCIO";
        public const string CredenciaisInvalidas = "CREDENCIAIS_INVALIDAS";
        public const string CodigoInvalido = "CODIGO_INVALIDO";
        public const string MuitasTentativas = "MUITAS_TENTATIVAS";
        public const string LinkInvalido = "LINK_INVALIDO";
        public const string UsuarioDuplicado = "USUARIO_DUPLICADO";
        public const string CargoNaoPermitido = "CARGO_NAO_PERMITIDO";
        public const string ParametroForaDaFaixa = "PARAMETRO_FORA_DA_FAIXA";
        public const string LimiteLicencaAtingido = "LIMITE_LICENCA_ATINGIDO";
        public const string ErroInterno = "ERRO_INTERNO";

        /// <summary>O gateway de pagamento não respondeu ou falhou (spec 008, research R13): 503.</summary>
        public const string GatewayIndisponivel = "GATEWAY_INDISPONIVEL";
    }
}
