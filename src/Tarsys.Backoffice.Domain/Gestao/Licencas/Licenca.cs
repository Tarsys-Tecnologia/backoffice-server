using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Cobranca;
using Tarsys.Backoffice.Domain.Gestao.Empresas;
using Tarsys.Backoffice.Domain.Gestao.Planos;

namespace Tarsys.Backoffice.Domain.Gestao.Licencas;

public enum StatusLicenca
{
    Trial,
    Ativa,
    Suspensa,
    Cancelada,
}

/// <summary>Por que a licença está suspensa (spec 008, research R9): só a por inadimplência volta sozinha com o pagamento.</summary>
public enum MotivoSuspensao
{
    Staff,
    Inadimplencia,
}

/// <summary>Ações de mudança de situação (endpoints <c>POST /licencas/{id}/{acao}</c>, research R3).</summary>
public enum AcaoLicenca
{
    Ativar,
    Suspender,
    Reativar,
    Cancelar,
}

/// <summary>
/// Licença de uma empresa num produto (data-model.md, FR-008 a FR-011). Uma vigente por empresa e produto é garantida
/// pelo índice único parcial <c>IX_Licenca_Vigente</c>; as transições ficam aqui.
/// </summary>
public sealed class Licenca : Entity
{
    private static readonly Dictionary<(StatusLicenca De, AcaoLicenca Acao), StatusLicenca> _transicoes = new()
    {
        [(StatusLicenca.Trial, AcaoLicenca.Ativar)] = StatusLicenca.Ativa,
        [(StatusLicenca.Trial, AcaoLicenca.Suspender)] = StatusLicenca.Suspensa,
        [(StatusLicenca.Ativa, AcaoLicenca.Suspender)] = StatusLicenca.Suspensa,
        [(StatusLicenca.Suspensa, AcaoLicenca.Reativar)] = StatusLicenca.Ativa,
        [(StatusLicenca.Trial, AcaoLicenca.Cancelar)] = StatusLicenca.Cancelada,
        [(StatusLicenca.Ativa, AcaoLicenca.Cancelar)] = StatusLicenca.Cancelada,
        [(StatusLicenca.Suspensa, AcaoLicenca.Cancelar)] = StatusLicenca.Cancelada,
    };

    private Licenca()
    {
    }

    public Guid EmpresaId { get; private set; }
    public string Produto { get; private set; } = string.Empty;
    /// <summary>Código do plano (sempre igual a <see cref="Planos.Plano.Codigo"/>; expand/contract da spec 007, research R3).</summary>
    public string Plano { get; private set; } = string.Empty;

    /// <summary>Plano do catálogo. Nulo só no banco, para licenças anteriores à migração da 007 (expand/contract).</summary>
    public Guid? PlanoId { get; private set; }

    /// <summary>Limites que sobrescrevem os do plano (catálogo fixo), em ordem ordinal.</summary>
    public SortedDictionary<string, int> LimitesSobrescritos { get; private set; } = new(StringComparer.Ordinal);
    public StatusLicenca Status { get; private set; }
    /// <summary>Sempre em UTC (o front manda com o fuso; o Postgres guarda <c>timestamptz</c> só com offset 0).</summary>
    public DateTimeOffset ValidaDe { get; private set; }
    public DateTimeOffset? ValidaAte { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }
    public DateTimeOffset AlteradaEm { get; private set; }

    /// <summary>Token de concorrência otimista (no Postgres, a coluna de sistema <c>xmin</c>).</summary>
    public uint Versao { get; private set; }

    /// <summary>Dia do vencimento (1–31), gravado na primeira ativação paga (spec 008, R3). Nulo = sem ciclo de cobrança.</summary>
    public int? DiaVencimento { get; private set; }

    /// <summary>Próximo vencimento a gerar, no fuso da empresa.</summary>
    public DateOnly? ProximoVencimento { get; private set; }

    public bool Isenta { get; private set; }

