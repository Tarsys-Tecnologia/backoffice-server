using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.Application.Identidade.Features.Oidc;

/// <summary>
/// Confere se a sessão de login pode receber token do cliente e monta as claims do contrato (spec FR-018, FR-019, FR-023;
/// <c>docs/contratos/token.md</c>). Usado no authorize e em cada troca de código e renovação: confere o ocioso e o máximo
/// do cargo e conta como atividade (comando, para gravar a última atividade).
/// Com <paramref name="SuporteSessaoId"/>, é o token de suporte do staff na empresa cliente (spec 006, research R4, R5);
/// <paramref name="Entrada"/> marca o authorize (grava <c>SuporteEntrada</c>; troca do código e renovação não gravam, R7).
/// </summary>
public sealed record EmitirTokenCommand(Guid SessaoId, string ClienteId, Guid? SuporteSessaoId = null, bool Entrada = false) : ICommand<DadosToken>;

/// <summary>Quem está por trás do token de suporte (claim <c>act</c>, research R5).</summary>
public sealed record DadosSuporte(Guid SessaoSuporteId, Guid StaffAcessoId, string StaffNome);

/// <summary>
/// Recusa do caminho de suporte: <c>PROIBIDO</c> com a descrição genérica para fora e o motivo interno em
/// <see cref="Error.Campos"/> (só para o registro de autenticação, research R7).
/// </summary>
public static class RecusaSuporte
{
    public const string Descricao = "Sessão de suporte inválida.";
    private const string _campo = "motivo";

    public static Error Erro(string motivo) => new(Error.Codigos.Proibido, Descricao) { Campos = new Dictionary<string, string[]> { [_campo] = [motivo] } };

    /// <summary>O motivo interno, ou nulo se o erro não é uma recusa de suporte.</summary>
    public static string? Motivo(Error erro)
    {
        ArgumentNullException.ThrowIfNull(erro);
        return erro.Code == Error.Codigos.Proibido && erro.Message == Descricao && erro.Campos.TryGetValue(_campo, out var motivos) ? motivos.FirstOrDefault() : null;
    }
}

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
    TimeSpan ValidadeRefreshToken = default,
    DadosSuporte? Suporte = null);

/// <summary>Chaves dos parâmetros <c>auth.*</c> (visão §7.5, seed da 001).</summary>
public static class ParametrosAuth
{
    public const string TokenAcessoMinutos = "auth.tokenAcesso.minutos";
    public const string ColaboradorOciosoMinutos = "auth.sessao.colaborador.ociosoMinutos";
    public const string ColaboradorMaximoHoras = "auth.sessao.colaborador.maximoHoras";
    public const string PrivilegiadaOciosoMinutos = "auth.sessao.privilegiada.ociosoMinutos";
    public const string PrivilegiadaMaximoHoras = "auth.sessao.privilegiada.maximoHoras";

    /// <summary>Ocioso e máximo da sessão pelo cargo (visão §7.5): Administrador, Gerente e Staff usam a privilegiada. O campo do perfil do produto vence o parâmetro.</summary>
    public static async Task<(TimeSpan Ocioso, TimeSpan Maximo)> TemposAsync(IParametros parametros, Cargo cargo, Guid empresaId, PerfilSessao? perfil, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        var (ocioso, maximo, minutosDoPerfil, horasDoPerfil) = cargo.Privilegiado()
            ? (PrivilegiadaOciosoMinutos, PrivilegiadaMaximoHoras, perfil?.PrivilegiadaOciosoMinutos, perfil?.PrivilegiadaMaximoHoras)
            : (ColaboradorOciosoMinutos, ColaboradorMaximoHoras, perfil?.ColaboradorOciosoMinutos, perfil?.ColaboradorMaximoHoras);
        return (TimeSpan.FromMinutes(minutosDoPerfil ?? await parametros.ObterAsync<int>(ocioso, empresaId, ct).ConfigureAwait(false)),
            TimeSpan.FromHours(horasDoPerfil ?? await parametros.ObterAsync<int>(maximo, empresaId, ct).ConfigureAwait(false)));
    }

