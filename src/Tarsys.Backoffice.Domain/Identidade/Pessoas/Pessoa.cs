using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;

namespace Tarsys.Backoffice.Domain.Identidade.Pessoas;

/// <summary>
/// A identidade única (visão §7.1, ADR-0005): nome, e-mail (opcional e não único), senha, 2FA e bloqueio.
/// O hash vem do <c>PasswordHasher</c> do ASP.NET Core Identity, por porta (ADR-0014).
/// </summary>
public sealed class Pessoa : Entity
{
    private Pessoa()
    {
    }

    public string Nome { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public bool EmailConfirmado { get; private set; }
    public string? HashSenha { get; private set; }

    /// <summary>Preenchido = a senha atual é provisória e vence nesta data (troca obrigatória).</summary>
    public DateTimeOffset? SenhaProvisoriaAte { get; private set; }

    /// <summary>Opção do Colaborador com e-mail; cargos privilegiados sempre passam pelo código (<see cref="ExigeCodigo"/>).</summary>
    public bool DoisFatoresLigado { get; private set; }

    public int ErrosSeguidos { get; private set; }
    public DateTimeOffset? BloqueadaAte { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }
    public uint Versao { get; private set; }

    public bool TemSenha => HashSenha is not null;

    public bool PrecisaTrocarSenha => SenhaProvisoriaAte is not null;

    public static Result<Pessoa> Criar(string nome, string? email, bool doisFatores, DateTimeOffset agora)
    {
        var pessoa = new Pessoa { CriadaEm = agora };
        return pessoa.Editar(nome, email, doisFatores) is { } erro ? erro : Result<Pessoa>.Success(pessoa);
    }

    public Error? Editar(string nome, string? email, bool doisFatores)
    {
        var nomeLimpo = (nome ?? string.Empty).Trim();
        if (nomeLimpo.Length is 0 or > 120)
        {
            return ErrosIdentidade.Campo("nome", "O nome tem de 1 a 120 caracteres.");
        }

        var emailLimpo = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (emailLimpo is { Length: > 254 })
        {
            return ErrosIdentidade.Campo("email", "O e-mail tem até 254 caracteres.");
        }

        if (doisFatores && emailLimpo is null)
        {
            return ErrosIdentidade.Campo("email", "O código por e-mail precisa de um e-mail.");
        }

        if (!string.Equals(emailLimpo, Email, StringComparison.OrdinalIgnoreCase))
        {
            EmailConfirmado = false;
        }

        (Nome, Email, DoisFatoresLigado) = (nomeLimpo, emailLimpo, doisFatores);
        return null;
    }

    /// <summary>E-mail obrigatório para Administrador, Gerente e Staff (visão §7.2).</summary>
    public Error? ValidarEmailPara(Cargo cargo) =>
        cargo.Privilegiado() && Email is null
            ? ErrosIdentidade.Campo("email", "Administrador, Gerente e staff precisam de e-mail.")
            : null;

    public bool ExigeCodigo(Cargo cargo) => cargo.Privilegiado() || (DoisFatoresLigado && Email is not null);

    public bool Bloqueada(DateTimeOffset agora) => BloqueadaAte is { } ate && ate > agora;

    /// <summary>Conta um erro de senha; devolve <c>true</c> quando este erro bloqueou a pessoa (para o aviso por e-mail).</summary>
    public bool RegistrarErroDeSenha(DateTimeOffset agora, int tentativas, int minutos)
    {
        ErrosSeguidos++;
        if (ErrosSeguidos < tentativas)
        {
            return false;
        }

        (BloqueadaAte, ErrosSeguidos) = (agora.AddMinutes(minutos), 0);
        return true;
    }

    public void RegistrarAcerto() => ErrosSeguidos = 0;

    public void Desbloquear() => (BloqueadaAte, ErrosSeguidos) = (null, 0);

    public void DefinirSenha(string hash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        (HashSenha, SenhaProvisoriaAte) = (hash, null);
    }

    /// <summary>Troca o hash pelo formato novo do mesmo algoritmo (rehash), sem mexer na senha provisória.</summary>
    public void AtualizarHash(string hash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        HashSenha = hash;
    }

    public void DefinirSenhaProvisoria(string hash, DateTimeOffset validaAte)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        (HashSenha, SenhaProvisoriaAte) = (hash, validaAte);
    }

    public bool SenhaProvisoriaVencida(DateTimeOffset agora) => SenhaProvisoriaAte is { } ate && ate <= agora;

    public void ConfirmarEmail() => EmailConfirmado = Email is not null;
}
