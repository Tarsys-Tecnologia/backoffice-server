using System.Net;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;

namespace Tarsys.Backoffice.Application.Gestao.Cobranca;

/// <summary>
/// E-mails da cobrança (spec 008, research R14), para os Administradores da empresa. Só valor, vencimento e o link da área
/// "Minha empresa"; nenhum dado de pagamento.
/// </summary>
public static class ModelosEmailCobranca
{
    public const string AssuntoFaturaDisponivel = "Sua fatura Tarsys está disponível";
    public const string AssuntoLembrete = "Lembrete: fatura Tarsys em aberto";
    public const string AssuntoSuspensa = "Licença Tarsys suspensa por pendência";
    public const string AssuntoPagamentoConfirmado = "Pagamento da fatura Tarsys confirmado";

    public static MensagemEmail FaturaDisponivel(IReadOnlyList<DestinatarioEmail> para, string empresa, string produto, long total,
        DateOnly vencimento, string? link) =>
        Montar(para, AssuntoFaturaDisponivel, "fatura-disponivel", link,
            $"A fatura do {produto} da empresa {empresa} está disponível: {Dinheiro.Reais(total)}, com vencimento em {Dinheiro.Data(vencimento)}.",
            "Você pode pagar com Pix na área de faturas.");

    public static MensagemEmail Lembrete(IReadOnlyList<DestinatarioEmail> para, string empresa, string produto, long total, DateOnly vencimento,
        DateOnly suspensaoPrevistaEm, string? link) =>
        Montar(para, AssuntoLembrete, "fatura-lembrete", link,
            $"A fatura do {produto} da empresa {empresa}, de {Dinheiro.Reais(total)}, venceu em {Dinheiro.Data(vencimento)} e ainda está em aberto.",
            $"Sem o pagamento, a licença será suspensa em {Dinheiro.Data(suspensaoPrevistaEm)}.");

    public static MensagemEmail Suspensa(IReadOnlyList<DestinatarioEmail> para, string empresa, string produto, long total, string? link) =>
        Montar(para, AssuntoSuspensa, "licenca-suspensa", link,
            $"A licença do {produto} da empresa {empresa} foi suspensa porque a fatura de {Dinheiro.Reais(total)} não foi paga.",
            "Assim que o pagamento for confirmado, a licença volta sozinha.");

    public static MensagemEmail PagamentoConfirmado(IReadOnlyList<DestinatarioEmail> para, string empresa, string produto, long valor,
        string? link) =>
        Montar(para, AssuntoPagamentoConfirmado, "pagamento-confirmado", link,
            $"Recebemos o pagamento de {Dinheiro.Reais(valor)} da fatura do {produto} da empresa {empresa}. Obrigado!",
            null);

    private static MensagemEmail Montar(IReadOnlyList<DestinatarioEmail> para, string assunto, string categoria, string? link, string frase,
        string? complemento)
    {
        var texto = "Olá.\n\n" + frase + "\n\n" + (complemento is null ? string.Empty : complemento + "\n\n")
                    + (link is null ? string.Empty : $"Veja as faturas: {link}\n\n") + "Equipe Tarsys";
        var html = $"<p>Olá.</p><p>{WebUtility.HtmlEncode(frase)}</p>"
                   + (complemento is null ? string.Empty : $"<p>{WebUtility.HtmlEncode(complemento)}</p>")
                   + (link is null ? string.Empty : $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Ver as faturas</a></p>")
                   + "<p>Equipe Tarsys</p>";
        return new MensagemEmail(para, assunto, html, texto, categoria);
    }
}
