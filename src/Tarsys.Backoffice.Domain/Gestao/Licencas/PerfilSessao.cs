namespace Tarsys.Backoffice.Domain.Gestao.Licencas;

/// <summary>
/// Perfil de sessão de um produto. Cada valor <c>null</c> herda o padrão do Sistema. Os tetos são técnicos
/// (fixos no código); o ocioso × máximo é conferido na aplicação, que conhece o Sistema.
/// </summary>
public sealed record PerfilSessao(
    int? TokenAcessoMinutos,
    int? ColaboradorOciosoMinutos,
    int? ColaboradorMaximoHoras,
    int? PrivilegiadaOciosoMinutos,
    int? PrivilegiadaMaximoHoras)
{
    public const int TokenMinimo = 5;
    public const int TokenMaximo = 15;
    public const int OciosoMinimo = 5;
    public const int OciosoMaximo = 10080;
    public const int MaximoMinimo = 1;
    public const int MaximoMaximo = 720;

    public static readonly PerfilSessao Vazio = new(null, null, null, null, null);
}
