using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Identidade.Integracao;

/// <summary>
/// Credencial de integração de uma empresa para um produto (spec 009, "Credenciais"): um cliente OIDC confidencial
/// (<c>client_credentials</c>) cujo segredo só o OpenIddict guarda, em hash. Autores nulos = sem <c>sub</c> no token
/// (chave do staff fora de Production).
/// </summary>
public sealed class CredencialIntegracao : Entity
{
    public const int DescricaoMinima = 3;
    public const int DescricaoMaxima = 150;

    private CredencialIntegracao()
    {
    }

    public Guid EmpresaId { get; private set; }
    public string Produto { get; private set; } = string.Empty;
    public string ClientId { get; private set; } = string.Empty;
    public string Descricao { get; private set; } = string.Empty;
    public DateTimeOffset CriadaEm { get; private set; }
    public Guid? CriadaPor { get; private set; }
    public DateTimeOffset? RevogadaEm { get; private set; }
    public Guid? RevogadaPor { get; private set; }
    public DateTimeOffset? SegredoTrocadoEm { get; private set; }

    public bool Ativa => RevogadaEm is null;

    public static CredencialIntegracao Criar(Guid empresaId, string produto, string clientId, string descricao, Guid? criadaPor, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(produto);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentNullException.ThrowIfNull(descricao);
        return new CredencialIntegracao
        {
            EmpresaId = empresaId,
            Produto = produto,
            ClientId = clientId,
            Descricao = descricao.Trim(),
            CriadaEm = agora,
            CriadaPor = criadaPor,
        };
    }

    /// <summary>Idempotente: revogar de novo não muda a data nem o autor.</summary>
    public void Revogar(Guid? por, DateTimeOffset agora)
    {
        if (!Ativa)
        {
            return;
        }

        RevogadaEm = agora;
        RevogadaPor = por;
    }

    public Result<Unit> TrocarSegredo(DateTimeOffset agora)
    {
        if (!Ativa)
        {
            return new Error(Error.Codigos.RegraNegocio, "A credencial está revogada: crie uma nova.");
        }

        SegredoTrocadoEm = agora;
        return Result<Unit>.Success(Unit.Value);
    }
}
