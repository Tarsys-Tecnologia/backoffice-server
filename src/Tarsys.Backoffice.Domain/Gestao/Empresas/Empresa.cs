using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Domain.Gestao.Empresas;

public enum StatusEmpresa
{
    Ativa,
    Desativada,
}

/// <summary>Dados de entrada para criar uma empresa (os campos opcionais podem vir nulos).</summary>
public sealed record DadosEmpresa
{
    public required string Codigo { get; init; }
    public required string Nome { get; init; }
    public string? NomeFantasia { get; init; }
    public string? Documento { get; init; }
    public string? ContatoNome { get; init; }
    public string? ContatoEmail { get; init; }
    public string? ContatoTelefone { get; init; }
    public string? FusoHorario { get; init; }
    public string? Segmento { get; init; }
    public required IReadOnlyList<string> Unidades { get; init; }
}

/// <summary>
/// Empresa (o tenant de todos os produtos, ADR-0008): raiz do agregado com as unidades. Regra do agregado:
/// sempre ao menos uma unidade ativa, nomes de unidade únicos sem diferenciar maiúsculas (data-model.md).
/// </summary>
public sealed class Empresa : Entity
{
    private readonly List<Unidade> _unidades = [];

    private Empresa()
    {
    }

    public string Codigo { get; private set; } = string.Empty;
    public string Nome { get; private set; } = string.Empty;
    public string? NomeFantasia { get; private set; }
    public string? Documento { get; private set; }
    public string? ContatoNome { get; private set; }
    public string? ContatoEmail { get; private set; }
    public string? ContatoTelefone { get; private set; }
    public string FusoHorario { get; private set; } = Empresas.FusoHorario.Padrao;
    public string? Segmento { get; private set; }
    public StatusEmpresa Status { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }

    /// <summary>Token de concorrência otimista (no Postgres, a coluna de sistema <c>xmin</c>).</summary>
    public uint Versao { get; private set; }

    public IReadOnlyList<Unidade> Unidades => _unidades;

    public static Result<Empresa> Criar(DadosEmpresa dados, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var codigo = CodigoEmpresa.Criar(dados.Codigo);
        if (!codigo.IsSuccess)
        {
            return codigo.Error!;
        }

        if (dados.Unidades.Count == 0)
        {
            return Erros.Campo("unidades", "Informe ao menos uma unidade.");
        }

        var empresa = new Empresa { Codigo = codigo.Value.Valor, Status = StatusEmpresa.Ativa, CriadaEm = agora };
        if (empresa.AplicarDados(dados.Nome, dados.NomeFantasia, dados.Documento, dados.ContatoNome, dados.ContatoEmail,
                dados.ContatoTelefone, dados.FusoHorario, dados.Segmento) is { } erro)
        {
            return erro;
        }

        foreach (var nome in dados.Unidades)
        {
            if (empresa.IncluirUnidade(nome, agora) is { IsSuccess: false } falha)
            {
                return falha.Error!.Code == Error.Codigos.Conflito
                    ? Erros.Campo("unidades", "Há unidades com o mesmo nome.")
                    : falha.Error;
            }
        }

        return Result<Empresa>.Success(empresa);
    }

    /// <summary>Edita os dados da empresa. O código nunca muda.</summary>
    public Error? Editar(string nome, string? nomeFantasia, string? documento, string? contatoNome, string? contatoEmail,
        string? contatoTelefone, string? fusoHorario, string? segmento) =>
        AplicarDados(nome, nomeFantasia, documento, contatoNome, contatoEmail, contatoTelefone, fusoHorario, segmento);

    /// <summary>Desativa a empresa (spec 004, FR-014). Quem chama derruba as sessões e avisa os produtos.</summary>
    public Error? Desativar()
    {
        if (Status == StatusEmpresa.Desativada)
        {
            return new Error(Error.Codigos.RegraNegocio, "A empresa já está desativada.");
        }

        Status = StatusEmpresa.Desativada;
        return null;
    }

    /// <summary>Reativa a empresa; acessos, cargos e senhas ficam como estavam (spec 004, FR-014).</summary>
    public Error? Reativar()
    {
        if (Status == StatusEmpresa.Ativa)
        {
            return new Error(Error.Codigos.RegraNegocio, "A empresa já está ativa.");
        }

        Status = StatusEmpresa.Ativa;
        return null;
    }

