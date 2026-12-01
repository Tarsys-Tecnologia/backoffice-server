using FluentValidation;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.Application.Gestao.Features.Empresas.CriarEmpresa;

public sealed record ContatoDto(string? Nome, string? Email, string? Telefone);

/// <summary>Cria uma empresa com as unidades (US1 da spec 002).</summary>
public sealed record CriarEmpresaCommand(
    string Codigo,
    string Nome,
    string? NomeFantasia,
    string? Documento,
    ContatoDto? Contato,
    string? FusoHorario,
    string? Segmento,
    IReadOnlyList<string> Unidades) : ICommand<Guid>;

public sealed class CriarEmpresaValidator : AbstractValidator<CriarEmpresaCommand>
{
    public CriarEmpresaValidator()
    {
        RuleFor(x => x.Codigo).NotEmpty().Matches("^[A-Za-z0-9]{3,20}$")
            .WithMessage("O código da empresa tem de 3 a 20 letras e dígitos, sem espaço nem acento.");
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
        RuleFor(x => x.Unidades).NotEmpty().WithMessage("Informe ao menos uma unidade.");
        RuleForEach(x => x.Unidades).NotEmpty().MaximumLength(100);
    }
}

public sealed class CriarEmpresaHandler(IEmpresaRepositorio repositorio, TimeProvider relogio)
    : ICommandHandler<CriarEmpresaCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CriarEmpresaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var empresa = Empresa.Criar(new DadosEmpresa
        {
            Codigo = command.Codigo,
            Nome = command.Nome,
            NomeFantasia = command.NomeFantasia,
            Documento = command.Documento,
            ContatoNome = command.Contato?.Nome,
            ContatoEmail = command.Contato?.Email,
            ContatoTelefone = command.Contato?.Telefone,
            FusoHorario = command.FusoHorario,
            Segmento = command.Segmento,
            Unidades = command.Unidades,
        }, relogio.GetUtcNow());
        if (!empresa.IsSuccess)
        {
            return empresa.Error!;
        }

        // Caso comum: mensagem amigável. A corrida é resolvida pelo índice único (research R2).
        if (await repositorio.CodigoExisteAsync(empresa.Value.Codigo, ct).ConfigureAwait(false))
        {
            return new Error(Error.Codigos.CodigoEmpresaDuplicado, $"Já existe uma empresa com o código {empresa.Value.Codigo}.");
        }

        repositorio.Adicionar(empresa.Value);
        return Result<Guid>.Success(empresa.Value.Id);
    }
}
