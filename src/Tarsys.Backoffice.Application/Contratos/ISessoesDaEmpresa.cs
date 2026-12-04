namespace Tarsys.Backoffice.Application.Contratos;

/// <summary>
/// O que a Gestao pede à Identidade ao desativar uma empresa (spec 004, research R8, Art. III): derrubar todas as
/// sessões dos acessos dela. Fica fora dos dois módulos, como a <see cref="IGestaoConsulta"/>; implementação na Infrastructure.
/// </summary>
public interface ISessoesDaEmpresa
{
    /// <summary>
    /// Encerra as sessões de login e revoga autorizações e tokens OIDC de todos os acessos da empresa, na transação
    /// do caso de uso. Não grava <c>AcessoRevogado</c>: o produto bloqueia pela configuração (<c>empresa.ativa</c>).
    /// </summary>
    Task RevogarTodasAsync(Guid empresaId, CancellationToken ct);
}