    /// <summary>Último dia da isenção; nulo com <see cref="Isenta"/> = sem fim.</summary>
    public DateOnly? IsentaAte { get; private set; }

    public string? MotivoIsencao { get; private set; }

    /// <summary>Só com <see cref="StatusLicenca.Suspensa"/>.</summary>
    public MotivoSuspensao? MotivoSuspensao { get; private set; }

    public static Result<Licenca> Registrar(Guid empresaId, ProdutoTarsys produto, Planos.Plano plano, StatusLicenca status,
        DateTimeOffset validaDe, DateTimeOffset? validaAte, IReadOnlyDictionary<string, int>? limites, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(produto);
        ArgumentNullException.ThrowIfNull(plano);
        if (!produto.Licenciavel)
        {
            return new Error(Error.Codigos.RegraNegocio, $"O produto {produto.Codigo} não é vendido; não recebe licença.");
        }

        if (status is not (StatusLicenca.Trial or StatusLicenca.Ativa))
        {
            return Erros.Campo("status", "A licença nasce Trial ou Ativa.");
        }

        if ((ValidarPeriodo(validaDe, validaAte) ?? ValidarPlano(produto.Codigo, plano, null, limites)) is { } erro)
        {
            return erro;
        }

        return Result<Licenca>.Success(new Licenca
        {
            EmpresaId = empresaId,
            Produto = produto.Codigo,
            Plano = plano.Codigo,
            PlanoId = plano.Id,
            LimitesSobrescritos = CatalogoLimites.Normalizar(limites),
            Status = status,
            ValidaDe = validaDe.ToUniversalTime(),
            ValidaAte = validaAte?.ToUniversalTime(),
            CriadaEm = agora,
            AlteradaEm = agora,
        });
    }

