using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Produtos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Licencas;

namespace Tarsys.Backoffice.Application.Gestao.Cobranca;

/// <summary>
/// Regras de faturamento usadas por mais de um caso de uso (spec 008, research R3, R12, R14): a ativação paga, a geração
/// do ciclo pelo processo diário e os avisos por e-mail. Roda dentro da transação do command que chamou.
/// </summary>
public sealed class Faturamento(ICobrancaRepositorio repositorio, IParametros parametros, IContatosDaEmpresa contatos, IFilaEmail fila,
    IEnderecosCobranca enderecos, AvisosProdutos avisos)
{
    public const string Antecedencia = "cobranca.antecedenciaDias";
    public const string Tolerancia = "cobranca.toleranciaDias";
    public const string LembreteDias = "cobranca.lembreteDias";
    public const string DiasPrimeiroVencimento = "cobranca.diasPrimeiroVencimento";

    public Task<int> ParametroAsync(string chave, Guid empresaId, CancellationToken ct) => parametros.ObterAsync<int>(chave, empresaId, ct);

    /// <summary>Sem CPF/CNPJ válido a cobrança paga não começa (Q8, R12): 422 com <c>errors.documento</c>.</summary>
    public static Error? ConferirDocumento(Empresa empresa)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        return empresa.Documento is { } documento && Documento.Validar(documento) is null
            ? null
            : new Error(Error.Codigos.RegraNegocio, "Cadastre o CPF ou CNPJ da empresa antes de ativar uma licença paga.")
            {
                Campos = new Dictionary<string, string[]> { ["documento"] = ["A empresa precisa de um CPF ou CNPJ válido para ser cobrada."] },
            };
    }

    /// <summary>A mensalidade da licença agora, ou nulo se ela ainda não está ligada a um plano.</summary>
    public async Task<ResultadoMensalidade?> MensalidadeAsync(Licenca licenca, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(licenca);
        if (licenca.PlanoId is not { } planoId || await repositorio.LerPlanoAsync(planoId, ct).ConfigureAwait(false) is not { } plano)
        {
            return null;
        }

        var ligados = await repositorio.LigadosPorExcecaoAsync(licenca.EmpresaId, licenca.Produto, ct).ConfigureAwait(false);
        var precos = await repositorio.PrecosExtrasAsync(licenca.Produto, ct).ConfigureAwait(false);
        return Mensalidade.Calcular(plano, licenca.LimitesSobrescritos, ligados, [.. precos.Select(p => p.ComoItem())]);
    }

    /// <summary>
    /// A licença acabou de ficar Ativa (criada assim ou vinda do Trial, FR-005): com mensalidade &gt; 0 e sem isenção, exige o
    /// documento, grava o ciclo (dia de hoje) e gera a primeira fatura, vencendo em hoje + <c>cobranca.diasPrimeiroVencimento</c>.
    /// </summary>
    public async Task<Result<Unit>> AtivacaoPagaAsync(Empresa empresa, Licenca licenca, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        ArgumentNullException.ThrowIfNull(licenca);
        var hoje = Ciclos.Hoje(agora, empresa.FusoHorario);
        if (licenca.DiaVencimento is not null || licenca.EstaIsenta(hoje)
            || await MensalidadeAsync(licenca, ct).ConfigureAwait(false) is not { Cobravel: true } conta)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        if (ConferirDocumento(empresa) is { } semDocumento)
        {
            return semDocumento;
        }

        var dias = await ParametroAsync(DiasPrimeiroVencimento, empresa.Id, ct).ConfigureAwait(false);
        var proximo = Ciclos.Proximo(hoje.Day, hoje);
        var ciclo = licenca.IniciarCiclo(hoje.Day, proximo);
        if (!ciclo.IsSuccess)
        {
            return ciclo;
        }

        var fatura = Fatura.Criar(empresa.Id, licenca.Id, licenca.Produto, hoje, proximo.AddDays(-1), hoje.AddDays(dias), conta.Itens, agora);
        if (!fatura.IsSuccess)
        {
            return fatura.Error!;
        }

        repositorio.AdicionarFatura(fatura.Value);
        await AvisarAsync(empresa, f => ModelosEmailCobranca.FaturaDisponivel(f, empresa.Nome, licenca.Produto, fatura.Value.Total,
            fatura.Value.Vencimento, enderecos.UrlFaturas), ct).ConfigureAwait(false);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>
    /// Fatura do próximo vencimento, se hoje já passou da data de geração (FR-006). Isenta ou sem preço não gera, mas o ciclo
    /// anda para não cobrar o mês depois. Devolve se gerou.
    /// </summary>
    public async Task<bool> GerarDoCicloAsync(Empresa empresa, Licenca licenca, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        ArgumentNullException.ThrowIfNull(licenca);
        if (empresa.Status == StatusEmpresa.Desativada || licenca.Status != StatusLicenca.Ativa
            || licenca.ProximoVencimento is not { } vencimento || licenca.DiaVencimento is not { } dia)
        {
            return false;
        }

        var hoje = Ciclos.Hoje(agora, empresa.FusoHorario);
        var antecedencia = await ParametroAsync(Antecedencia, empresa.Id, ct).ConfigureAwait(false);
        if (Ciclos.DataGeracao(vencimento, antecedencia) > hoje)
        {
            return false;
        }

        var conta = await MensalidadeAsync(licenca, ct).ConfigureAwait(false);
        if (conta is null)
        {
            return false;
        }

        licenca.AvancarCiclo();
        // Fatura do ciclo já existente (ciclo reajustado, geração manual do staff): o ciclo anda e a etapa segue com as outras.
        if (licenca.EstaIsenta(hoje) || !conta.Cobravel
            || await repositorio.FaturaDoCicloExisteAsync(licenca.Id, vencimento, ct).ConfigureAwait(false))
        {
            return false;
        }

        var fatura = Fatura.Criar(empresa.Id, licenca.Id, licenca.Produto, vencimento, Ciclos.Seguinte(dia, vencimento).AddDays(-1), vencimento,
            conta.Itens, agora);
        if (!fatura.IsSuccess)
        {
            return false;
        }

        repositorio.AdicionarFatura(fatura.Value);
        await AvisarAsync(empresa, f => ModelosEmailCobranca.FaturaDisponivel(f, empresa.Nome, licenca.Produto, fatura.Value.Total,
            fatura.Value.Vencimento, enderecos.UrlFaturas), ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>E-mail para os Administradores ativos com e-mail; empresa sem nenhum não recebe (fica no log da fila).</summary>
    public async Task AvisarAsync(Empresa empresa, Func<IReadOnlyList<DestinatarioEmail>, MensagemEmail> mensagem, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        ArgumentNullException.ThrowIfNull(mensagem);
        var administradores = await contatos.AdministradoresAsync(empresa.Id, ct).ConfigureAwait(false);
        if (administradores.Count > 0)
        {
            fila.Enfileirar(mensagem(administradores));
        }
    }

    public string? UrlFaturas => enderecos.UrlFaturas;

    /// <summary>
    /// O que o gateway diz da cobrança (aviso ou conciliação, FR-010–FR-012): paga dá baixa (valor igual) ou marca conferência
    /// (valor diferente), avisa o Administrador e reativa a licença suspensa por inadimplência; expirada ou cancelada fecha a
    /// cobrança sem mexer na fatura.
    /// </summary>
    public async Task AplicarSituacaoGatewayAsync(Fatura fatura, string provedor, SituacaoCobrancaGateway situacao, DateTimeOffset agora,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fatura);
        ArgumentNullException.ThrowIfNull(situacao);
        switch (situacao.Estado)
        {
            case EstadoCobrancaGateway.Paga:
                var registrado = fatura.RegistrarPagamentoGateway(provedor, situacao.IdExterno, situacao.ValorPago ?? 0, situacao.PagaEm ?? agora, agora);
                if (registrado == ResultadoPagamento.Pago && await repositorio.LerEmpresaAsync(fatura.EmpresaId, ct).ConfigureAwait(false) is { } empresa)
                {
                    await AvisarAsync(empresa, f => ModelosEmailCobranca.PagamentoConfirmado(f, empresa.Nome, fatura.Produto, situacao.ValorPago ?? 0,
                        enderecos.UrlFaturas), ct).ConfigureAwait(false);
                    await ReativarSePuderAsync(empresa, fatura, agora, ct).ConfigureAwait(false);
                }

                break;
            case EstadoCobrancaGateway.Expirada:
                fatura.EncerrarCobranca(situacao.IdExterno, SituacaoCobranca.Expirada);
                break;
            case EstadoCobrancaGateway.Cancelada:
                fatura.EncerrarCobranca(situacao.IdExterno, SituacaoCobranca.Cancelada);
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// Fatura paga: a licença suspensa por inadimplência volta a Ativa se não houver outra fatura vencida (R9); a suspensa pelo
    /// staff não volta sozinha. O ciclo pula os meses suspensos (Q6).
    /// </summary>
    public async Task ReativarSePuderAsync(Empresa empresa, Fatura fatura, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        ArgumentNullException.ThrowIfNull(fatura);
        if (await repositorio.ObterLicencaAsync(fatura.LicencaId, ct).ConfigureAwait(false) is not { } licenca
            || await repositorio.TemOutraVencidaAsync(licenca.Id, fatura.Id, ct).ConfigureAwait(false)
            || !licenca.ReativarPorPagamento(agora))
        {
            return;
        }

        licenca.ReajustarCiclo(Ciclos.Hoje(agora, empresa.FusoHorario));
        avisos.ConfiguracaoAlterada(licenca.EmpresaId, licenca.Produto);
    }
}
