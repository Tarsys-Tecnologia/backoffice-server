using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Application.Gestao.Cobranca;

/// <summary>Escrita da cobrança pelo contexto da Gestao (spec 008; porta, implementação na Infrastructure).</summary>
public interface ICobrancaRepositorio
{
    /// <summary>Plano rastreado, para o preço.</summary>
    Task<Plano?> ObterPlanoAsync(Guid id, CancellationToken ct);

    /// <summary>Plano só para leitura (com os módulos), para a conta da mensalidade.</summary>
    Task<Plano?> LerPlanoAsync(Guid id, CancellationToken ct);

    void DefinirVersaoEsperada(Plano plano, uint versao);

    Task<bool> ProdutoLicenciavelAsync(string produto, CancellationToken ct);

    Task<IReadOnlyList<string>> ModulosDoProdutoAsync(string produto, CancellationToken ct);

    /// <summary>Catálogo de extras do produto, rastreado (para a troca total).</summary>
    Task<IReadOnlyList<PrecoExtra>> PrecosExtrasAsync(string produto, CancellationToken ct);

    void SubstituirPrecosExtras(IReadOnlyList<PrecoExtra> atuais, IReadOnlyList<PrecoExtra> novos);

    Task<Licenca?> ObterLicencaAsync(Guid id, CancellationToken ct);

    /// <summary>A empresa só para leitura (fuso, documento, situação).</summary>
    Task<Empresa?> LerEmpresaAsync(Guid id, CancellationToken ct);

    /// <summary>Módulos do produto ligados por exceção na empresa (spec 007, FR-011).</summary>
    Task<IReadOnlyList<string>> LigadosPorExcecaoAsync(Guid empresaId, string produto, CancellationToken ct);

    /// <summary>Fatura rastreada, com itens, cobranças e pagamentos.</summary>
    Task<Fatura?> ObterFaturaAsync(Guid id, CancellationToken ct);

    Task<Fatura?> FaturaDaCobrancaAsync(string provedor, string idExterno, CancellationToken ct);

    void AdicionarFatura(Fatura fatura);

    void DefinirVersaoEsperada(Fatura fatura, uint versao);

    /// <summary>Licenças Ativas com ciclo e próximo vencimento até a data (candidatas à geração; a conta fina é do handler).</summary>
    Task<IReadOnlyList<Guid>> LicencasComVencimentoAteAsync(DateOnly ate, CancellationToken ct);

    Task<IReadOnlyList<Guid>> FaturasAsync(SituacaoFatura situacao, DateOnly vencimentoAntesDe, CancellationToken ct);

    /// <summary>Faturas com cobrança Pendente, as mais antigas primeiro, no máximo <paramref name="maximo"/>.</summary>
    Task<IReadOnlyList<Guid>> FaturasComCobrancaPendenteAsync(int maximo, CancellationToken ct);

    /// <summary>Já há fatura da licença para o ciclo que começa nesta data (qualquer situação)?</summary>
    Task<bool> FaturaDoCicloExisteAsync(Guid licencaId, DateOnly cicloInicio, CancellationToken ct);

    /// <summary>A licença tem outra fatura Vencida além de <paramref name="exceto"/>?</summary>
    Task<bool> TemOutraVencidaAsync(Guid licencaId, Guid exceto, CancellationToken ct);

    /// <summary>Trava da etapa do processo diário na transação (<c>pg_try_advisory_xact_lock</c>); falso = outra instância está nela.</summary>
    Task<bool> TravarEtapaAsync(string etapa, CancellationToken ct);
}

/// <summary>Link da área "Minha empresa" nos e-mails (<c>Cobranca:UrlFaturas</c>, research R14); nulo = e-mail sem link.</summary>
public interface IEnderecosCobranca
{
    string? UrlFaturas { get; }
}
