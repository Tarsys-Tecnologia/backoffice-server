using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Abstractions;

/// <summary>Caso de uso de escrita. Roda dentro de uma transação (decorator <c>Transacao</c>).</summary>
#pragma warning disable CA1040 // Interfaces marcadoras são o contrato do CQRS (padrão do CRM).
public interface ICommand<TResult>;

/// <summary>Caso de uso de leitura. Nunca altera estado.</summary>
public interface IQuery<TResult>;
#pragma warning restore CA1040

public interface ICommandHandler<in TCommand, TResult> where TCommand : ICommand<TResult>
{
    Task<Result<TResult>> Handle(TCommand command, CancellationToken ct);
}

public interface IQueryHandler<in TQuery, TResult> where TQuery : IQuery<TResult>
{
    Task<Result<TResult>> Handle(TQuery query, CancellationToken ct);
}

/// <summary>Despacha um command ou query pelo pipeline Log → Validacao → Transacao → Handler.</summary>
public interface IDispatcher
{
    Task<Result<TResult>> Send<TResult>(ICommand<TResult> command, CancellationToken ct);

    Task<Result<TResult>> Query<TResult>(IQuery<TResult> query, CancellationToken ct);
}

/// <summary>Um passo do pipeline (decorator). A ordem é a do registro em <c>AddApplication</c>.</summary>
public interface IComportamento<in TRequest, TResult>
{
    Task<Result<TResult>> Handle(TRequest request, Func<Task<Result<TResult>>> proximo, CancellationToken ct);
}

/// <summary>Transação compartilhada por todos os contextos de banco do request (research R3).</summary>
public interface IUnidadeDeTrabalho
{
    Task IniciarAsync(CancellationToken ct);

    /// <summary>
    /// Grava as alterações de todos os contextos e confirma a transação. Devolve o erro do catálogo quando um índice
    /// único recusa a gravação (a transação já foi desfeita); <c>null</c> quando confirmou.
    /// </summary>
    Task<Error?> ConfirmarAsync(CancellationToken ct);

    Task DesfazerAsync(CancellationToken ct);
}

/// <summary>Quem está fazendo a operação. Sem token, é o sistema (FR-009).</summary>
public interface IUsuarioAtual
{
    Guid? AcessoId { get; }

    Guid? EmpresaId { get; }

    string Nome { get; }
}

/// <summary>Registro (log) de cada caso de uso executado. Implementado na Infrastructure.</summary>
public interface IRegistroCasoDeUso
{
    void Concluido(string casoDeUso, double duracaoMs);

    void Falhou(string casoDeUso, string codigo, double duracaoMs);

    /// <summary>Liberação recusada por limite da licença (spec 007, Art. X): empresa, limite, alvo, máximo e uso. Sem dado pessoal.</summary>
    void LimiteAtingido(Guid empresaId, string limite, string alvo, int maximo, int usadas);
}

/// <summary>Identificador de correlação do request ou job atual (FR-004).</summary>
public interface ICorrelacao
{
    string Id { get; }
}

/// <summary>
/// De onde veio o request atual, para o registro de autenticação (spec 003, FR-027): IP já corrigido pelo proxy
/// confiável (FR-028) e navegador (User-Agent). Nulos fora de um request HTTP.
/// </summary>
public interface IOrigemRequest
{
    string? Ip { get; }

    string? Navegador { get; }
}

/// <summary>
/// Evento para outro sistema. <see cref="Dados"/> vira o corpo do evento, no mesmo nível do envelope
/// (<c>eventId</c>, <c>eventType</c>, <c>version</c>, <c>occurredAt</c>, <c>tenantId</c>, <c>correlationId</c>), como no CRM.
/// </summary>
public sealed record EventoIntegracao(string EventType, int Versao, Guid? EmpresaId, string Destino, object Dados);

/// <summary>Grava eventos na outbox, na transação do command (FR-010). A entrega é do worker.</summary>
public interface IOutbox
{
    /// <summary>Devolve o <c>eventId</c> gravado.</summary>
    Guid Gravar(EventoIntegracao evento);
}

/// <summary>
/// Registro explícito na auditoria, na transação do caso de uso, para o que não muda entidade auditada (spec 004,
/// research R10: reenvio da outbox, reprovisionamento). O detalhe vira o "depois", em JSON.
/// </summary>
public interface IAuditoria
{
    /// <summary>Registra a ação; <c>empresaId</c> é a empresa afetada (nulo = a de quem fez).</summary>
    void Registrar(string entidade, string entidadeId, string acao, object? detalhe, Guid? empresaId = null);
}

/// <summary>
/// Leitura de parâmetros com o valor já resolvido: Empresa → Sistema (FR-019). Chave inexistente é erro de
/// programação e lança <see cref="KeyNotFoundException"/>.
/// </summary>
public interface IParametros
{
    Task<T> ObterAsync<T>(string chave, Guid? empresaId, CancellationToken ct);
}

public sealed record DestinatarioEmail(string Email, string? Nome);

/// <summary>E-mail a enviar (contracts/outbox-email.md). O remetente vem da configuração, não da mensagem.</summary>
public sealed record MensagemEmail(IReadOnlyList<DestinatarioEmail> Para, string Assunto, string Html, string Texto, string Categoria);

/// <summary>Envio imediato, com a pessoa esperando (ex.: código do 2FA). Falha volta como Result de erro (FR-016a).</summary>
public interface IEnvioEmail
{
    Task<Result<Unit>> EnviarAsync(MensagemEmail mensagem, CancellationToken ct);
}

/// <summary>Envio pela fila (convite, redefinição, avisos): grava cifrado na outbox, na transação do command (FR-016a).</summary>
public interface IFilaEmail
{
    Guid Enfileirar(MensagemEmail mensagem);
}
