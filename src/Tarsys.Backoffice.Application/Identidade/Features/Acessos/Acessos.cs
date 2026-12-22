using System.Globalization;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.Application.Identidade.Features.Acessos;

/// <summary>
/// Cria um acesso numa empresa: pelo staff (spec 003, FR-030 e FR-031a) ou pela área "Minha empresa" (spec 005), com as
/// regras do <see cref="Solicitante"/> (<see cref="PoliticaAcessos"/>).
/// </summary>
public sealed record CriarAcessoCommand(
    Guid EmpresaId,
    string Nome,
    string Usuario,
    string? Email,
    string Cargo,
    IReadOnlyList<Guid> Unidades,
    IReadOnlyList<string> Produtos,
    bool DoisFatores,
    Solicitante Solicitante) : ICommand<AcessoCriado>;

/// <summary><see cref="Situacao"/> em texto, para a API não depender do domínio.</summary>
public sealed record AcessoCriado(Guid Id, string Situacao);

/// <summary>Nome, e-mail e código do e-mail: só o staff altera (spec 005, research R5).</summary>
public sealed record DadosPessoaAcesso(string Nome, string? Email, bool DoisFatores);

/// <summary><paramref name="Pessoa"/> nulo mantém nome, e-mail e código do e-mail como estão (área "Minha empresa").</summary>
public sealed record EditarAcessoCommand(
    Guid EmpresaId,
    Guid AcessoId,
    DadosPessoaAcesso? Pessoa,
    string Cargo,
    IReadOnlyList<Guid> Unidades,
    IReadOnlyList<string> Produtos,
    string Versao,
    Solicitante Solicitante) : ICommand<Unit>;

/// <summary>Ações: <c>desativar</c>, <c>reativar</c>, <c>reenviar-convite</c>.</summary>
public sealed record MudarSituacaoAcessoCommand(Guid EmpresaId, Guid AcessoId, string Acao, Solicitante Solicitante) : ICommand<Unit>;

public sealed record GerarSenhaProvisoriaCommand(Guid EmpresaId, Guid AcessoId, Solicitante Solicitante) : ICommand<SenhaProvisoriaGerada>;

public sealed record SenhaProvisoriaGerada(string SenhaProvisoria, DateTimeOffset ValidaAte);

/// <summary>Primeiro staff do ambiente (comando de linha, spec FR-031): só se não houver staff ativo.</summary>
public sealed record CriarStaffCommand(string Nome, string Usuario, string Email) : ICommand<AcessoCriado>;

internal static class RegrasAcesso
{
    internal static Error NaoEncontrado() => new(Error.Codigos.NaoEncontrado, "Acesso não encontrado.");

    internal static Error UltimoAdministrador() =>
        new(Error.Codigos.CargoNaoPermitido, "A empresa precisa de ao menos um Administrador ativo.");

    internal static bool CargoValido(string? cargo) => Enum.TryParse<Cargo>(cargo, ignoreCase: false, out _);

    /// <summary>Acesso alvo de uma operação, com o ator de quem pede (spec 005, research R1, R6).</summary>
    internal sealed record Alvo(Acesso Acesso, Pessoa Pessoa, AtorAcessos Ator);

    /// <summary>
    /// Ator de quem pede e o acesso alvo, na ordem da research R6: ator (403 <c>PROIBIDO</c>) → próprio acesso
    /// (403 <c>CARGO_NAO_PERMITIDO</c>) → outra empresa ou fora do alcance (404).
    /// </summary>
    internal static async Task<Result<Alvo>> AlvoAsync(ResolvedorAtor resolvedor, IAcessoRepositorio acessos, Guid empresaId, Guid acessoId,
        Solicitante solicitante, CancellationToken ct)
    {
        var ator = await resolvedor.ResolverAsync(empresaId, solicitante, ct).ConfigureAwait(false);
        if (!ator.IsSuccess)
        {
            return ator.Error!;
        }

        if (PoliticaAcessos.EhOProprio(ator.Value, acessoId))
        {
            return PoliticaAcessos.ProprioAcesso();
        }

        return await acessos.ObterAsync(acessoId, ct).ConfigureAwait(false) is var (acesso, pessoa)
               && acesso.EmpresaId == empresaId
               && PoliticaAcessos.PodeVer(ator.Value, acesso.Cargo, acesso.Unidades)
            ? Result<Alvo>.Success(new Alvo(acesso, pessoa, ator.Value))
            : NaoEncontrado();
    }

