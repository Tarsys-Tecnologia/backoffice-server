using System.Net;
using Tarsys.Backoffice.Application.Abstractions;

namespace Tarsys.Backoffice.Application.Identidade;

/// <summary>Textos dos e-mails do login (spec 003). O código nunca vai no assunto (aparece em notificação de tela bloqueada).</summary>
public static class ModelosEmail
{
    public const string AssuntoCodigo = "Seu código de acesso Tarsys";
    public const string AssuntoConvite = "Seu acesso Tarsys: defina sua senha";
    public const string AssuntoBloqueio = "Seu acesso Tarsys foi bloqueado por alguns minutos";
    public const string AssuntoRedefinicao = "Redefinição da sua senha Tarsys";

    /// <summary>Link de redefinição de senha (FR-014): uso único; um pedido novo invalida o anterior.</summary>
    public static MensagemEmail RedefinicaoSenha(string email, string nome, string codigoEmpresa, string usuario, string link, int validadeMinutos)
    {
        var texto = $"Olá, {nome}.\n\nRecebemos um pedido para criar uma senha nova para o usuário {usuario} (empresa {codigoEmpresa}).\n\n" +
                    $"Crie a senha neste link (vale {validadeMinutos} minutos e só pode ser usado uma vez):\n{link}\n\n" +
                    "Ao trocar a senha, você sai de todos os produtos. Se não foi você que pediu, ignore este e-mail: a senha atual continua valendo.";
        var html = $"<p>Olá, {WebUtility.HtmlEncode(nome)}.</p><p>Recebemos um pedido para criar uma senha nova para o usuário " +
                   $"<strong>{WebUtility.HtmlEncode(usuario)}</strong> (empresa {WebUtility.HtmlEncode(codigoEmpresa)}).</p>" +
                   $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Criar senha nova</a> (vale {validadeMinutos} minutos e só pode ser usado uma vez).</p>" +
                   "<p>Ao trocar a senha, você sai de todos os produtos. Se não foi você que pediu, ignore este e-mail: a senha atual continua valendo.</p>";
        return new MensagemEmail([new DestinatarioEmail(email, nome)], AssuntoRedefinicao, html, texto, "redefinicao-senha");
    }

    /// <summary>Aviso de bloqueio por erros seguidos de senha (FR-025): sem dizer de onde veio, só o que fazer.</summary>
    public static MensagemEmail Bloqueio(string email, string nome, int minutos)
    {
        var texto = $"Olá, {nome}.\n\nErraram a sua senha várias vezes seguidas e o seu acesso ficou bloqueado por {minutos} minutos.\n\n" +
                    "Se foi você, espere e tente de novo, ou use \"Esqueci a senha\". Se não foi você, troque a sua senha assim que entrar.";
        var html = $"<p>Olá, {WebUtility.HtmlEncode(nome)}.</p><p>Erraram a sua senha várias vezes seguidas e o seu acesso ficou bloqueado por " +
                   $"{minutos} minutos.</p><p>Se foi você, espere e tente de novo, ou use \"Esqueci a senha\". " +
                   "Se não foi você, troque a sua senha assim que entrar.</p>";
        return new MensagemEmail([new DestinatarioEmail(email, nome)], AssuntoBloqueio, html, texto, "bloqueio");
    }

    public static MensagemEmail Codigo(string email, string nome, string codigo, int validadeMinutos)
    {
        var texto = $"Olá, {nome}.\n\nSeu código de acesso é {codigo}. Ele vale {validadeMinutos} minutos.\n\n" +
                    "Se não foi você que tentou entrar, ignore este e-mail e troque sua senha.";
        var html = $"<p>Olá, {WebUtility.HtmlEncode(nome)}.</p><p>Seu código de acesso é <strong style=\"font-size:20px\">{codigo}</strong>. " +
                   $"Ele vale {validadeMinutos} minutos.</p><p>Se não foi você que tentou entrar, ignore este e-mail e troque sua senha.</p>";
        return new MensagemEmail([new DestinatarioEmail(email, nome)], AssuntoCodigo, html, texto, "codigo-login");
    }

    public static MensagemEmail Convite(string email, string nome, string codigoEmpresa, string nomeEmpresa, string usuario, string link,
        int validadeHoras)
    {
        var texto = $"Olá, {nome}.\n\nFoi criado um acesso para você na empresa {nomeEmpresa}.\n\n" +
                    $"Código da empresa: {codigoEmpresa}\nUsuário: {usuario}\n\n" +
                    $"Defina sua senha neste link (vale {validadeHoras} horas e só pode ser usado uma vez):\n{link}\n\n" +
                    "Se você não esperava este e-mail, ignore.";
        var html = $"<p>Olá, {WebUtility.HtmlEncode(nome)}.</p><p>Foi criado um acesso para você na empresa {WebUtility.HtmlEncode(nomeEmpresa)}.</p>" +
                   $"<p>Código da empresa: <strong>{WebUtility.HtmlEncode(codigoEmpresa)}</strong><br>Usuário: <strong>{WebUtility.HtmlEncode(usuario)}</strong></p>" +
                   $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Definir minha senha</a> (vale {validadeHoras} horas e só pode ser usado uma vez).</p>" +
                   "<p>Se você não esperava este e-mail, ignore.</p>";
        return new MensagemEmail([new DestinatarioEmail(email, nome)], AssuntoConvite, html, texto, "convite");
    }
}
