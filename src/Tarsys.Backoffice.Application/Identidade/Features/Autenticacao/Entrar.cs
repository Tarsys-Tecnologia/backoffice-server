using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;

/// <summary>Código da empresa + usuário + senha (spec FR-006, FR-007; contrato autenticacao-api).</summary>
public sealed record EntrarCommand(string CodigoEmpresa, string Usuario, string Senha)
    : ICommand<ResultadoEntrar>;

/// <summary>
/// Resultado do login. A recusa é um sucesso do caso de uso com <see cref="Recusado"/> = <c>true</c>, para a transação
/// gravar o registro de autenticação; a API responde <c>CREDENCIAIS_INVALIDAS</c>.
/// </summary>
/// <remarks><see cref="Etapa"/>: <c>CodigoEmail</c>, <c>TrocarSenha</c> ou nulo (concluído); texto, para a API não depender do domínio.</remarks>
public sealed record ResultadoEntrar(bool Recusado, Guid? SessaoId, string? Etapa, string? EmailMascarado = null)
{
    public static readonly ResultadoEntrar Recusa = new(true, null, null);
}

public sealed class EntrarValidator : AbstractValidator<EntrarCommand>
{
    public EntrarValidator()
    {
        RuleFor(x => x.CodigoEmpresa).NotEmpty().Must(c => c is not null && System.Text.RegularExpressions.Regex.IsMatch(c.Trim(), "^[A-Za-z0-9]{3,20}$"))
            .WithMessage("O código da empresa tem de 3 a 20 letras e dígitos.");
        RuleFor(x => x.Usuario).NotEmpty().Must(u => u is not null && System.Text.RegularExpressions.Regex.IsMatch(u.Trim(), "^[A-Za-z0-9._-]{3,30}$"))
            .WithMessage("O usuário tem de 3 a 30 letras, dígitos, ponto, hífen ou sublinhado.");
        RuleFor(x => x.Senha).NotEmpty().MaximumLength(128);
    }
}

public sealed class EntrarHandler(
    IGestaoConsulta gestao,
    IAcessoRepositorio acessos,
    ISessaoRepositorio sessoes,
    IHashSenha hash,
    IGeradorSegredo gerador,
    IEnvioEmail email,
    IFilaEmail fila,
    IParametros parametros,
    ICorrelacao correlacao,
    IOrigemRequest origem,
    TimeProvider relogio) : ICommandHandler<EntrarCommand, ResultadoEntrar>
{
    // Hash de uma senha aleatória: conferido quando o acesso não existe, para o tempo de resposta não denunciar o motivo (FR-007).
    private static string? _hashFicticio;

    public async Task<Result<ResultadoEntrar>> Handle(EntrarCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        var empresa = await gestao.ObterEmpresaPorCodigoAsync(command.CodigoEmpresa, ct).ConfigureAwait(false);
        if (empresa is null || !empresa.Ativa)
        {
            return Recusar(command, empresa is null ? "EmpresaInexistente" : "EmpresaDesativada", empresa?.Id, null, agora);
        }

        var usuario = Usuario.Criar(command.Usuario);
        var encontrado = usuario.IsSuccess
            ? await acessos.ObterPorUsuarioAsync(empresa.Id, usuario.Value.Valor, ct).ConfigureAwait(false)
            : null;
        if (encontrado is not var (acesso, pessoa) || pessoa.HashSenha is null)
        {
            return Recusar(command, encontrado is null ? "UsuarioInexistente" : "SemSenha", empresa.Id, encontrado?.Acesso.Id, agora);
        }

        // A senha é conferida antes de olhar o bloqueio: o tempo de resposta é o mesmo nos dois casos (SC-003).
        var (confere, novoHash) = hash.Conferir(pessoa.HashSenha, command.Senha);
        if (pessoa.Bloqueada(agora))
        {
            return Registrar(EventoAutenticacao.LoginFalha, "Bloqueada", empresa.Id, acesso.Id, agora);
        }

        if (!confere)
        {
            var tentativas = await parametros.ObterAsync<int>("auth.bloqueio.tentativas", empresa.Id, ct).ConfigureAwait(false);
            var minutos = await parametros.ObterAsync<int>("auth.bloqueio.minutos", empresa.Id, ct).ConfigureAwait(false);
            if (pessoa.RegistrarErroDeSenha(agora, tentativas, minutos))
            {
                sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.Bloqueio, null, empresa.Id, acesso.Id,
                    origem.Ip, origem.Navegador, correlacao.Id, agora));
                if (pessoa.Email is not null)
                {
                    fila.Enfileirar(ModelosEmail.Bloqueio(pessoa.Email, pessoa.Nome, minutos));
                }
            }

            return Registrar(EventoAutenticacao.LoginFalha, "SenhaErrada", empresa.Id, acesso.Id, agora);
        }

        pessoa.RegistrarAcerto();

        var motivo = acesso.Situacao switch
        {
            SituacaoAcesso.Desativado => "AcessoDesativado",
            SituacaoAcesso.Pendente when !pessoa.PrecisaTrocarSenha => "AcessoPendente",
            _ when pessoa.SenhaProvisoriaVencida(agora) => "SenhaProvisoriaVencida",
            _ => null,
        };
        if (motivo is not null)
        {
            return Registrar(EventoAutenticacao.LoginFalha, motivo, empresa.Id, acesso.Id, agora);
        }

        if (novoHash is not null)
        {
            pessoa.AtualizarHash(novoHash);
        }

        EtapaLogin? etapa = pessoa.ExigeCodigo(acesso.Cargo) ? EtapaLogin.CodigoEmail
            : pessoa.PrecisaTrocarSenha ? EtapaLogin.TrocarSenha
            : null;
        var sessao = SessaoLogin.Iniciar(acesso.Id, etapa, origem.Ip, origem.Navegador, agora);
        sessoes.Adicionar(sessao);
        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.LoginSucesso, etapa?.ToString(), empresa.Id, acesso.Id,
            origem.Ip, origem.Navegador, correlacao.Id, agora));
        if (etapa == EtapaLogin.CodigoEmail)
        {
            var enviado = await EtapaCodigo.EnviarAsync(sessao.Id, empresa.Id, pessoa, sessoes, gerador, email, parametros, agora, ct)
                .ConfigureAwait(false);
            if (!enviado.IsSuccess)
            {
                return enviado.Error!;
            }

            sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.CodigoEnviado, null, empresa.Id, acesso.Id,
                origem.Ip, origem.Navegador, correlacao.Id, agora));
        }

        return Result<ResultadoEntrar>.Success(new ResultadoEntrar(false, sessao.Id, etapa?.ToString(),
            etapa == EtapaLogin.CodigoEmail ? MascaraEmail.Aplicar(pessoa.Email) : null));
    }

    private Result<ResultadoEntrar> Recusar(EntrarCommand command, string motivo, Guid? empresaId, Guid? acessoId, DateTimeOffset agora)
    {
        _hashFicticio ??= hash.Gerar(Guid.NewGuid().ToString("N"));
        hash.Conferir(_hashFicticio, command.Senha);
        return Registrar(EventoAutenticacao.LoginFalha, motivo, empresaId, acessoId, agora);
    }

    private Result<ResultadoEntrar> Registrar(EventoAutenticacao evento, string motivo, Guid? empresaId,
        Guid? acessoId, DateTimeOffset agora)
    {
        sessoes.Registrar(RegistroAutenticacao.Registrar(evento, motivo, empresaId, acessoId, origem.Ip, origem.Navegador, correlacao.Id, agora));
        return Result<ResultadoEntrar>.Success(ResultadoEntrar.Recusa);
    }
}