    /// <summary>Confere empresa, unidades e produtos contra a Gestao; completa os produtos do Administrador sem lista.</summary>
    internal static async Task<Result<IReadOnlyList<string>>> ValidarAsync(IGestaoConsulta gestao, Guid empresaId, Cargo cargo,
        IReadOnlyList<Guid> unidades, IReadOnlyList<string> produtos, CancellationToken ct)
    {
        var ehTarsys = empresaId == IGestaoConsulta.IdEmpresaTarsys;
        if (ehTarsys != (cargo == Cargo.StaffTarsys))
        {
            return new Error(Error.Codigos.RegraNegocio, "O staff existe só na empresa TARSYS, e a TARSYS só tem staff.");
        }

        if (cargo == Cargo.StaffTarsys)
        {
            return Result<IReadOnlyList<string>>.Success(produtos);
        }

        if (!cargo.TodasAsUnidades())
        {
            var ativas = await gestao.UnidadesAtivasAsync(empresaId, ct).ConfigureAwait(false);
            if (unidades.Any(u => !ativas.Contains(u)))
            {
                return new Error(Error.Codigos.RegraNegocio, "Unidade inexistente, inativa ou de outra empresa.");
            }
        }

        var licenciados = (await gestao.LicencasNaoCanceladasAsync(empresaId, ct).ConfigureAwait(false)).Select(l => l.Produto).ToList();
        var lista = cargo == Cargo.Administrador && produtos.Count == 0 ? licenciados : produtos.Select(p => p.ToUpperInvariant()).ToList();
        return lista.Any(p => !licenciados.Contains(p, StringComparer.Ordinal))
            ? new Error(Error.Codigos.RegraNegocio, "A empresa não tem licença (não cancelada) de um dos produtos.")
            : Result<IReadOnlyList<string>>.Success(lista);
    }

    internal static async Task<Error?> ProtegerUltimoAdministradorAsync(IAcessoRepositorio acessos, Acesso acesso, CancellationToken ct)
    {
        await acessos.TravarEmpresaAsync(acesso.EmpresaId, ct).ConfigureAwait(false);
        return acesso is { Cargo: Cargo.Administrador, Situacao: SituacaoAcesso.Ativo }
               && await acessos.ContarAdministradoresAtivosAsync(acesso.EmpresaId, ct).ConfigureAwait(false) <= 1
            ? UltimoAdministrador()
            : null;
    }

    /// <summary>Códigos dos produtos de cliente (licenciáveis) do catálogo; o domínio confere os produtos do acesso contra eles.</summary>
    internal static async Task<IReadOnlyCollection<string>> CodigosDeClienteAsync(ICatalogoProdutos catalogo, CancellationToken ct)
        => (await catalogo.ListarAsync(ct).ConfigureAwait(false)).Where(p => p.Licenciavel).Select(p => p.Codigo).ToList();

    internal static async Task<Result<AcessoCriado>> CriarAsync(IAcessoRepositorio acessos, IConvites convites, Guid empresaId, string nome,
        string usuarioInformado, string? email, Cargo cargo, IReadOnlyList<Guid> unidades, IReadOnlyList<string> produtos, IReadOnlyCollection<string> produtosDeCliente, bool doisFatores,
        DateTimeOffset agora, CancellationToken ct)
    {
        var usuario = Usuario.Criar(usuarioInformado);
        if (!usuario.IsSuccess)
        {
            return usuario.Error!;
        }

        // Caso comum com mensagem amigável; a corrida é resolvida pelo índice IX_Acesso_EmpresaId_Usuario.
        if (await acessos.UsuarioExisteAsync(empresaId, usuario.Value.Valor, ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.UsuarioDuplicado, $"Já existe o usuário {usuario.Value.Valor} nesta empresa.");
        }

        var pessoa = Pessoa.Criar(nome, email, doisFatores, agora);
        if (!pessoa.IsSuccess)
        {
            return pessoa.Error!;
        }

        var acesso = Acesso.Criar(pessoa.Value, empresaId, usuario.Value, cargo, unidades, produtos, produtosDeCliente, agora);
        if (!acesso.IsSuccess)
        {
            return acesso.Error!;
        }

        acessos.Adicionar(pessoa.Value, acesso.Value);
        if (pessoa.Value.Email is not null && await convites.EnviarAsync(acesso.Value, pessoa.Value, ct).ConfigureAwait(false) is { IsSuccess: false } falha)
        {
            return falha.Error!;
        }

        return Result<AcessoCriado>.Success(new AcessoCriado(acesso.Value.Id, acesso.Value.Situacao.ToString()));
    }
}