    /// <summary>Validade do access token: o campo do perfil do produto, senão o parâmetro.</summary>
    public static async Task<TimeSpan> TokenAcessoAsync(IParametros parametros, Guid empresaId, PerfilSessao? perfil, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        return TimeSpan.FromMinutes(perfil?.TokenAcessoMinutos ?? await parametros.ObterAsync<int>(TokenAcessoMinutos, empresaId, ct).ConfigureAwait(false));
    }
}

/// <summary>Clientes OIDC dos fronts e o que cada um exige (contracts/oidc.md).</summary>
public static class ClientesOidc
{
    public const string Backoffice = "backoffice-web";
    public const string Conta = "conta-web";

    // O front de produto não tem regra fixa: o produto vem da configuração (IClientesProduto).
    internal static (string Audiencia, string? Produto, Func<Cargo, bool> CargoPermitido)? Regra(string clienteId, IClientesProduto clientes) => clienteId switch
    {
        Backoffice => ("BACKOFFICE", null, c => c == Cargo.StaffTarsys),
        Conta => ("BACKOFFICE", null, c => c is Cargo.Administrador or Cargo.Gerente),
        _ => clientes.ProdutoDoFront(clienteId) is { } produto ? (produto, produto, c => c != Cargo.StaffTarsys) : null,
    };
}

