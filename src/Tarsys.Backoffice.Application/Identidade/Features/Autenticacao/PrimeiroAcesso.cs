using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Application.Identidade.Features.Autenticacao;

/// <summary>Manda (ou reenvia) o convite de um acesso pendente com e-mail (spec FR-012; fluxo 04).</summary>
public sealed record EnviarConviteCommand(Guid AcessoId) : ICommand<Unit>;

/// <summary>Dados do convite para a tela de definir senha. O token vem no corpo, nunca no caminho da URL.</summary>
public sealed record ConsultarConviteQuery(string Token) : IQuery<DadosConvite>;

public sealed record DadosConvite(string CodigoEmpresa, string Usuario, string Nome, int TamanhoMinimoSenha, int TamanhoMaximoSenha,
    DateTimeOffset ValidaAte);

/// <summary>Aceita o convite: define a senha, confirma o e-mail e ativa o acesso.</summary>
public sealed record AtivarCommand(string Token, string NovaSenha) : ICommand<Unit>;

/// <summary>Troca obrigatória (etapa <c>TrocarSenha</c>) ou voluntária (sessão completa, com a senha atual).</summary>
public sealed record TrocarSenhaCommand(Guid SessaoId, string? SenhaAtual, string NovaSenha) : ICommand<ResultadoEtapa>;

internal static class Senhas
{
    internal const int TamanhoMaximo = 128;

    internal static async Task<Error?> ValidarAsync(string senha, string usuario, Guid empresaId, IParametros parametros,
        ISenhasComuns comuns, CancellationToken ct)
    {
        var minimo = await parametros.ObterAsync<int>("auth.senha.tamanhoMinimo", empresaId, ct).ConfigureAwait(false);
        return senha.Length > TamanhoMaximo
            ? Error.Validacao(new Dictionary<string, string[]> { [PoliticaSenha.Campo] = [$"A senha tem no máximo {TamanhoMaximo} caracteres."] })
            : PoliticaSenha.Validar(senha, usuario, minimo, comuns.Contem);
    }

    internal static Error LinkInvalido() => new(Error.Codigos.LinkInvalido, "Este link venceu ou já foi usado. Peça um novo.");
}

public sealed class EnviarConviteHandler(
    IAcessoRepositorio acessos,
    ISessaoRepositorio sessoes,
    IGestaoConsulta gestao,
    IGeradorSegredo gerador,
    IFilaEmail fila,
    IEnderecosLogin enderecos,
    IParametros parametros,
    TimeProvider relogio) : ICommandHandler<EnviarConviteCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EnviarConviteCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        if (await acessos.ObterAsync(command.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa))
        {
            return new Error(Error.Codigos.NaoEncontrado, "Acesso não encontrado.");
        }

        if (pessoa.Email is null)
        {
            return new Error(Error.Codigos.RegraNegocio, "O acesso não tem e-mail: use a senha provisória.");
        }

        if (acesso.Situacao != SituacaoAcesso.Pendente)
        {
            return new Error(Error.Codigos.Conflito, "Só um acesso pendente recebe convite.");
        }

        foreach (var anterior in await sessoes.TokensValidosAsync(acesso.Id, FinalidadeToken.Convite, agora, ct).ConfigureAwait(false))
        {
            anterior.Invalidar(agora);
        }

        var empresa = await gestao.ObterEmpresaAsync(acesso.EmpresaId, ct).ConfigureAwait(false)
                      ?? throw new InvalidOperationException($"Empresa {acesso.EmpresaId} do acesso {acesso.Id} não existe.");
        var horas = await parametros.ObterAsync<int>("auth.convite.validadeHoras", acesso.EmpresaId, ct).ConfigureAwait(false);
        var token = gerador.TokenLink();
        sessoes.Adicionar(TokenUsoUnico.Criar(acesso.Id, FinalidadeToken.Convite, token, agora, TimeSpan.FromHours(horas)));
        fila.Enfileirar(ModelosEmail.Convite(pessoa.Email, pessoa.Nome, empresa.Codigo, empresa.Nome, acesso.Usuario, enderecos.Ativar(token), horas));
        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class ConsultarConviteHandler(
    ISessaoRepositorio sessoes,
    IAcessoRepositorio acessos,
    IGestaoConsulta gestao,
    IParametros parametros,
    TimeProvider relogio) : IQueryHandler<ConsultarConviteQuery, DadosConvite>
{
    public async Task<Result<DadosConvite>> Handle(ConsultarConviteQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await sessoes.ObterTokenAsync(TokenUsoUnico.Hash(query.Token ?? string.Empty), ct).ConfigureAwait(false) is not
            { Finalidade: FinalidadeToken.Convite } token
            || !token.Valido(relogio.GetUtcNow())
            || await acessos.ObterAsync(token.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa)
            || await gestao.ObterEmpresaAsync(acesso.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Senhas.LinkInvalido();
        }

        var minimo = await parametros.ObterAsync<int>("auth.senha.tamanhoMinimo", acesso.EmpresaId, ct).ConfigureAwait(false);
        return Result<DadosConvite>.Success(new DadosConvite(empresa.Codigo, acesso.Usuario, pessoa.Nome, minimo, Senhas.TamanhoMaximo, token.ExpiraEm));
    }
}

