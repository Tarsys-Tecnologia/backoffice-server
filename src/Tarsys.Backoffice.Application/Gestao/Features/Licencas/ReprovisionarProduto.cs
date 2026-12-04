using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Licencas;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Licencas;

/// <summary>
/// Reenvia o <c>TenantProvisionado</c> v2 do produto com os dados atuais (spec 004, US2, FR-009): para o produto que
/// perdeu o evento. Só com a empresa ativa e licença <c>Trial</c> ou <c>Ativa</c>; devolve o <c>eventId</c>.
/// </summary>
public sealed record ReprovisionarProdutoCommand(Guid EmpresaId, string Produto) : ICommand<Guid>;

public sealed class ReprovisionarProdutoValidator : AbstractValidator<ReprovisionarProdutoCommand>
{
    public ReprovisionarProdutoValidator() =>
        RuleFor(x => x.Produto).Must(p => EventosProdutos.ProdutosDeCliente.Contains(p, StringComparer.Ordinal))
            .WithMessage("Produto deve ser CRM ou TARSYSBOT.");
}

public sealed class ReprovisionarProdutoHandler(ILicencaRepositorio repositorio, AvisosProdutos avisos, IAuditoria auditoria)
    : ICommandHandler<ReprovisionarProdutoCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ReprovisionarProdutoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await repositorio.ObterEmpresaAsync(command.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Empresa {command.EmpresaId} não encontrada.");
        }

        if (empresa.Status == StatusEmpresa.Desativada)
        {
            return new Error(Error.Codigos.RegraNegocio, "A empresa está desativada. Reative antes de reenviar o provisionamento.");
        }

        var licenca = await repositorio.ObterVigenteAsync(command.EmpresaId, command.Produto, ct).ConfigureAwait(false);
        if (licenca is not { Status: StatusLicenca.Trial or StatusLicenca.Ativa })
        {
            return new Error(Error.Codigos.RegraNegocio, $"A empresa não tem licença Trial ou Ativa do {command.Produto}.");
        }

        var eventId = await avisos.ProvisionarAsync(empresa, licenca, ct).ConfigureAwait(false);
        // Não muda entidade auditada: o registro vai explícito (research R10).
        auditoria.Registrar("Gestao.Licenca", licenca.Id.ToString(), "Reprovisionar", new { produto = command.Produto, eventId });
        return Result<Guid>.Success(eventId);
    }
}
