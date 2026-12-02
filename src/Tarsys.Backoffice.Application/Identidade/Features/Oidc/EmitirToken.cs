using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;

namespace Tarsys.Backoffice.Application.Identidade.Features.Oidc;

/// <summary>
/// Confere se a sessão de login pode receber token do cliente e monta as claims do contrato (spec FR-018, FR-019, FR-023;
/// <c>docs/contratos/token.md</c>). Usado no authorize e em cada troca de código e renovação: confere o ocioso e o máximo
/// do cargo e conta como atividade (comando, para gravar a última atividade).
/// </summary>
public sealed record EmitirTokenCommand(Guid SessaoId, string ClienteId) : ICommand<DadosToken>;

/// <summary><see cref="Unidades"/> nulo = todas (<c>"*"</c>).</summary>
public sealed record DadosToken(
    Guid AcessoId,
    Guid PessoaId,
    Guid EmpresaId,
    string Nome,
    string Usuario,
    string Cargo,
    IReadOnlyList<Guid>? Unidades,
    IReadOnlyList<string> Amr,
    string Audiencia,
    Guid SessaoId,
    TimeSpan ValidadeAccessToken,
    TimeSpan ValidadeRefreshToken = default);

/// <summary>Chaves dos parâmetros <c>auth.*</c> (visão §7.5, seed da 001).</summary>
public static class ParametrosAuth
{
    public const string TokenAcessoMinutos = "auth.tokenAcesso.minutos";
    public const string ColaboradorOciosoMinutos = "auth.sessao.colaborador.ociosoMinutos";
    public const string ColaboradorMaximoHoras = "auth.sessao.colaborador.maximoHoras";
    public const string PrivilegiadaOciosoMinutos = "auth.sessao.privilegiada.ociosoMinutos";
    public const string PrivilegiadaMaximoHoras = "auth.sessao.privilegiada.maximoHoras";

    /// <summary>Ocioso e máximo da sessão pelo cargo (visão §7.5): Administrador, Gerente e Staff usam a privilegiada.</summary>
    public static async Task<(TimeSpan Ocioso, TimeSpan Maximo)> TemposAsync(IParametros parametros, Cargo cargo, Guid empresaId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        var (ocioso, maximo) = cargo.Privilegiado()
            ? (PrivilegiadaOciosoMinutos, PrivilegiadaMaximoHoras)
            : (ColaboradorOciosoMinutos, ColaboradorMaximoHoras);
        return (TimeSpan.FromMinutes(await parametros.ObterAsync<int>(ocioso, empresaId, ct).ConfigureAwait(false)),
            TimeSpan.FromHours(await parametros.ObterAsync<int>(maximo, empresaId, ct).ConfigureAwait(false)));
    }
}

/// <summary>Clientes OIDC dos fronts e o que cada um exige (contracts/oidc.md).</summary>
public static class ClientesOidc
{
    public const string Crm = "crm-web";
    public const string Bot = "bot-web";
    public const string Backoffice = "backoffice-web";
    public const string Conta = "conta-web";

    internal static (string Audiencia, string? Produto, Func<Cargo, bool> CargoPermitido)? Regra(string clienteId) => clienteId switch
    {
        Crm => ("CRM", "CRM", c => c != Cargo.StaffTarsys),
        Bot => ("TARSYSBOT", "TARSYSBOT", c => c != Cargo.StaffTarsys),
        Backoffice => ("BACKOFFICE", null, c => c == Cargo.StaffTarsys),
        Conta => ("BACKOFFICE", null, c => c is Cargo.Administrador or Cargo.Gerente),
        _ => null,
    };
}

public sealed class EmitirTokenHandler(
    ISessaoRepositorio sessoes,
    IAcessoRepositorio acessos,
    IGestaoConsulta gestao,
    IParametros parametros,
    TimeProvider relogio) : ICommandHandler<EmitirTokenCommand, DadosToken>
{
    public async Task<Result<DadosToken>> Handle(EmitirTokenCommand query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var agora = relogio.GetUtcNow();
        var sessao = await sessoes.ObterSessaoAsync(query.SessaoId, ct).ConfigureAwait(false);
        if (sessao is null || !sessao.Concluida || sessao.EncerradaEm is not null)
        {
            return SemSessao();
        }

        if (await acessos.ObterAsync(sessao.AcessoId, ct).ConfigureAwait(false) is not var (acesso, pessoa)
            || acesso.Situacao != SituacaoAcesso.Ativo)
        {
            return SemSessao();
        }

        var (ocioso, maximo) = await ParametrosAuth.TemposAsync(parametros, acesso.Cargo, acesso.EmpresaId, ct).ConfigureAwait(false);
        if (!sessao.Ativa(agora, ocioso, maximo))
        {
            return SemSessao();
        }

        var empresa = await gestao.ObterEmpresaAsync(acesso.EmpresaId, ct).ConfigureAwait(false);
        if (empresa is not { Ativa: true })
        {
            return SemSessao();
        }

        if (ClientesOidc.Regra(query.ClienteId) is not var (audiencia, produto, cargoPermitido) || !cargoPermitido(acesso.Cargo))
        {
            return Negado("O cargo do acesso não pode usar este cliente.");
        }

        if (produto is not null)
        {
            if (!acesso.Produtos.Contains(produto, StringComparer.Ordinal))
            {
                return Negado($"O produto {produto} não está liberado para este acesso.");
            }

            // Suspensa ou vencida deixa entrar (o produto aplica somente leitura); só cancelada ou inexistente recusa (visão §7.3).
            if (await gestao.LicencaNaoCanceladaAsync(acesso.EmpresaId, produto, ct).ConfigureAwait(false) is null)
            {
                return Negado($"A empresa não tem licença do {produto}.");
            }
        }

        IReadOnlyList<Guid>? unidades = null;
        if (!acesso.TodasAsUnidades)
        {
            var ativas = await gestao.UnidadesAtivasAsync(acesso.EmpresaId, ct).ConfigureAwait(false);
            unidades = acesso.Unidades.Where(ativas.Contains).ToList();
        }

        var minutos = await parametros.ObterAsync<int>(ParametrosAuth.TokenAcessoMinutos, acesso.EmpresaId, ct).ConfigureAwait(false);
        sessao.RegistrarAtividade(agora);
        // Refresh com validade deslizante = ocioso, sem passar do fim do turno (research R5).
        var refresh = new[] { ocioso, sessao.IniciadaEm + maximo - agora }.Min();
        return Result<DadosToken>.Success(new DadosToken(acesso.Id, pessoa.Id, acesso.EmpresaId, pessoa.Nome, acesso.Usuario,
            acesso.Cargo.ToString(), unidades, sessao.Amr.Split(' '), audiencia, sessao.Id, TimeSpan.FromMinutes(minutos), refresh));
    }

    private static Error SemSessao() => new(Error.Codigos.NaoAutorizado, "Sessão de login inexistente, incompleta ou encerrada.");

    private static Error Negado(string mensagem) => new(Error.Codigos.Proibido, mensagem);
}