public sealed class CriarAcessoValidator : AbstractValidator<CriarAcessoCommand>
{
    public CriarAcessoValidator()
    {
        RuleFor(x => x.Nome).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Usuario).NotEmpty();
        RuleFor(x => x.Email).EmailAddress().MaximumLength(254).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Cargo).Must(RegrasAcesso.CargoValido).WithMessage("Cargo: StaffTarsys, Administrador, Gerente ou Colaborador.");
    }
}

public sealed class EditarAcessoValidator : AbstractValidator<EditarAcessoCommand>
{
    public EditarAcessoValidator()
    {
        RuleFor(x => x.Pessoa!.Nome).NotEmpty().MaximumLength(120).OverridePropertyName("Nome").When(x => x.Pessoa is not null);
        RuleFor(x => x.Pessoa!.Email).EmailAddress().MaximumLength(254).OverridePropertyName("Email")
            .When(x => !string.IsNullOrWhiteSpace(x.Pessoa?.Email));
        RuleFor(x => x.Cargo).Must(RegrasAcesso.CargoValido).WithMessage("Cargo: StaffTarsys, Administrador, Gerente ou Colaborador.");
        RuleFor(x => x.Versao).Must(v => uint.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            .WithMessage("Envie a versao que veio no detalhe do acesso.");
    }
}

public sealed class MudarSituacaoAcessoValidator : AbstractValidator<MudarSituacaoAcessoCommand>
{
    public MudarSituacaoAcessoValidator() =>
        RuleFor(x => x.Acao).Must(a => a is "desativar" or "reativar" or "reenviar-convite")
            .WithMessage("Ação: desativar, reativar ou reenviar-convite.");
}

public sealed class CriarStaffValidator : AbstractValidator<CriarStaffCommand>
{
    public CriarStaffValidator()
    {
        RuleFor(x => x.Nome).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Usuario).NotEmpty();
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
    }
}

