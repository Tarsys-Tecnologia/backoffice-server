using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade;

internal static class ErrosIdentidade
{
    internal static Error Campo(string campo, string mensagem) =>
        Error.Validacao(new Dictionary<string, string[]> { [campo] = [mensagem] });
}
