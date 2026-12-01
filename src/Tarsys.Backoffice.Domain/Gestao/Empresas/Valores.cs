using System.Text.RegularExpressions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Empresas;

/// <summary>Código da empresa: 3 a 20 letras e dígitos, guardado em maiúsculas, único e imutável (ADR-0005).</summary>
public readonly partial record struct CodigoEmpresa
{
    private CodigoEmpresa(string valor) => Valor = valor;

    public string Valor { get; }

    public static Result<CodigoEmpresa> Criar(string? codigo)
    {
        var normalizado = (codigo ?? string.Empty).Trim().ToUpperInvariant();
        return Formato().IsMatch(normalizado)
            ? Result<CodigoEmpresa>.Success(new CodigoEmpresa(normalizado))
            : Erros.Campo("codigo", "O código da empresa tem de 3 a 20 letras e dígitos, sem espaço nem acento.");
    }

    [GeneratedRegex("^[A-Z0-9]{3,20}$")]
    private static partial Regex Formato();
}

/// <summary>
/// CPF (11 dígitos) ou CNPJ (14 posições, numérico ou alfanumérico — IN RFB 2.229/2024), sem pontuação,
/// com os dígitos verificadores conferidos (research R6 da spec 002).
/// </summary>
public static partial class Documento
{
    private static readonly int[] _pesosCnpj1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
    private static readonly int[] _pesosCnpj2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

    /// <summary>Devolve <c>null</c> se válido; erro de validação no campo <c>documento</c> se não.</summary>
    public static Error? Validar(string documento)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var valido = documento.Length switch
        {
            11 => CpfValido(documento),
            14 => CnpjValido(documento),
            _ => false,
        };
        return valido ? null : Erros.Campo("documento", "Informe um CPF ou CNPJ válido, sem pontuação.");
    }

    private static bool CpfValido(string cpf)
    {
        if (!SoDigitos().IsMatch(cpf) || cpf.Distinct().Count() == 1)
        {
            return false;
        }

        return Dv(cpf[..9], 10) == cpf[9] - '0' && Dv(cpf[..10], 11) == cpf[10] - '0';

        static int Dv(string parte, int pesoInicial)
        {
            var soma = 0;
            for (var i = 0; i < parte.Length; i++)
            {
                soma += (parte[i] - '0') * (pesoInicial - i);
            }

            return soma * 10 % 11 % 10;
        }
    }

    private static bool CnpjValido(string cnpj)
    {
        if (!FormatoCnpj().IsMatch(cnpj) || cnpj.Distinct().Count() == 1)
        {
            return false;
        }

        var dv1 = Dv(cnpj[..12], _pesosCnpj1);
        var dv2 = Dv(cnpj[..12] + dv1, _pesosCnpj2);
        return cnpj[12] - '0' == dv1 && cnpj[13] - '0' == dv2;

        static int Dv(string parte, int[] pesos)
        {
            var soma = 0;
            for (var i = 0; i < parte.Length; i++)
            {
                soma += (parte[i] - '0') * pesos[i]; // valor do caractere = código ASCII − 48 (letras inclusive)
            }

            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }
    }

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex SoDigitos();

    [GeneratedRegex("^[A-Z0-9]{12}[0-9]{2}$")]
    private static partial Regex FormatoCnpj();
}

/// <summary>Fuso horário IANA (ex.: <c>America/Araguaina</c>) — research R5.</summary>
public static class FusoHorario
{
    public const string Padrao = "America/Araguaina";

    public static Error? Validar(string fuso)
    {
        ArgumentNullException.ThrowIfNull(fuso);
        var iana = fuso == "UTC" || fuso.Contains('/', StringComparison.Ordinal);
        return iana && TimeZoneInfo.TryFindSystemTimeZoneById(fuso, out _)
            ? null
            : Erros.Campo("fusoHorario", "Informe um fuso horário IANA válido, por exemplo America/Araguaina.");
    }
}

internal static class Erros
{
    internal static Error Campo(string campo, string mensagem) =>
        Error.Validacao(new Dictionary<string, string[]> { [campo] = [mensagem] });
}
