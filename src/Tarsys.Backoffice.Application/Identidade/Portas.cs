using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.Application.Identidade;

/// <summary>Escrita de pessoas e acessos (porta; implementação na Infrastructure).</summary>
public interface IAcessoRepositorio
{
    /// <summary>Acesso pelo código da empresa já resolvido + usuário normalizado, com a pessoa.</summary>
    Task<(Acesso Acesso, Pessoa Pessoa)?> ObterPorUsuarioAsync(Guid empresaId, string usuario, CancellationToken ct);

    Task<(Acesso Acesso, Pessoa Pessoa)?> ObterAsync(Guid acessoId, CancellationToken ct);

    Task<bool> UsuarioExisteAsync(Guid empresaId, string usuario, CancellationToken ct);

    void Adicionar(Pessoa pessoa, Acesso acesso);

    void DefinirVersaoEsperada(Acesso acesso, uint versao);

    Task<int> ContarAdministradoresAtivosAsync(Guid empresaId, CancellationToken ct);

    Task<bool> ExisteStaffAtivoAsync(CancellationToken ct);

    /// <summary>Trava as alterações de acessos da empresa até o fim da transação (regra do último Administrador sob concorrência).</summary>
    Task TravarEmpresaAsync(Guid empresaId, CancellationToken ct);
}

/// <summary>Sessão de login, código do e-mail, tokens de uso único e registro de autenticação.</summary>
public interface ISessaoRepositorio
{
    Task<SessaoLogin?> ObterSessaoAsync(Guid sessaoId, CancellationToken ct);

    void Adicionar(SessaoLogin sessao);

    Task<CodigoVerificacao?> ObterCodigoVivoAsync(Guid sessaoId, CancellationToken ct);

    void Adicionar(CodigoVerificacao codigo);

    Task<TokenUsoUnico?> ObterTokenAsync(string hashToken, CancellationToken ct);

    /// <summary>Tokens ainda válidos do acesso e da finalidade (para invalidar no reenvio).</summary>
    Task<IReadOnlyList<TokenUsoUnico>> TokensValidosAsync(Guid acessoId, FinalidadeToken finalidade, DateTimeOffset agora, CancellationToken ct);

    void Adicionar(TokenUsoUnico token);

    void Registrar(RegistroAutenticacao registro);
}

/// <summary>Hash de senha (adaptador na API sobre o <c>PasswordHasher</c> do ASP.NET Core Identity, ADR-0014).</summary>
public interface IHashSenha
{
    string Gerar(string senha);

    /// <summary>Confere; <c>NovoHash</c> vem preenchido quando o formato do hash deve ser atualizado.</summary>
    (bool Confere, string? NovoHash) Conferir(string hash, string senha);
}

/// <summary>Segredos aleatórios criptográficos (research R7).</summary>
public interface IGeradorSegredo
{
    /// <summary>Código de 6 dígitos.</summary>
    string Codigo();

    /// <summary>Token de link: 32 bytes em Base64Url.</summary>
    string TokenLink();

    /// <summary>Senha provisória legível (sem caracteres ambíguos).</summary>
    string SenhaProvisoria();
}

/// <summary>Lista de senhas comuns embutida (research R6).</summary>
public interface ISenhasComuns
{
    bool Contem(string senha);
}

/// <summary>Por que as sessões de um acesso caem (registro de autenticação e motivo do <c>AcessoRevogado</c>).</summary>
public enum MotivoRevogacao
{
    AcessoAlterado,
    AcessoDesativado,
    SenhaProvisoria,
    SenhaTrocada,
    SenhaRedefinida,
}

/// <summary>
/// Pedido de revogação (spec 004, research R6). <see cref="ProdutosAvisar"/> são os produtos liberados no acesso
/// <b>antes</b> da operação: cada produto de cliente da lista recebe <c>AcessoRevogado</c>.
/// </summary>
/// <param name="AcessoId">Acesso cujas sessões caem.</param>
/// <param name="Exceto">Sessão de login que continua (a de quem trocou a senha), ou nulo para todas.</param>
/// <param name="Motivo">Motivo da revogação.</param>
/// <param name="ProdutosAvisar">Produtos do acesso antes da mudança.</param>
public sealed record Revogacao(Guid AcessoId, Guid? Exceto, MotivoRevogacao Motivo, IReadOnlyCollection<string> ProdutosAvisar);