public sealed class AtivarValidator : AbstractValidator<AtivarCommand>
{
    public AtivarValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NovaSenha).NotEmpty();
    }
}

public sealed class AtivarHandler(
    ISessaoRepositorio sessoes,
    IAcessoRepositorio acessos,
    IHashSenha hash,
    ISenhasComuns comuns,
    IParametros parametros,
    ICorrelacao correlacao,
    TimeProvider relogio) : ICommandHandler<AtivarCommand, Unit>
{
    public async Task<Result<Unit>> Handle(AtivarCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        if (await sessoes.ObterTokenAsync(TokenUsoUnico.Hash(command.Token), ct).ConfigureAwait(false) is not
            { Finalidade: FinalidadeToken.Convite } token
            || !token.Valido(agora)
            || await acessos.ObterAsync(token.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa)
            || acesso.Situacao != SituacaoAcesso.Pendente)
        {
            return Senhas.LinkInvalido();
        }

        if (await Senhas.ValidarAsync(command.NovaSenha, acesso.Usuario, acesso.EmpresaId, parametros, comuns, ct).ConfigureAwait(false) is { } erro)
        {
            return erro;
        }

        token.Usar(agora);
        pessoa.DefinirSenha(hash.Gerar(command.NovaSenha));
        pessoa.ConfirmarEmail();
        acesso.Ativar(agora);
        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.ConviteAceito, null, acesso.EmpresaId, acesso.Id,
            null, null, correlacao.Id, agora));
        return Result<Unit>.Success(Unit.Value);
    }
}

public sealed class TrocarSenhaValidator : AbstractValidator<TrocarSenhaCommand>
{
    public TrocarSenhaValidator() => RuleFor(x => x.NovaSenha).NotEmpty();
}

public sealed class TrocarSenhaHandler(
    ISessaoRepositorio sessoes,
    IAcessoRepositorio acessos,
    IHashSenha hash,
    ISenhasComuns comuns,
    IParametros parametros,
    IRevogacaoSessoes revogacao,
    ICorrelacao correlacao,
    TimeProvider relogio) : ICommandHandler<TrocarSenhaCommand, ResultadoEtapa>
{
    public async Task<Result<ResultadoEtapa>> Handle(TrocarSenhaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        if (await sessoes.ObterSessaoAsync(command.SessaoId, ct).ConfigureAwait(false) is not { EncerradaEm: null } sessao
            || sessao.EtapaPendente == EtapaLogin.CodigoEmail
            || await acessos.ObterAsync(sessao.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa))
        {
            return new Error(Error.Codigos.NaoAutorizado, "Sessão de login vencida ou com o código pendente.");
        }

        // Na troca obrigatória a sessão já provou a senha provisória; na voluntária, a senha atual é exigida (FR-009).
        if (sessao.EtapaPendente != EtapaLogin.TrocarSenha
            && (command.SenhaAtual is null || pessoa.HashSenha is null || !hash.Conferir(pessoa.HashSenha, command.SenhaAtual).Confere))
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["senhaAtual"] = ["Senha atual incorreta."] });
        }

        if (await Senhas.ValidarAsync(command.NovaSenha, acesso.Usuario, acesso.EmpresaId, parametros, comuns, ct).ConfigureAwait(false) is { } erro)
        {
            return erro;
        }

        if (pessoa.PrecisaTrocarSenha && pessoa.HashSenha is not null && hash.Conferir(pessoa.HashSenha, command.NovaSenha).Confere)
        {
            return Error.Validacao(new Dictionary<string, string[]> { [PoliticaSenha.Campo] = ["A nova senha precisa ser diferente da provisória."] });
        }

        pessoa.DefinirSenha(hash.Gerar(command.NovaSenha));
        if (acesso.Situacao == SituacaoAcesso.Pendente)
        {
            acesso.Ativar(agora);
        }

        sessao.ConcluirTrocaDeSenha();
        sessao.RegistrarAtividade(agora);
        await revogacao.RevogarAsync(acesso.Id, sessao.Id, ct).ConfigureAwait(false);
        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.SenhaTrocada, null, acesso.EmpresaId, acesso.Id,
            null, null, correlacao.Id, agora));
        return Result<ResultadoEtapa>.Success(new ResultadoEtapa(false, null));
    }
}
