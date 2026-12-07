namespace Tarsys.Backoffice.Application.Contratos;

/// <summary>
/// Trava de limite (spec 007, R8): segura as chaves até o fim da transação do command, para duas liberações simultâneas
/// não darem a mesma última vaga. As chaves são travadas em ordem ordinal (sem deadlock entre pedidos com vários produtos).
/// </summary>
public interface ITravaLimites
{
    Task TravarAsync(IEnumerable<string> chaves, CancellationToken ct);
}