/// <summary>Corpo de <c>AcessoRevogado</c> v1 além do envelope (schema <c>AcessoRevogado.v1</c>).</summary>
public sealed record DadosAcessoRevogado(Guid AcessoId, string RevogadoEm, string Motivo);

/// <summary>Regras do evento <c>AcessoRevogado</c> (visão §7.5 e §9.2; spec 004, research R6 e R7).</summary>
public static class RevogacaoProdutos
{
    /// <summary>Motivo do <c>AcessoRevogado</c> quando uma sessão de suporte acaba antes do prazo (spec 006, FR-014).</summary>
    public const string MotivoSuporteEncerrado = "SuporteEncerrado";

    /// <summary>
    /// <c>AcessoRevogado</c> do encerramento de uma sessão de suporte: empresa cliente, só o produto da sessão, <c>acessoId</c> do
    /// staff (spec 006, research R6).
    /// </summary>
    public static EventoIntegracao SuporteEncerrado(SessaoSuporte sessao, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(sessao);
        return new EventoIntegracao(Contratos.EventosProdutos.AcessoRevogado, Contratos.EventosProdutos.VersaoAcessoRevogado, sessao.EmpresaId,
            sessao.Produto, new DadosAcessoRevogado(sessao.StaffAcessoId, RevogadoEm(agora), MotivoSuporteEncerrado));
    }

    public static string MotivoDoEvento(MotivoRevogacao motivo) => motivo switch
    {
        MotivoRevogacao.AcessoDesativado => "Desativado",
        MotivoRevogacao.AcessoAlterado => "Alterado",
        MotivoRevogacao.SenhaProvisoria or MotivoRevogacao.SenhaTrocada or MotivoRevogacao.SenhaRedefinida => "SenhaAlterada",
        _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, "Motivo sem mapa para o evento."),
    };

    /// <summary>
    /// UTC truncado para baixo, sem fração: o produto recusa <c>iat &lt; revogadoEm</c>, e o token emitido no mesmo
    /// segundo, depois da revogação, continua aceito (research R7).
    /// </summary>
    public static string RevogadoEm(DateTimeOffset agora) =>
        agora.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Todo produto do acesso, menos o BACKOFFICE (os de cliente já passaram pelo catálogo), sem repetir, na ordem recebida.</summary>
    public static IReadOnlyList<string> Destinos(IEnumerable<string> produtos) =>
        produtos.Where(p => p != Acesso.ProdutoBackoffice).Distinct(StringComparer.Ordinal).ToList();
}

/// <summary>
/// Encerra as sessões de login do acesso, revoga os tokens OIDC dele (spec 003 FR-024) e grava <c>AcessoRevogado</c>
/// para os produtos do pedido (spec 004 FR-011), tudo na transação do caso de uso.
/// </summary>
public interface IRevogacaoSessoes
{
    Task RevogarAsync(Revogacao pedido, CancellationToken ct);
}

/// <summary>Links do front de login mandados por e-mail (configuração do ambiente).</summary>
public interface IEnderecosLogin
{
    string Ativar(string token);

    string RedefinirSenha(string token);
}

/// <summary>Sessões de suporte do staff (spec 006, research R1 e R2; porta, implementação na Infrastructure).</summary>
public interface ISessaoSuporteRepositorio
{
    Task<SessaoSuporte?> ObterAsync(Guid sessaoId, CancellationToken ct);

    /// <summary>Sessão ativa do staff para a mesma empresa e produto (Q3), ou nula.</summary>
    Task<SessaoSuporte?> ObterAtivaAsync(Guid staffAcessoId, Guid empresaId, string produto, DateTimeOffset agora, CancellationToken ct);

    /// <summary>Sessões ativas do staff em qualquer empresa (encerramento pela revogação do acesso, FR-015).</summary>
    Task<IReadOnlyList<SessaoSuporte>> AtivasDoStaffAsync(Guid staffAcessoId, DateTimeOffset agora, CancellationToken ct);

    void Adicionar(SessaoSuporte sessao);
}

/// <summary>Rota de entrada de suporte do front de cada produto (spec 006, Q5, research R3): <c>Suporte:UrlEntrada:&lt;PRODUTO&gt;</c>.</summary>
public interface IEnderecosSuporte
{
    /// <summary>Endereço com o id da sessão, ou nulo se o produto não tem rota configurada.</summary>
    string? UrlEntrada(string produto, Guid sessaoId);
}