public sealed class CriarAcessoHandler(
    IAcessoRepositorio acessos,
    IGestaoConsulta gestao,
    IConvites convites,
    ResolvedorAtor resolvedor,
    VagasDeUsuario vagas,
    ICatalogoProdutos catalogo,
    TimeProvider relogio) : ICommandHandler<CriarAcessoCommand, AcessoCriado>
{
    public async Task<Result<AcessoCriado>> Handle(CriarAcessoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var ator = await resolvedor.ResolverAsync(command.EmpresaId, command.Solicitante, ct).ConfigureAwait(false);
        if (!ator.IsSuccess)
        {
            return ator.Error!;
        }

        if (await gestao.ObterEmpresaAsync(command.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return new Error(Error.Codigos.NaoEncontrado, "Empresa não encontrada.");
        }

        if (!empresa.Ativa)
        {
            return new Error(Error.Codigos.RegraNegocio, "A empresa está desativada. Reative antes de criar acessos.");
        }

        var cargo = Enum.Parse<Cargo>(command.Cargo);
        if (PoliticaAcessos.ConferirCriacao(ator.Value, cargo, command.Unidades) is { } proibido)
        {
            return proibido;
        }

        var produtos = await RegrasAcesso.ValidarAsync(gestao, command.EmpresaId, cargo, command.Unidades, command.Produtos, ct).ConfigureAwait(false);
        if (produtos.IsSuccess && await vagas.ConferirAsync(command.EmpresaId, produtos.Value, ct).ConfigureAwait(false) is { } semVaga)
        {
            return semVaga;
        }

        return produtos.IsSuccess
            ? await RegrasAcesso.CriarAsync(acessos, convites, command.EmpresaId, command.Nome, command.Usuario, command.Email, cargo,
                command.Unidades, produtos.Value, await RegrasAcesso.CodigosDeClienteAsync(catalogo, ct).ConfigureAwait(false), command.DoisFatores, relogio.GetUtcNow(), ct).ConfigureAwait(false)
            : produtos.Error!;
    }
}

public sealed class EditarAcessoHandler(
    IAcessoRepositorio acessos,
    IGestaoConsulta gestao,
    IRevogacaoSessoes revogacao,
    ResolvedorAtor resolvedor,
    VagasDeUsuario vagas,
    ICatalogoProdutos catalogo,
    TimeProvider relogio) : ICommandHandler<EditarAcessoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EditarAcessoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var alvo = await RegrasAcesso.AlvoAsync(resolvedor, acessos, command.EmpresaId, command.AcessoId, command.Solicitante, ct).ConfigureAwait(false);
        if (!alvo.IsSuccess)
        {
            return alvo.Error!;
        }

        var (acesso, pessoa, ator) = alvo.Value;
        var cargo = Enum.Parse<Cargo>(command.Cargo);
        if (PoliticaAcessos.ConferirAlteracao(ator, acesso.Cargo, cargo) is { } proibido)
        {
            return proibido;
        }

        var unidades = await UnidadesAsync(ator, acesso, command.Unidades, ct).ConfigureAwait(false);
        if (!unidades.IsSuccess)
        {
            return unidades.Error!;
        }

        if (cargo != Cargo.Administrador && await RegrasAcesso.ProtegerUltimoAdministradorAsync(acessos, acesso, ct).ConfigureAwait(false) is { } ultimo)
        {
            return ultimo;
        }

        var produtos = await RegrasAcesso.ValidarAsync(gestao, acesso.EmpresaId, cargo, unidades.Value, command.Produtos, ct).ConfigureAwait(false);
        if (!produtos.IsSuccess)
        {
            return produtos.Error!;
        }

        var produtosAntes = acesso.Produtos;

        // Só o produto acrescentado pede vaga (spec 007, FR-019); acesso desativado não ocupa vaga.
        var acrescentados = produtos.Value.Except(produtosAntes, StringComparer.Ordinal).ToList();
        if (acesso.Situacao != SituacaoAcesso.Desativado
            && await vagas.ConferirAsync(acesso.EmpresaId, acrescentados, ct).ConfigureAwait(false) is { } semVaga)
        {
            return semVaga;
        }

        acessos.DefinirVersaoEsperada(acesso, uint.Parse(command.Versao, NumberStyles.None, CultureInfo.InvariantCulture));
        var dados = command.Pessoa ?? new DadosPessoaAcesso(pessoa.Nome, pessoa.Email, pessoa.DoisFatoresLigado);
        if (pessoa.Editar(dados.Nome, dados.Email, dados.DoisFatores) is { } erroPessoa)
        {
            return erroPessoa;
        }

        if (acesso.Alterar(pessoa, cargo, unidades.Value, produtos.Value, await RegrasAcesso.CodigosDeClienteAsync(catalogo, ct).ConfigureAwait(false), relogio.GetUtcNow()) is { IsSuccess: false } falha)
        {
            return falha.Error!;
        }

        if (acesso.RevogacaoPendente)
        {
            await revogacao.RevogarAsync(new Revogacao(acesso.Id, null, MotivoRevogacao.AcessoAlterado, produtosAntes), ct).ConfigureAwait(false);
        }

        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>
    /// Unidades depois da alteração (research R4). As que o Gerente mantém sem poder mexer só ficam se ainda estiverem
    /// ativas, para uma unidade desativada em outro lugar não travar a alteração.
    /// </summary>
    private async Task<Result<IReadOnlyList<Guid>>> UnidadesAsync(AtorAcessos ator, Acesso acesso, IReadOnlyList<Guid> pedidas, CancellationToken ct)
    {
        var mescladas = PoliticaAcessos.MesclarUnidades(ator, acesso.Unidades, pedidas);
        if (!mescladas.IsSuccess || ator is not AtorAcessos.Gerente)
        {
            return mescladas;
        }

        var ativas = await gestao.UnidadesAtivasAsync(acesso.EmpresaId, ct).ConfigureAwait(false);
        return Result<IReadOnlyList<Guid>>.Success(mescladas.Value.Where(ativas.Contains).ToList());
    }
}

