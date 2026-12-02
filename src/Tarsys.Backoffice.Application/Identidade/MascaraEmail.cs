namespace Tarsys.Backoffice.Application.Identidade;

/// <summary>E-mail para mostrar na tela do código: primeira letra + <c>•••</c> + domínio (docs/front/02 e 03).</summary>
public static class MascaraEmail
{
    public static string? Aplicar(string? email)
    {
        var arroba = email?.IndexOf('@', StringComparison.Ordinal) ?? -1;
        return arroba <= 0 ? null : $"{email![0]}•••{email[arroba..]}";
    }
}
