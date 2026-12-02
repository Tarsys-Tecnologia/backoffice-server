using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;

/// <summary>
/// Sair (spec FR-021; fluxo 08): encerra a sessão de login. Como cada token e renovação confere a sessão
/// (<c>EmitirTokenCommand</c>), nenhum produto aberto nela renova mais. Sem sessão, não faz nada (idempotente).
/// </summary>
public sealed record EncerrarSessaoCommand(Guid? SessaoId, string? Ip, string? Navegador) : ICommand<Unit>;

public sealed class EncerrarSessaoHandler(ISessaoRepositorio sessoes, IAcessoRepositorio acessos, ICorrelacao correlacao, TimeProvider relogio)
    : ICommandHandler<EncerrarSessaoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EncerrarSessaoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.SessaoId is not { } id || await sessoes.ObterSessaoAsync(id, ct).ConfigureAwait(false) is not { EncerradaEm: null } sessao)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        var agora = relogio.GetUtcNow();
        sessao.Encerrar(agora);
        var empresaId = (await acessos.ObterAsync(sessao.AcessoId, ct).ConfigureAwait(false))?.Acesso.EmpresaId;
        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.Saida, null, empresaId, sessao.AcessoId,
            command.Ip, command.Navegador, correlacao.Id, agora));
        return Result<Unit>.Success(Unit.Value);
    }
}
