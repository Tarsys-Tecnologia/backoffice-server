using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.Application.Identidade.Features.Suporte;

/// <summary>
/// Staff abre uma sessão de suporte numa empresa cliente (spec 006, FR-001–FR-004, FR-007; research R2).
/// <paramref name="StaffAcessoId"/> é o <c>sub</c> do token do painel.
/// </summary>
public sealed record AbrirSessaoSuporteCommand(Guid StaffAcessoId, Guid EmpresaId, string Produto, string Motivo) : ICommand<SessaoSuporteDto>;

public sealed record EmpresaSuporteDto(Guid Id, string Codigo, string Nome);

public sealed record PessoaSuporteDto(Guid Id, string Nome);

/// <summary>Sessão de suporte no formato do contrato (<c>contracts/suporte-api.openapi.yaml</c>, schema <c>SessaoSuporte</c>).</summary>
public sealed record SessaoSuporteDto(
    Guid Id,
    EmpresaSuporteDto Empresa,
    string Produto,
    PessoaSuporteDto Staff,
    string Motivo,
    DateTimeOffset IniciadaEm,
    DateTimeOffset FimPrevisto,
    DateTimeOffset? EncerradaEm,
    PessoaSuporteDto? EncerradaPor,
    string? MotivoEncerramento,
    string Situacao,
    string? UrlEntrada);

public static class ParametrosSuporte
{
    public const string DuracaoMinutos = "auth.suporte.duracaoMinutos";
}

internal static class RegrasSuporte
{
    internal static Error NaoEStaff() => new(Error.Codigos.Proibido, "Só o staff da Tarsys, identificado pelo token, abre ou encerra sessão de suporte.");

    internal static Error NaoEncontrada() => new(Error.Codigos.NaoEncontrado, "Sessão de suporte não encontrada.");

    /// <summary>O staff é relido do banco: um token ainda válido de quem foi desativado não abre nem encerra (research R2).</summary>
    internal static async Task<Result<(Acesso Acesso, string Nome)>> StaffAsync(IAcessoRepositorio acessos, Guid staffAcessoId, CancellationToken ct) =>
        await acessos.ObterAsync(staffAcessoId, ct).ConfigureAwait(false) is var (acesso, pessoa)
        && acesso is { Cargo: Cargo.StaffTarsys, Situacao: SituacaoAcesso.Ativo }
            ? Result<(Acesso, string)>.Success((acesso, pessoa.Nome))
            : NaoEStaff();

    internal static SessaoSuporteDto ParaDto(SessaoSuporte sessao, EmpresaConsulta empresa, IEnderecosSuporte enderecos, DateTimeOffset agora) =>
        new(sessao.Id,
            new EmpresaSuporteDto(empresa.Id, empresa.Codigo, empresa.Nome),
            sessao.Produto,
            new PessoaSuporteDto(sessao.StaffAcessoId, sessao.StaffNome),
            sessao.Motivo,
            sessao.IniciadaEm,
            sessao.FimPrevisto,
            sessao.EncerradaEm,
            sessao is { EncerradaPorAcessoId: { } porId, EncerradaPorNome: { } porNome } ? new PessoaSuporteDto(porId, porNome) : null,
            sessao.MotivoEncerramento?.ToString(),
            sessao.Situacao(agora).ToString(),
            enderecos.UrlEntrada(sessao.Produto, sessao.Id));
}

public sealed class AbrirSessaoSuporteCommandValidator : AbstractValidator<AbrirSessaoSuporteCommand>
{
    public AbrirSessaoSuporteCommandValidator()
    {
        RuleFor(x => x.EmpresaId).NotEmpty()
            .NotEqual(IGestaoConsulta.IdEmpresaTarsys).WithMessage("A TARSYS não recebe sessão de suporte.");
        RuleFor(x => x.Produto).Must(p => SessaoSuporte.Produtos.Contains(p, StringComparer.Ordinal))
            .WithMessage("O produto precisa ser CRM ou TARSYSBOT.");
        RuleFor(x => x.Motivo)
            .Must(m => (m ?? string.Empty).Trim().Length is >= SessaoSuporte.MotivoMinimo and <= SessaoSuporte.MotivoMaximo)
            .WithMessage($"O motivo precisa ter de {SessaoSuporte.MotivoMinimo} a {SessaoSuporte.MotivoMaximo} caracteres.");
    }
}

