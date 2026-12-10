using Tarsys.Backoffice.Application.Abstractions;

namespace Tarsys.Backoffice.Application.Contratos;

/// <summary>
/// O que a Gestao lê da Identidade para a cobrança (spec 008, research R14, Art. III): os Administradores ativos com
/// e-mail (destinatários dos avisos de fatura) e o e-mail de quem pede o Pix. Fora dos dois módulos, como a
/// <see cref="IGestaoConsulta"/>; implementação na Infrastructure.
/// </summary>
public interface IContatosDaEmpresa
{
    Task<IReadOnlyList<DestinatarioEmail>> AdministradoresAsync(Guid empresaId, CancellationToken ct);

    Task<string?> EmailDoAcessoAsync(Guid acessoId, CancellationToken ct);

    /// <summary>O acesso é Administrador ativo da empresa agora (relido no banco a cada pedido, R11)?</summary>
    Task<bool> AdministradorAtivoAsync(Guid empresaId, Guid acessoId, CancellationToken ct);
}