public sealed class EmitirTokenHandler(
    ISessaoRepositorio sessoes,
    IAcessoRepositorio acessos,
    IGestaoConsulta gestao,
    IParametros parametros,
    TimeProvider relogio,
    ISessaoSuporteRepositorio suportes,
    IOrigemRequest origem,
    ICorrelacao correlacao,
    IClientesProduto clientes,
    ICatalogoProdutos catalogo) : ICommandHandler<EmitirTokenCommand, DadosToken>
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

        // O perfil do produto do cliente decide ocioso, máximo e token; clientes sem produto seguem o padrão do Sistema.
        var perfil = clientes.ProdutoDoFront(query.ClienteId) is { } codigoProduto
            ? (await catalogo.ObterAsync(codigoProduto, ct).ConfigureAwait(false))?.Sessao
            : null;
        var (ocioso, maximo) = await ParametrosAuth.TemposAsync(parametros, acesso.Cargo, acesso.EmpresaId, perfil, ct).ConfigureAwait(false);
        if (!sessao.Ativa(agora, ocioso, maximo))
        {
            return SemSessao();
        }

        var empresa = await gestao.ObterEmpresaAsync(acesso.EmpresaId, ct).ConfigureAwait(false);
        if (empresa is not { Ativa: true })
        {
            return SemSessao();
        }

        if (query.SuporteSessaoId is { } suporteId)
        {
            return await SuporteAsync(query, suporteId, sessao, acesso, pessoa, (ocioso, maximo, perfil), agora, ct).ConfigureAwait(false);
        }

        if (ClientesOidc.Regra(query.ClienteId, clientes) is not var (audiencia, produto, cargoPermitido) || !cargoPermitido(acesso.Cargo))
        {
            return Negado("O cargo do acesso não pode usar este cliente.");
        }

        if (produto is not null)
        {
            // Produto apagado da configuração do catálogo ou não licenciável não emite token.
            if (!await catalogo.DeClienteAsync(produto, ct).ConfigureAwait(false))
            {
                return Negado($"O produto {produto} não está disponível no catálogo.");
            }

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

        var validadeToken = await ParametrosAuth.TokenAcessoAsync(parametros, acesso.EmpresaId, perfil, ct).ConfigureAwait(false);
        sessao.RegistrarAtividade(agora);
        // Refresh com validade deslizante = ocioso, sem passar do fim do turno (research R5).
        var refresh = new[] { ocioso, sessao.IniciadaEm + maximo - agora }.Min();
        return Result<DadosToken>.Success(new DadosToken(acesso.Id, pessoa.Id, acesso.EmpresaId, pessoa.Nome, acesso.Usuario,
            acesso.Cargo.ToString(), unidades, sessao.Amr.Split(' '), audiencia, sessao.Id, validadeToken, refresh));
    }

    /// <summary>
    /// Token de suporte (research R4, R5): o staff entra como Administrador da empresa cliente, com todas as unidades. Não se
    /// conferem os produtos do acesso do staff nem o <c>MaxUsuarios</c> do cliente (FR-013).
    /// </summary>
    private async Task<Result<DadosToken>> SuporteAsync(EmitirTokenCommand query, Guid suporteId, SessaoLogin sessao,
        Acesso acesso, Pessoa pessoa, (TimeSpan Ocioso, TimeSpan Maximo, PerfilSessao? Perfil) tempos, DateTimeOffset agora, CancellationToken ct)
    {
        // Suporte só nos fronts de produto: backoffice-web e conta-web não têm produto.
        if (query.ClienteId is ClientesOidc.Backoffice or ClientesOidc.Conta || clientes.ProdutoDoFront(query.ClienteId) is not { } produto)
        {
            return RecusaSuporte.Erro("ClienteSemSuporte");
        }

        var audiencia = produto;

        if (acesso.Cargo != Cargo.StaffTarsys)
        {
            return RecusaSuporte.Erro("NaoEStaff");
        }

        var suporte = await suportes.ObterAsync(suporteId, ct).ConfigureAwait(false);
        if (suporte is null)
        {
            return RecusaSuporte.Erro("SessaoInexistente");
        }

        if (suporte.StaffAcessoId != acesso.Id)
        {
            return RecusaSuporte.Erro("OutroStaff");
        }

        var restante = suporte.FimPrevisto - agora;
        if (suporte.Situacao(agora) != SituacaoSessaoSuporte.Ativa || restante < TimeSpan.FromSeconds(1))
        {
            return RecusaSuporte.Erro("SessaoInativa");
        }

        if (!string.Equals(suporte.Produto, produto, StringComparison.Ordinal))
        {
            return RecusaSuporte.Erro("ProdutoDiferente");
        }

        if (!await catalogo.DeClienteAsync(produto, ct).ConfigureAwait(false))
        {
            return RecusaSuporte.Erro("ProdutoIndisponivel");
        }

        if (await gestao.ObterEmpresaAsync(suporte.EmpresaId, ct).ConfigureAwait(false) is not { Ativa: true })
        {
            return RecusaSuporte.Erro("EmpresaInativa");
        }

        // Suspensa ou vencida entra (o produto aplica somente leitura); só cancelada ou inexistente recusa (Q6).
        if (await gestao.LicencaNaoCanceladaAsync(suporte.EmpresaId, suporte.Produto, ct).ConfigureAwait(false) is null)
        {
            return RecusaSuporte.Erro("SemLicenca");
        }

        var validadeToken = await ParametrosAuth.TokenAcessoAsync(parametros, suporte.EmpresaId, tempos.Perfil, ct).ConfigureAwait(false);
        sessao.RegistrarAtividade(agora);
        if (query.Entrada)
        {
            sessoes.Registrar(RegistroAutenticacao.Registrar(EventoAutenticacao.SuporteEntrada, query.ClienteId, suporte.EmpresaId, acesso.Id,
                origem.Ip, origem.Navegador, correlacao.Id, agora, suporte.Id));
        }

        // Nenhum token passa do fim previsto da sessão de suporte (FR-011).
        var accessToken = new[] { validadeToken, restante }.Min();
        var refresh = new[] { tempos.Ocioso, sessao.IniciadaEm + tempos.Maximo - agora, restante }.Min();
        return Result<DadosToken>.Success(new DadosToken(acesso.Id, pessoa.Id, suporte.EmpresaId, pessoa.Nome, acesso.Usuario,
            nameof(Cargo.Administrador), null, sessao.Amr.Split(' '), audiencia, sessao.Id, accessToken, refresh,
            new DadosSuporte(suporte.Id, acesso.Id, pessoa.Nome)));
    }

    private static Error SemSessao() => new(Error.Codigos.NaoAutorizado, "Sessão de login inexistente, incompleta ou encerrada.");

    private static Error Negado(string mensagem) => new(Error.Codigos.Proibido, mensagem);
}
