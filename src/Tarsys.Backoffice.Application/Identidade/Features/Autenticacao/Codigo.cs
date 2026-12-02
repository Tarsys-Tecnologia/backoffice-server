using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;

/// <summary>Código de 6 dígitos da etapa <c>CodigoEmail</c> (spec FR-008; fluxo 03).</summary>
public sealed record ConfirmarCodigoCommand(Guid SessaoId, string Codigo) : ICommand<ResultadoEtapa>;

/// <summary>Reenvia o código (só depois de 60 s; o anterior deixa de valer).</summary>
public sealed record ReenviarCodigoCommand(Guid SessaoId) : ICommand<ResultadoReenvio>;

/// <summary>
/// Resultado de uma etapa. A recusa é sucesso do caso de uso (<see cref="Recusado"/>), para a transação gravar a tentativa;
/// a API responde <c>CODIGO_INVALIDO</c>. <see cref="Etapa"/> nulo = concluído.
/// </summary>
public sealed record ResultadoEtapa(bool Recusado, string? Etapa);

/// <summary><see cref="EsperaSegundos"/> &gt; 0 = cedo demais (a API responde 429 com <c>Retry-After</c>).</summary>
public sealed record ResultadoReenvio(int EsperaSegundos);

public sealed class ConfirmarCodigoValidator : AbstractValidator<ConfirmarCodigoCommand>
{
    public ConfirmarCodigoValidator() => RuleFor(x => x.Codigo).NotEmpty().Matches("^[0-9]{6}$").WithMessage("O código tem 6 dígitos.");
}

internal static class EtapaCodigo
{
    internal static Error SemSessao() => new(Error.Codigos.NaoAutorizado, "Sessão de login vencida ou sem a etapa do código. Entre de novo.");

    /// <summary>Cria o código, guarda o hash e manda o e-mail na hora (a pessoa está esperando, FR-016a da 001).</summary>
    internal static async Task<Result<Unit>> EnviarAsync(Guid sessaoId, Guid empresaId, Pessoa pessoa, ISessaoRepositorio sessoes,
        IGeradorSegredo gerador, IEnvioEmail email, IParametros parametros, DateTimeOffset agora, CancellationToken ct)
    {
        var validade = await parametros.ObterAsync<int>("auth.codigoEmail.validadeMinutos", empresaId, ct).ConfigureAwait(false);
        var codigo = gerador.Codigo();
        sessoes.Adicionar(CodigoVerificacao.Criar(sessaoId, codigo, agora, TimeSpan.FromMinutes(validade)));
        return await email.EnviarAsync(ModelosEmail.Codigo(pessoa.Email!, pessoa.Nome, codigo, validade), ct).ConfigureAwait(false);
    }
}

public sealed class ConfirmarCodigoHandler(ISessaoRepositorio sessoes, IAcessoRepositorio acessos, ICorrelacao correlacao, IOrigemRequest origem, TimeProvider relogio)
    : ICommandHandler<ConfirmarCodigoCommand, ResultadoEtapa>
{
    public async Task<Result<ResultadoEtapa>> Handle(ConfirmarCodigoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        if (await sessoes.ObterSessaoAsync(command.SessaoId, ct).ConfigureAwait(false) is not { EncerradaEm: null, EtapaPendente: EtapaLogin.CodigoEmail } sessao
            || await sessoes.ObterCodigoVivoAsync(sessao.Id, ct).ConfigureAwait(false) is not { } codigo
            || await acessos.ObterAsync(sessao.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa))
        {
            return EtapaCodigo.SemSessao();
        }

        if (!codigo.Conferir(command.Codigo, agora).IsSuccess)
        {
            if (codigo.Esgotado)
            {
                // Depois de 5 erros a sessão parcial acaba: a pessoa recomeça pelo usuário e senha (fluxo 03).
                sessao.Encerrar(agora);
            }

            sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.CodigoFalha, codigo.Esgotado ? "Esgotado" : "CodigoErrado",
                acesso.EmpresaId, acesso.Id, origem.Ip, origem.Navegador, correlacao.Id, agora));
            return Result<ResultadoEtapa>.Success(new ResultadoEtapa(true, null));
        }

        EtapaLogin? proxima = pessoa.PrecisaTrocarSenha ? EtapaLogin.TrocarSenha : null;
        sessao.ConcluirCodigo(proxima);
        sessao.RegistrarAtividade(agora);
        return Result<ResultadoEtapa>.Success(new ResultadoEtapa(false, proxima?.ToString()));
    }
}

public sealed class ReenviarCodigoHandler(
    ISessaoRepositorio sessoes,
    IAcessoRepositorio acessos,
    IGeradorSegredo gerador,
    IEnvioEmail email,
    IParametros parametros,
    ICorrelacao correlacao,
    IOrigemRequest origem,
    TimeProvider relogio) : ICommandHandler<ReenviarCodigoCommand, ResultadoReenvio>
{
    public async Task<Result<ResultadoReenvio>> Handle(ReenviarCodigoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        if (await sessoes.ObterSessaoAsync(command.SessaoId, ct).ConfigureAwait(false) is not { EncerradaEm: null, EtapaPendente: EtapaLogin.CodigoEmail } sessao
            || await acessos.ObterAsync(sessao.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa))
        {
            return EtapaCodigo.SemSessao();
        }

        var anterior = await sessoes.ObterCodigoVivoAsync(sessao.Id, ct).ConfigureAwait(false);
        if (anterior?.EsperaParaReenvio(agora) is { } espera && espera > TimeSpan.Zero)
        {
            return Result<ResultadoReenvio>.Success(new ResultadoReenvio((int)Math.Ceiling(espera.TotalSeconds)));
        }

        anterior?.Invalidar(agora);
        var enviado = await EtapaCodigo.EnviarAsync(sessao.Id, acesso.EmpresaId, pessoa, sessoes, gerador, email, parametros, agora, ct)
            .ConfigureAwait(false);
        if (!enviado.IsSuccess)
        {
            return enviado.Error!;
        }

        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.CodigoEnviado, "Reenvio", acesso.EmpresaId, acesso.Id,
            origem.Ip, origem.Navegador, correlacao.Id, agora));
        return Result<ResultadoReenvio>.Success(new ResultadoReenvio(0));
    }
}
