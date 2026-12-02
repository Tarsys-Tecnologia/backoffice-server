using System.Text.RegularExpressions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade.Acessos;

/// <summary>Cargos fixos e iguais em todos os produtos (visão §7.2).</summary>
public enum Cargo
{
    StaffTarsys,
    Administrador,
    Gerente,
    Colaborador,
}

public enum SituacaoAcesso
{
    Pendente,
    Ativo,
    Desativado,
}

public static class CargoRegras
{
    /// <summary>Administrador, Gerente e Staff: e-mail e código do e-mail obrigatórios, sessão privilegiada.</summary>
    public static bool Privilegiado(this Cargo cargo) => cargo != Cargo.Colaborador;

    /// <summary>Administrador e Staff valem para todas as unidades (<c>unidades = "*"</c> no token).</summary>
    public static bool TodasAsUnidades(this Cargo cargo) => cargo is Cargo.Administrador or Cargo.StaffTarsys;
}

/// <summary>Nome de usuário: 3 a 30 caracteres, minúsculas, dígitos, <c>.</c>, <c>-</c>, <c>_</c> (data-model.md <c>Acesso.Usuario</c>).</summary>
public sealed partial record Usuario
{
    private Usuario(string valor) => Valor = valor;

    public string Valor { get; }

    public static Result<Usuario> Criar(string? valor)
    {
        var limpo = (valor ?? string.Empty).Trim().ToLowerInvariant();
        return Formato().IsMatch(limpo)
            ? Result<Usuario>.Success(new Usuario(limpo))
            : ErrosIdentidade.Campo("usuario", "O usuário tem de 3 a 30 letras minúsculas, dígitos, ponto, hífen ou sublinhado.");
    }

    [GeneratedRegex("^[a-z0-9._-]{3,30}$")]
    private static partial Regex Formato();
}