public sealed class AbrirSessaoSuporteCommandHandler(
    IAcessoRepositorio acessos,
    ISessaoSuporteRepositorio suportes,
    ISessaoRepositorio sessoes,
    IGestaoConsulta gestao,
    IParametros parametros,
    IEnderecosSuporte enderecos,
    IOrigemRequest origem,
    ICorrelacao correlacao,
    TimeProvider relogio) : ICommandHandler<AbrirSessaoSuporteCommand, SessaoSuporteDto>
{
    public async Task<Result<SessaoSuporteDto>> Handle(AbrirSessaoSuporteCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        var staff = await RegrasSuporte.StaffAsync(acessos, command.StaffAcessoId, ct).ConfigureAwait(false);
        if (!staff.IsSuccess)
        {
            return staff.Error!;
        }

        // Empresa desativada ou sem licença abre: a recusa é no authorize (research R2, Q6).
        if (await gestao.ObterEmpresaAsync(command.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return new Error(Error.Codigos.NaoEncontrado, "Empresa não encontrada.");
        }

        if (await suportes.ObterAtivaAsync(command.StaffAcessoId, command.EmpresaId, command.Produto, agora, ct).ConfigureAwait(false) is { } ativa)
        {
            return new Error(Error.Codigos.Conflito,
                $"Você já tem uma sessão de suporte ativa nesta empresa e produto: {ativa.Id}. Encerre-a ou use-a.");
        }

        // Política da Tarsys: só o valor do Sistema vale, a sobrescrita da empresa é ignorada (research R2).
        var minutos = await parametros.ObterAsync<int>(ParametrosSuporte.DuracaoMinutos, null, ct).ConfigureAwait(false);
        var aberta = SessaoSuporte.Abrir(command.StaffAcessoId, staff.Value.Nome, command.EmpresaId, command.Produto, command.Motivo,
            TimeSpan.FromMinutes(minutos), agora);
        if (!aberta.IsSuccess)
        {
            return aberta.Error!;
        }

        suportes.Adicionar(aberta.Value);
        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.SuporteAberto, command.Produto, command.EmpresaId, command.StaffAcessoId,
            origem.Ip, origem.Navegador, correlacao.Id, agora, aberta.Value.Id));
        return Result<SessaoSuporteDto>.Success(RegrasSuporte.ParaDto(aberta.Value, empresa, enderecos, agora));
    }
}

/// <summary>
/// Registra a recusa do authorize de suporte (spec 006, FR-020; research R7). Comando à parte porque o comando que recusou
/// falhou e a transação dele foi desfeita. Sem sessão de login não há quem registrar.
/// </summary>
public sealed record RegistrarRecusaSuporteCommand(Guid? SessaoLoginId, Guid? SessaoSuporteId, string Motivo) : ICommand<Unit>;

public sealed class RegistrarRecusaSuporteCommandHandler(
    ISessaoRepositorio sessoes,
    ISessaoSuporteRepositorio suportes,
    IOrigemRequest origem,
    ICorrelacao correlacao,
    TimeProvider relogio) : ICommandHandler<RegistrarRecusaSuporteCommand, Unit>
{
    public async Task<Result<Unit>> Handle(RegistrarRecusaSuporteCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.SessaoLoginId is not { } loginId || await sessoes.ObterSessaoAsync(loginId, ct).ConfigureAwait(false) is not { } login)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        var suporte = command.SessaoSuporteId is { } id ? await suportes.ObterAsync(id, ct).ConfigureAwait(false) : null;
        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.SuporteRecusado, command.Motivo, suporte?.EmpresaId, login.AcessoId,
            origem.Ip, origem.Navegador, correlacao.Id, relogio.GetUtcNow(), suporte?.Id));
        return Result<Unit>.Success(Unit.Value);
    }
}

/// <summary>
/// Qualquer staff encerra uma sessão ativa antes do prazo (spec 006, FR-005, FR-014; research R6): a renovação de suporte cai
/// pela conferência do <c>EmitirToken</c>, e o produto da sessão recebe <c>AcessoRevogado</c> com <c>SuporteEncerrado</c>.
/// </summary>
public sealed record EncerrarSessaoSuporteCommand(Guid StaffAcessoId, Guid SessaoId) : ICommand<Unit>;

public sealed class EncerrarSessaoSuporteCommandHandler(
    IAcessoRepositorio acessos,
    ISessaoSuporteRepositorio suportes,
    ISessaoRepositorio sessoes,
    IOutbox outbox,
    IOrigemRequest origem,
    ICorrelacao correlacao,
    TimeProvider relogio) : ICommandHandler<EncerrarSessaoSuporteCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EncerrarSessaoSuporteCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var agora = relogio.GetUtcNow();
        var staff = await RegrasSuporte.StaffAsync(acessos, command.StaffAcessoId, ct).ConfigureAwait(false);
        if (!staff.IsSuccess)
        {
            return staff.Error!;
        }

        if (await suportes.ObterAsync(command.SessaoId, ct).ConfigureAwait(false) is not { } sessao)
        {
            return RegrasSuporte.NaoEncontrada();
        }

        var encerrada = sessao.Encerrar(command.StaffAcessoId, staff.Value.Nome, MotivoEncerramentoSuporte.Manual, agora);
        if (!encerrada.IsSuccess)
        {
            return encerrada.Error!;
        }

        outbox.Gravar(RevogacaoProdutos.SuporteEncerrado(sessao, agora));
        sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.SuporteEncerrado, nameof(MotivoEncerramentoSuporte.Manual),
            sessao.EmpresaId, command.StaffAcessoId, origem.Ip, origem.Navegador, correlacao.Id, agora, sessao.Id));
        return Result<Unit>.Success(Unit.Value);
    }
}
