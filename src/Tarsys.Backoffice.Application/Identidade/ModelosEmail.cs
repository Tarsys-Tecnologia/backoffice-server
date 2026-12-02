using System.Net;
using Tarsys.Backoffice.Application.Abstractions;

namespace Tarsys.Backoffice.Application.Identidade;

/// <summary>Textos dos e-mails do login (spec 003). O código nunca vai no assunto (aparece em notificação de tela bloqueada).</summary>
public static class ModelosEmail
{
    public const string AssuntoCodigo = "Seu código de acesso Tarsys";

    public static MensagemEmail Codigo(string email, string nome, string codigo, int validadeMinutos)
    {
        var texto = $"Olá, {nome}.\n\nSeu código de acesso é {codigo}. Ele vale {validadeMinutos} minutos.\n\n" +
                    "Se não foi você que tentou entrar, ignore este e-mail e troque sua senha.";
        var html = $"<p>Olá, {WebUtility.HtmlEncode(nome)}.</p><p>Seu código de acesso é <strong style=\"font-size:20px\">{codigo}</strong>. " +
                   $"Ele vale {validadeMinutos} minutos.</p><p>Se não foi você que tentou entrar, ignore este e-mail e troque sua senha.</p>";
        return new MensagemEmail([new DestinatarioEmail(email, nome)], AssuntoCodigo, html, texto, "codigo-login");
    }
}
