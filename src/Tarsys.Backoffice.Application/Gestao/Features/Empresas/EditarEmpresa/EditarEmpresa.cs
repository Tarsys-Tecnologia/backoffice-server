using System.Globalization;
using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Application.Gestao.Features.Empresas.CriarEmpresa;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Empresas.EditarEmpresa;

/// <summary>Edita os dados da empresa, exceto o código, conferindo a versão lida (US3, FR-004, research R4).</summary>
public sealed record EditarEmpresaCommand(
    Guid Id,
    string Nome,
    string? NomeFantasia,
    string? Documento,
    ContatoDto? Contato,
    string? FusoHorario,
    string? Segmento,
    string Versao) : ICommand<Unit>;

public sealed class EditarEmpresaValidator : AbstractValidator<EditarEmpresaCommand>
{
    public EditarEmpresaValidator()
    {
        RuleFor(x => x.Nome).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NomeFantasia).MaximumLength(150);
        RuleFor(x => x.Documento).Must(d => Documento.Validar(d!) is null).When(x => !string.IsNullOrWhiteSpace(x.Documento))
            .WithMessage("Informe um CPF ou CNPJ válido, sem pontuação.");
        RuleFor(x => x.Contato!.Nome).MaximumLength(150).When(x => x.Contato is not null);
        RuleFor(x => x.Contato!.Email).EmailAddress().MaximumLength(254)
            .When(x => !string.IsNullOrWhiteSpace(x.Contato?.Email));
        RuleFor(x => x.Contato!.Telefone).Matches(@"^\+?[0-9]{10,19}$").WithMessage("Telefone com 10 a 19 dígitos, opcionalmente com +.")
            .When(x => !string.IsNullOrWhiteSpace(x.Contato?.Telefone));
        RuleFor(x => x.FusoHorario).Must(f => FusoHorario.Validar(f!) is null).When(x => !string.IsNullOrWhiteSpace(x.FusoHorario))
            .WithMessage("Informe um fuso horário IANA válido, por exemplo America/Araguaina.");
        RuleFor(x => x.Segmento).MaximumLength(100);
        RuleFor(x => x.Versao).Must(v => uint.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            .WithMessage("Envie a versao que veio no detalhe da empresa.");
    }
}

/// <summary>Grava <c>ConfiguracaoTenantAlterada</c> para cada produto licenciado (spec 004, US4).</summary>
public sealed class EditarEmpresaHandler(IEmpresaRepositorio repositorio, AvisosProdutos avisos) : ICommandHandler<EditarEmpresaCommand, Unit>
{
    public async Task<Result<Unit>> Handle(EditarEmpresaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var empresa = await repositorio.ObterAsync(command.Id, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return new Error(Error.Codigos.NaoEncontrado, $"Empresa {command.Id} não encontrada.");
        }

        repositorio.DefinirVersaoEsperada(empresa, uint.Parse(command.Versao, NumberStyles.None, CultureInfo.InvariantCulture));
        var erro = empresa.Editar(command.Nome, command.NomeFantasia, command.Documento, command.Contato?.Nome,
            command.Contato?.Email, command.Contato?.Telefone, command.FusoHorario, command.Segmento);
        if (erro is not null)
        {
            return erro;
        }

        await avisos.ConfiguracaoAlteradaAsync(empresa.Id, ct).ConfigureAwait(false);
        return Result<Unit>.Success(Unit.Value);
    }
}