public sealed class MudarSituacaoAcessoHandler(
    IAcessoRepositorio acessos,
    IRevogacaoSessoes revogacao,
    ResolvedorAtor resolvedor,
    VagasDeUsuario vagas,
    TimeProvider relogio) : ICommandHandler<MudarSituacaoAcessoCommand, Unit>
{
    public async Task<Result<Unit>> Handle(MudarSituacaoAcessoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var alvo = await RegrasAcesso.AlvoAsync(resolvedor, acessos, command.EmpresaId, command.AcessoId, command.Solicitante, ct).ConfigureAwait(false);
        if (!alvo.IsSuccess)
        {
            return alvo.Error!;
        }

        var (acesso, pessoa, _) = alvo.Value;
        var agora = relogio.GetUtcNow();
        if (command.Acao == "reativar")
        {
            // Reativar devolve as vagas dos produtos do acesso (spec 007, FR-019).
            if (acesso.Situacao == SituacaoAcesso.Desativado
                && await vagas.ConferirAsync(acesso.EmpresaId, acesso.Produtos, ct).ConfigureAwait(false) is { } semVaga)
            {
                return semVaga;
            }

            return acesso.Reativar(pessoa.TemSenha, agora);
        }

        if (await RegrasAcesso.ProtegerUltimoAdministradorAsync(acessos, acesso, ct).ConfigureAwait(false) is { } ultimo)
        {
            return ultimo;
        }

        var resultado = acesso.Desativar(agora);
        if (resultado.IsSuccess)
        {
            await revogacao.RevogarAsync(new Revogacao(acesso.Id, null, MotivoRevogacao.AcessoDesativado, acesso.Produtos), ct).ConfigureAwait(false);
        }

        return resultado;
    }
}

/// <summary>Reenvia o convite de um acesso da empresa (o link anterior deixa de valer).</summary>
public sealed record ReenviarConviteCommand(Guid EmpresaId, Guid AcessoId, Solicitante Solicitante) : ICommand<Unit>;

public sealed class ReenviarConviteHandler(IAcessoRepositorio acessos, IConvites convites, ResolvedorAtor resolvedor)
    : ICommandHandler<ReenviarConviteCommand, Unit>
{
    public async Task<Result<Unit>> Handle(ReenviarConviteCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var alvo = await RegrasAcesso.AlvoAsync(resolvedor, acessos, command.EmpresaId, command.AcessoId, command.Solicitante, ct).ConfigureAwait(false);
        return alvo.IsSuccess
            ? await convites.EnviarAsync(alvo.Value.Acesso, alvo.Value.Pessoa, ct).ConfigureAwait(false)
            : alvo.Error!;
    }
}

public sealed class GerarSenhaProvisoriaHandler(
    IAcessoRepositorio acessos,
    IGeradorSegredo gerador,
    IHashSenha hash,
    IParametros parametros,
    IRevogacaoSessoes revogacao,
    ResolvedorAtor resolvedor,
    TimeProvider relogio) : ICommandHandler<GerarSenhaProvisoriaCommand, SenhaProvisoriaGerada>
{
    public async Task<Result<SenhaProvisoriaGerada>> Handle(GerarSenhaProvisoriaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var alvo = await RegrasAcesso.AlvoAsync(resolvedor, acessos, command.EmpresaId, command.AcessoId, command.Solicitante, ct).ConfigureAwait(false);
        if (!alvo.IsSuccess)
        {
            return alvo.Error!;
        }

        var (acesso, pessoa, _) = alvo.Value;
        if (acesso.Situacao == SituacaoAcesso.Desativado)
        {
            return new Error(Error.Codigos.Conflito, "Reative o acesso antes de gerar a senha provisória.");
        }

        var horas = await parametros.ObterAsync<int>("auth.senhaProvisoria.validadeHoras", acesso.EmpresaId, ct).ConfigureAwait(false);
        var senha = gerador.SenhaProvisoria();
        var validaAte = relogio.GetUtcNow().AddHours(horas);
        pessoa.DefinirSenhaProvisoria(hash.Gerar(senha), validaAte);
        await revogacao.RevogarAsync(new Revogacao(acesso.Id, null, MotivoRevogacao.SenhaProvisoria, acesso.Produtos), ct).ConfigureAwait(false);
        return Result<SenhaProvisoriaGerada>.Success(new SenhaProvisoriaGerada(senha, validaAte));
    }
}

public sealed class CriarStaffHandler(IAcessoRepositorio acessos, IGestaoConsulta gestao, IConvites convites, TimeProvider relogio)
    : ICommandHandler<CriarStaffCommand, AcessoCriado>
{
    public async Task<Result<AcessoCriado>> Handle(CriarStaffCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        _ = gestao;
        if (await acessos.ExisteStaffAtivoAsync(ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.Conflito, "Já existe staff ativo: crie os demais pela API do staff, já logado.");
        }

        return await RegrasAcesso.CriarAsync(acessos, convites, IGestaoConsulta.IdEmpresaTarsys, command.Nome, command.Usuario, command.Email,
            Cargo.StaffTarsys, [], [Acesso.ProdutoBackoffice], [], doisFatores: false, relogio.GetUtcNow(), ct).ConfigureAwait(false);
    }
}
