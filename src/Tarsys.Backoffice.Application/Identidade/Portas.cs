using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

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

/// <summary>Encerra as sessões de login do acesso e revoga os tokens OIDC dele (spec FR-024).</summary>
public interface IRevogacaoSessoes
{
    /// <param name="acessoId">Acesso cujas sessões caem.</param>
    /// <param name="exceto">Sessão de login que continua (a de quem trocou a senha), ou nulo para todas.</param>
    /// <param name="motivo">Motivo interno, para o registro de autenticação (ex.: <c>AcessoAlterado</c>).</param>
    /// <param name="ct">Cancelamento.</param>
    Task RevogarAsync(Guid acessoId, Guid? exceto, string motivo, CancellationToken ct);
}

/// <summary>Links do front de login mandados por e-mail (configuração do ambiente).</summary>
public interface IEnderecosLogin
{
    string Ativar(string token);

    string RedefinirSenha(string token);
}