    /// <summary>
    /// Muda o plano, o fim da validade (ex.: prorrogar o trial) e a sobrescrita de limites. Cancelada não muda mais.
    /// Plano arquivado só se for o atual.
    /// </summary>
    public Result<Unit> Editar(Planos.Plano plano, DateTimeOffset? validaAte, IReadOnlyDictionary<string, int>? limites, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(plano);
        if (Status == StatusLicenca.Cancelada)
        {
            return new Error(Error.Codigos.Conflito, "Licença cancelada não pode ser alterada.");
        }

        if ((ValidarPeriodo(ValidaDe, validaAte) ?? ValidarPlano(Produto, plano, PlanoId, limites)) is { } erro)
        {
            return erro;
        }

        (Plano, PlanoId, LimitesSobrescritos, ValidaAte, AlteradaEm) =
            (plano.Codigo, plano.Id, CatalogoLimites.Normalizar(limites), validaAte?.ToUniversalTime(), agora);
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> Aplicar(AcaoLicenca acao, DateTimeOffset agora)
    {
        if (!_transicoes.TryGetValue((Status, acao), out var novo))
        {
            return new Error(Error.Codigos.Conflito, $"Não é possível {Verbo(acao)} uma licença {Status}.");
        }

        (Status, AlteradaEm) = (novo, agora);
        MotivoSuspensao = novo == StatusLicenca.Suspensa ? Licencas.MotivoSuspensao.Staff : null;
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Liga o ciclo de cobrança (ativação paga ou staff, spec 008, R3, R17). Só licença Ativa e uma vez.</summary>
    public Result<Unit> IniciarCiclo(int dia, DateOnly proximoVencimento)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dia, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dia, 31);
        if (DiaVencimento is not null)
        {
            return new Error(Error.Codigos.Conflito, "A licença já tem ciclo de cobrança.");
        }

        if (Status != StatusLicenca.Ativa)
        {
            return new Error(Error.Codigos.Conflito, $"Só licença Ativa tem cobrança; esta está {Status}.");
        }

        (DiaVencimento, ProximoVencimento) = (dia, proximoVencimento);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Depois de gerar a fatura do ciclo: o próximo vencimento é o mesmo dia no mês seguinte.</summary>
    public void AvancarCiclo()
    {
        if (DiaVencimento is { } dia && ProximoVencimento is { } proximo)
        {
            ProximoVencimento = Ciclos.Seguinte(dia, proximo);
        }
    }

    /// <summary>Ao voltar de uma suspensão (Q6): vencimento que ficou no passado pula para o primeiro de hoje em diante.</summary>
    public void ReajustarCiclo(DateOnly hoje)
    {
        if (DiaVencimento is { } dia && ProximoVencimento is { } proximo && proximo < hoje)
        {
            ProximoVencimento = Ciclos.Proximo(dia, hoje.AddDays(-1));
        }
    }

    public Result<Unit> Isentar(string motivo, DateOnly? ate, DateOnly hoje)
    {
        var texto = motivo?.Trim() ?? string.Empty;
        if (texto.Length is < 3 or > 200)
        {
            return Erros.Campo("motivo", "Escreva o motivo da isenção (3 a 200 caracteres).");
        }

        if (ate < hoje)
        {
            return Erros.Campo("ate", "A isenção não pode terminar no passado.");
        }

        (Isenta, IsentaAte, MotivoIsencao) = (true, ate, texto);
        return Result<Unit>.Success(Unit.Value);
    }

    public void RemoverIsencao() => (Isenta, IsentaAte, MotivoIsencao) = (false, null, null);

    public bool EstaIsenta(DateOnly hoje) => Isenta && (IsentaAte is not { } ate || hoje <= ate);

    /// <summary>Suspensão automática por fatura vencida além da tolerância (spec 008, FR-015). Só licença Ativa.</summary>
    public Result<Unit> SuspenderPorInadimplencia(DateTimeOffset agora)
    {
        if (Status != StatusLicenca.Ativa)
        {
            return new Error(Error.Codigos.Conflito, $"Não é possível suspender uma licença {Status}.");
        }

        (Status, MotivoSuspensao, AlteradaEm) = (StatusLicenca.Suspensa, Licencas.MotivoSuspensao.Inadimplencia, agora);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Pagamento da pendência: reativa só a suspensão por inadimplência (R9). Devolve se reativou.</summary>
    public bool ReativarPorPagamento(DateTimeOffset agora)
    {
        if (Status != StatusLicenca.Suspensa || MotivoSuspensao != Licencas.MotivoSuspensao.Inadimplencia)
        {
            return false;
        }

        (Status, MotivoSuspensao, AlteradaEm) = (StatusLicenca.Ativa, null, agora);
        return true;
    }

    /// <summary>Limites efetivos: a sobrescrita, senão o plano (research R2).</summary>
    public IReadOnlyDictionary<string, int> LimitesEfetivos(Planos.Plano plano)
    {
        ArgumentNullException.ThrowIfNull(plano);
        return CatalogoLimites.Efetivos(plano.Limites, LimitesSobrescritos);
    }

    private static Error? ValidarPlano(string produto, Planos.Plano plano, Guid? atual, IReadOnlyDictionary<string, int>? limites)
    {
        if (plano.Produto != produto)
        {
            return Erros.Campo("plano", $"O plano {plano.Codigo} é do {plano.Produto}, não do {produto}.");
        }

        if (plano.Situacao == SituacaoPlano.Arquivado && plano.Id != atual)
        {
            return new Error(Error.Codigos.RegraNegocio, $"O plano {plano.Codigo} está arquivado e não pode ser escolhido.");
        }

        return CatalogoLimites.Validar(limites, "limites");
    }

    private static Error? ValidarPeriodo(DateTimeOffset validaDe, DateTimeOffset? validaAte) =>
        validaAte is { } fim && fim <= validaDe
            ? Erros.Campo("validaAte", "O fim da validade precisa ser depois do início.")
            : null;

    private static string Verbo(AcaoLicenca acao) => acao switch
    {
        AcaoLicenca.Ativar => "ativar",
        AcaoLicenca.Suspender => "suspender",
        AcaoLicenca.Reativar => "reativar",
        _ => "cancelar",
    };
}
