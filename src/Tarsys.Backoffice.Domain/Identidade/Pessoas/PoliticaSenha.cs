using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade.Pessoas;

/// <summary>Política de senha (spec FR-005, research R6): tamanho mínimo do parâmetro, sem exigir símbolos.</summary>
public static class PoliticaSenha
{
    public const string Campo = "novaSenha";

    /// <param name="senha">Senha nova.</param>
    /// <param name="usuario">Nome de usuário do acesso (a senha não pode ser igual).</param>
    /// <param name="tamanhoMinimo">Parâmetro <c>auth.senha.tamanhoMinimo</c>.</param>
    /// <param name="ehComum">Consulta à lista de senhas comuns.</param>
    public static Error? Validar(string? senha, string usuario, int tamanhoMinimo, Func<string, bool> ehComum)
    {
        ArgumentNullException.ThrowIfNull(ehComum);
        senha ??= string.Empty;
        if (senha.Length < tamanhoMinimo)
        {
            return ErrosIdentidade.Campo(Campo, $"A senha precisa de pelo menos {tamanhoMinimo} caracteres.");
        }

        if (string.Equals(senha.Trim(), (usuario ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return ErrosIdentidade.Campo(Campo, "A senha não pode ser igual ao usuário.");
        }

        return ehComum(senha)
            ? ErrosIdentidade.Campo(Campo, "Esta senha é muito comum. Escolha outra.")
            : null;
    }
}
