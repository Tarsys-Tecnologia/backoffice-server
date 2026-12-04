namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Acesso de serviço à configuração do tenant (spec 004, research R4): token de cliente do produto com o escopo
/// <c>backoffice.configuracao</c>. A política é registrada com o endpoint da configuração (US1).
/// </summary>
public static class ServicoConfiguracao
{
    public const string Politica = "ServicoConfiguracao";
}
