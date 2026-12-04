using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;

/// <summary>
/// Esqueci a senha (spec FR-014; fluxo 06): sempre sucesso (a API responde 202), exista ou não o acesso. Só manda o
/// link (uso único, 1 h) para acesso ativo com e-mail confirmado; um link novo invalida o anterior.
/// </summary>
public sealed record EsqueciSenhaCommand(string CodigoEmpresa, string Usuario) : ICommand<Unit>;

public sealed class EsqueciSenhaValidator : AbstractValidator<EsqueciSenhaCommand>
{
    public EsqueciSenhaValidator()
    {
        RuleFor(x => x.CodigoEmpresa).NotEmpty().Must(c => c is not null && System.Text.RegularExpressions.Regex.IsMatch(c.Trim(), "^[A-Za-z0-9]{3,20}$"))
            .WithMessage("O código da empresa tem de 3 a 20 letras e dígitos.");
        RuleFor(x => x.Usuario).NotEmpty().Must(u => u is not null && System.Text.RegularExpressions.Regex.IsMatch(u.Trim(), "^[A-Za-z0-9._-]{3,30}$"))
            .WithMessage("O usuário tem de 3 a 30 letras, dígitos, ponto, hífen ou sublinhado.");
    }
}

public sealed class EsqueciSenhaHandler(
    IGestaoConsulta gestao,
    IAcessoRepositorio acessos,
    ISessaoRepositorio sessoes,
    IGeradorSegredo gerador,
    IFilaEmail fila,
    IEnderecosLogin enderecos,
    TimeProvider relogio) : ICommandHandler<EsqueciSenhaCommand, Unit>
{
    /// <summary>Validade do link de redefinição (fluxo 06).</summary>
    public static readonly TimeSpan Validade = TimeSpan.FromHours(1);

    public async Task<Result<Unit>> Handle(EsqueciSenhaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var nada = Result<Unit>.Success(Unit.Value);
        var empresa = await gestao.ObterEmpresaPorCodigoAsync(command.CodigoEmpresa, ct).ConfigureAwait(false);
        var usuario = Usuario.Criar(command.Usuario);
        if (empresa is not { Ativa: true } || !usuario.IsSuccess
            || await acessos.ObterPorUsuarioAsync(empresa.Id, usuario.Value.Valor, ct).ConfigureAwait(false) is not var (acesso, pessoa)
            || acesso.Situacao != SituacaoAcesso.Ativo
            || pessoa is not { Email: { } email, EmailConfirmado: true })
        {
            return nada;
        }

        var agora = relogio.GetUtcNow();
        foreach (var anterior in await sessoes.TokensValidosAsync(acesso.Id, FinalidadeToken.RedefinicaoSenha, agora, ct).ConfigureAwait(false))
        {
            anterior.Invalidar(agora);
        }

        var token = gerador.TokenLink();
        sessoes.Adicionar(TokenUsoUnico.Criar(acesso.Id, FinalidadeToken.RedefinicaoSenha, token, agora, Validade));
        fila.Enfileirar(ModelosEmail.RedefinicaoSenha(email, pessoa.Nome, empresa.Codigo, acesso.Usuario, enderecos.RedefinirSenha(token),
            (int)Validade.TotalMinutes));
        return nada;
    }
}

/// <summary>
/// Redefine a senha pelo link (spec FR-014, FR-024, FR-025): troca a senha, usa o link, desbloqueia e derruba todas as
/// sessões do acesso. Link vencido, usado, substituído ou de acesso que não está ativo → <c>LINK_INVALIDO</c>.
/// </summary>
public sealed record RedefinirSenhaCommand(string Token, string NovaSenha) : ICommand<Unit>;

public sealed class RedefinirSenhaValidator : AbstractValidator<RedefinirSenhaCommand>
{
    public RedefinirSenhaValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NovaSenha).NotEmpty();
    }
}

public sealed class RedefinirSenhaHandler(
    ISessaoRepositorio sessoes,
    IAcessoRepositorio acessos,
    IHashSenha hash,
    ISenhasComuns comuns,
    IParametros parametros,
    IRevogacaoSessoes revogacao,
    ICorrelacao correlacao,
    IOrigemRequest origem,
    TimeProvider relogio) : ICommandHandler<RedefinirSenhaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RedefinirSenhaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        if (await sessoes.ObterTokenAsync(TokenUsoUnico.Hash(command.Token), ct).ConfigureAwait(false) is not
            { Finalidade: FinalidadeToken.RedefinicaoSenha } token
            || !token.Valido(agora)
            || await acessos.ObterAsync(token.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa)
            || acesso.Situacao != SituacaoAcesso.Ativo)
        {
            return Senhas.LinkInvalido();
        }

        if (await Senhas.ValidarAsync(command.NovaSenha, acesso.Usuario, acesso.EmpresaId, parametros, comuns, ct).ConfigureAwait(false) is { } erro)
        {
            return erro;
        }

        token.Usar(agora);
        pessoa.DefinirSenha(hash.Gerar(command.NovaSenha));
        pessoa.Desbloquear();
        await revogacao.RevogarAsync(new Revogacao(acesso.Id, null, MotivoRevogacao.SenhaRedefinida, acesso.Produtos), ct).ConfigureAwait(false);
        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.SenhaRedefinida, null, acesso.EmpresaId, acesso.Id,
            origem.Ip, origem.Navegador, correlacao.Id, agora));
        return Result<Unit>.Success(Unit.Value);
    }
}