    public Result<Unidade> IncluirUnidade(string nome, DateTimeOffset agora)
    {
        if (Status == StatusEmpresa.Desativada)
        {
            return new Error(Error.Codigos.RegraNegocio, "A empresa está desativada. Reative antes de incluir unidades.");
        }

        var limpo = (nome ?? string.Empty).Trim();
        if (limpo.Length is 0 or > 100)
        {
            return Erros.Campo("nome", "O nome da unidade tem de 1 a 100 caracteres.");
        }

        if (NomeEmUso(limpo, ignorar: null))
        {
            return new Error(Error.Codigos.Conflito, $"Já existe uma unidade chamada \"{limpo}\" nesta empresa.");
        }

        var unidade = new Unidade(Id, limpo, agora);
        _unidades.Add(unidade);
        return Result<Unidade>.Success(unidade);
    }

    public Error? RenomearUnidade(Guid unidadeId, string nome)
    {
        if (Encontrar(unidadeId) is not { } unidade)
        {
            return NaoEncontrada();
        }

        var limpo = (nome ?? string.Empty).Trim();
        if (limpo.Length is 0 or > 100)
        {
            return Erros.Campo("nome", "O nome da unidade tem de 1 a 100 caracteres.");
        }

        if (NomeEmUso(limpo, ignorar: unidadeId))
        {
            return new Error(Error.Codigos.Conflito, $"Já existe uma unidade chamada \"{limpo}\" nesta empresa.");
        }

        unidade.Renomear(limpo);
        return null;
    }

    public Error? DesativarUnidade(Guid unidadeId)
    {
        if (Encontrar(unidadeId) is not { } unidade)
        {
            return NaoEncontrada();
        }

        if (unidade.Ativa && _unidades.Count(u => u.Ativa) == 1)
        {
            return new Error(Error.Codigos.RegraNegocio, "A empresa precisa de ao menos uma unidade ativa.");
        }

        unidade.Desativar();
        return null;
    }

    public Error? ReativarUnidade(Guid unidadeId)
    {
        if (Encontrar(unidadeId) is not { } unidade)
        {
            return NaoEncontrada();
        }

        unidade.Reativar();
        return null;
    }

    private Error? AplicarDados(string nome, string? nomeFantasia, string? documento, string? contatoNome,
        string? contatoEmail, string? contatoTelefone, string? fusoHorario, string? segmento)
    {
        var nomeLimpo = (nome ?? string.Empty).Trim();
        if (nomeLimpo.Length is 0 or > 150)
        {
            return Erros.Campo("nome", "O nome tem de 1 a 150 caracteres.");
        }

        var fuso = string.IsNullOrWhiteSpace(fusoHorario) ? Empresas.FusoHorario.Padrao : fusoHorario.Trim();
        if (Empresas.FusoHorario.Validar(fuso) is { } erroFuso)
        {
            return erroFuso;
        }

        var doc = string.IsNullOrWhiteSpace(documento) ? null : documento.Trim();
        if (doc is not null && Empresas.Documento.Validar(doc) is { } erroDocumento)
        {
            return erroDocumento;
        }

        Nome = nomeLimpo;
        NomeFantasia = Vazio(nomeFantasia);
        Documento = doc;
        ContatoNome = Vazio(contatoNome);
        ContatoEmail = Vazio(contatoEmail);
        ContatoTelefone = Vazio(contatoTelefone);
        FusoHorario = fuso;
        Segmento = Vazio(segmento);
        return null;
    }

    private bool NomeEmUso(string nome, Guid? ignorar) =>
        _unidades.Any(u => u.Id != ignorar && u.NomeNormalizado == Unidade.Normalizar(nome));

    private Unidade? Encontrar(Guid unidadeId) => _unidades.FirstOrDefault(u => u.Id == unidadeId);

    private static Error NaoEncontrada() => new(Error.Codigos.NaoEncontrado, "Unidade não encontrada.");

    private static string? Vazio(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}

/// <summary>Unidade (a "loja"). O id é o mesmo que os produtos vão usar (ADR-0008).</summary>
public sealed class Unidade : Entity
{
    private Unidade()
    {
    }

    internal Unidade(Guid empresaId, string nome, DateTimeOffset agora)
    {
        EmpresaId = empresaId;
        Ativa = true;
        CriadaEm = agora;
        Renomear(nome);
    }

    public Guid EmpresaId { get; private set; }
    public string Nome { get; private set; } = string.Empty;
    public string NomeNormalizado { get; private set; } = string.Empty;
    public bool Ativa { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }

    internal static string Normalizar(string nome) => nome.Trim().ToLowerInvariant();

    internal void Renomear(string nome)
    {
        Nome = nome.Trim();
        NomeNormalizado = Normalizar(nome);
    }

    internal void Desativar() => Ativa = false;

    internal void Reativar() => Ativa = true;
}
