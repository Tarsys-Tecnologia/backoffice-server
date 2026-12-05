using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Application.Gestao.Features.Empresas.MudarSituacaoEmpresa;

public enum AcaoEmpresa
{
    Desativar,
    Reativar,
}

/// <summary>
/// Desativa ou reativa a empresa (spec 004, US5, FR-014, visão §7.5). Desativar encerra as sessões e revoga os tokens de
/// todos os acessos dela, sem <c>AcessoRevogado</c>: o produto bloqueia pela configuração (<c>empresa.ativa</c>). Nos dois
/// casos cada produto com licença não cancelada recebe <c>ConfiguracaoTenantAlterada</c>.
/// </summary>
public sealed record MudarSituacaoEmpresaCommand(Guid EmpresaId, AcaoEmpresa Acao) : ICommand<Unit>;

public sealed class MudarSituacaoEmpresaValidator : AbstractValidator<MudarSituacaoEmpresaCommand>
{
    public MudarSituacaoEmpresaValidator()
    {
        RuleFor(x => x.EmpresaId).NotEmpty();
        RuleFor(x => x.Acao).IsInEnum();
    }
}

public sealed class MudarSituacaoEmpresaHandler(IEmpresaRepositorio repositorio, ISessoesDaEmpresa sessoes, AvisosProdutos avisos)
    : ICommandHandler<MudarSituacaoEmpresaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(MudarSituacaoEmpresaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Acao == AcaoEmpresa.Desativar && command.EmpresaId == IGestaoConsulta.IdEmpresaTarsys)
        {
            return new Error(Error.Codigos.RegraNegocio, "A empresa TARSYS não pode ser desativada: o staff entra por ela.");
        }

        if (await repositorio.ObterAsync(command.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Empresa {command.EmpresaId} não encontrada.");
        }

        var erro = command.Acao == AcaoEmpresa.Desativar ? empresa.Desativar() : empresa.Reativar();
        if (erro is not null)
        {
            return erro;
        }

        if (command.Acao == AcaoEmpresa.Desativar)
        {
            await sessoes.RevogarTodasAsync(empresa.Id, ct).ConfigureAwait(false);
        }

        await avisos.ConfiguracaoAlteradaAsync(empresa.Id, ct).ConfigureAwait(false);
        return Result<Unit>.Success(Unit.Value);
    }
}
