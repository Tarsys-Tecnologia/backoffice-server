using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.Domain.Gestao.Licencas;

public enum StatusLicenca
{
    Trial,
    Ativa,
    Suspensa,
    Cancelada,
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
    public string Plano { get; private set; } = string.Empty;
    public StatusLicenca Status { get; private set; }
    /// <summary>Sempre em UTC (o front manda com o fuso; o Postgres guarda <c>timestamptz</c> só com offset 0).</summary>
    public DateTimeOffset ValidaDe { get; private set; }
    public DateTimeOffset? ValidaAte { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }
    public DateTimeOffset AlteradaEm { get; private set; }

    /// <summary>Token de concorrência otimista (no Postgres, a coluna de sistema <c>xmin</c>).</summary>
    public uint Versao { get; private set; }

    public static Result<Licenca> Registrar(Guid empresaId, ProdutoTarsys produto, string plano, StatusLicenca status,
        DateTimeOffset validaDe, DateTimeOffset? validaAte, DateTimeOffset agora)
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

        if (ValidarPeriodo(validaDe, validaAte) is { } erro)
        {
            return erro;
        }

        return Result<Licenca>.Success(new Licenca
        {
            EmpresaId = empresaId,
            Produto = produto.Codigo,
            Plano = plano.Trim(),
            Status = status,
            ValidaDe = validaDe.ToUniversalTime(),
            ValidaAte = validaAte?.ToUniversalTime(),
            CriadaEm = agora,
            AlteradaEm = agora,
        });
    }

    /// <summary>Muda o plano e o fim da validade (ex.: prorrogar o trial). Cancelada não muda mais.</summary>
    public Result<Unit> Editar(string plano, DateTimeOffset? validaAte, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(plano);
        if (Status == StatusLicenca.Cancelada)
        {
            return new Error(Error.Codigos.Conflito, "Licença cancelada não pode ser alterada.");
        }

        if (ValidarPeriodo(ValidaDe, validaAte) is { } erro)
        {
            return erro;
        }

        (Plano, ValidaAte, AlteradaEm) = (plano.Trim(), validaAte?.ToUniversalTime(), agora);
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> Aplicar(AcaoLicenca acao, DateTimeOffset agora)
    {
        if (!_transicoes.TryGetValue((Status, acao), out var novo))
        {
            return new Error(Error.Codigos.Conflito, $"Não é possível {Verbo(acao)} uma licença {Status}.");
        }

        (Status, AlteradaEm) = (novo, agora);
        return Result<Unit>.Success(Unit.Value);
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
