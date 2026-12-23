using System.Text.RegularExpressions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Licencas;

/// <summary>
/// Produto da Tarsys (catálogo). <see cref="Licenciavel"/> é falso só para o Backoffice (FR-011). Código e prefixo
/// dos módulos nunca mudam depois de criados.
/// </summary>
public sealed partial class ProdutoTarsys
{
    public const string Backoffice = "BACKOFFICE";
    public const string Crm = "CRM";
    public const string TarsysBot = "TARSYSBOT";

    private ProdutoTarsys()
    {
    }

    /// <summary>Só para o seed; produtos novos nascem por <see cref="Criar"/>.</summary>
    public ProdutoTarsys(string codigo, string nome, bool licenciavel, string prefixoModulo) =>
        (Codigo, Nome, Licenciavel, PrefixoModulo) = (codigo, nome, licenciavel, prefixoModulo);

    public string Codigo { get; private set; } = string.Empty;
    public string Nome { get; private set; } = string.Empty;
    public bool Licenciavel { get; private set; }

    /// <summary>Prefixo do código dos módulos do produto (<c>CRM.</c>, <c>BOT.</c>).</summary>
    public string PrefixoModulo { get; private set; } = string.Empty;

    private int? TokenAcessoMinutos { get; set; }
    private int? ColaboradorOciosoMinutos { get; set; }
    private int? ColaboradorMaximoHoras { get; set; }
    private int? PrivilegiadaOciosoMinutos { get; set; }
    private int? PrivilegiadaMaximoHoras { get; set; }

    /// <summary>Perfil de sessão do produto; valor nulo herda o padrão do Sistema.</summary>
    public PerfilSessao Sessao => new(
        TokenAcessoMinutos, ColaboradorOciosoMinutos, ColaboradorMaximoHoras, PrivilegiadaOciosoMinutos, PrivilegiadaMaximoHoras);

    /// <summary>Confere, sem alterar nada, se o perfil pode ser gravado: produto licenciável e campos dentro dos tetos.</summary>
    public Result<Unit> ValidarSessao(PerfilSessao perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        if (!Licenciavel)
        {
            return new Error(Error.Codigos.RegraNegocio, "O Backoffice não tem perfil de sessão por produto.");
        }

        var erros = new Dictionary<string, string[]>();
        Faixa(erros, "tokenAcessoMinutos", perfil.TokenAcessoMinutos, PerfilSessao.TokenMinimo, PerfilSessao.TokenMaximo, "minutos");
        Faixa(erros, "colaboradorOciosoMinutos", perfil.ColaboradorOciosoMinutos, PerfilSessao.OciosoMinimo, PerfilSessao.OciosoMaximo, "minutos");
        Faixa(erros, "colaboradorMaximoHoras", perfil.ColaboradorMaximoHoras, PerfilSessao.MaximoMinimo, PerfilSessao.MaximoMaximo, "horas");
        Faixa(erros, "privilegiadaOciosoMinutos", perfil.PrivilegiadaOciosoMinutos, PerfilSessao.OciosoMinimo, PerfilSessao.OciosoMaximo, "minutos");
        Faixa(erros, "privilegiadaMaximoHoras", perfil.PrivilegiadaMaximoHoras, PerfilSessao.MaximoMinimo, PerfilSessao.MaximoMaximo, "horas");
        return erros.Count > 0 ? Error.Validacao(erros) : Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Grava o perfil (só produtos licenciáveis). Não confere ocioso × máximo: isso depende do Sistema.</summary>
    public Result<Unit> DefinirSessao(PerfilSessao perfil)
    {
        var valido = ValidarSessao(perfil);
        if (!valido.IsSuccess)
        {
            return valido;
        }

        (TokenAcessoMinutos, ColaboradorOciosoMinutos, ColaboradorMaximoHoras, PrivilegiadaOciosoMinutos, PrivilegiadaMaximoHoras) =
            (perfil.TokenAcessoMinutos, perfil.ColaboradorOciosoMinutos, perfil.ColaboradorMaximoHoras,
                perfil.PrivilegiadaOciosoMinutos, perfil.PrivilegiadaMaximoHoras);
        return Result<Unit>.Success(Unit.Value);
    }

    private static void Faixa(Dictionary<string, string[]> erros, string campo, int? valor, int minimo, int maximo, string unidade)
    {
        if (valor is { } v && (v < minimo || v > maximo))
        {
            erros[campo] = [$"Informe de {minimo} a {maximo} {unidade}."];
        }
    }

    /// <summary>Cria um produto de cliente: sempre licenciável.</summary>
    public static Result<ProdutoTarsys> Criar(string codigo, string nome, string prefixoModulo)
    {
        var erros = new Dictionary<string, string[]>();
        if (codigo is null || !PadraoCodigo().IsMatch(codigo))
        {
            erros["codigo"] = ["O código deve ter de 2 a 20 caracteres: maiúsculas, números e _, começando por letra."];
        }
        if (prefixoModulo is null || prefixoModulo.Length > 20 || !PadraoPrefixo().IsMatch(prefixoModulo))
        {
            erros["prefixoModulo"] = ["O prefixo deve ter até 20 caracteres, em maiúsculas, e terminar com ponto (ex.: NOVO.)."];
        }
        var erroNome = ValidarNome(nome);
        if (erroNome is not null)
        {
            erros["nome"] = [erroNome];
        }

        return erros.Count > 0
            ? Error.Validacao(erros)
            : Result<ProdutoTarsys>.Success(new ProdutoTarsys(codigo!, nome.Trim(), licenciavel: true, prefixoModulo!));
    }

    public Result<Unit> Renomear(string nome)
    {
        var erro = ValidarNome(nome);
        if (erro is not null)
        {
            return Error.Validacao(new Dictionary<string, string[]> { ["nome"] = [erro] });
        }

        Nome = nome.Trim();
        return Result<Unit>.Success(Unit.Value);
    }

    internal static string? ValidarNome(string? nome) =>
        string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > 100 ? "O nome é obrigatório, com até 100 caracteres." : null;

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{1,19}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PadraoCodigo();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]*\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PadraoPrefixo();
}
