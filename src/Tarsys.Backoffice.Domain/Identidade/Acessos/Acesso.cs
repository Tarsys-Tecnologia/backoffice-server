using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;

namespace Tarsys.Backoffice.Domain.Identidade.Acessos;

/// <summary>
/// A ligação da pessoa com uma empresa (visão §7.1, ADR-0005): usuário, situação, cargo, unidades e produtos liberados.
/// O <see cref="Entity.Id"/> é o <c>sub</c> do token. Empresa e unidades são ids da Gestao, sem FK (ADR-0001).
/// </summary>
public sealed class Acesso : Entity
{
    public const string ProdutoBackoffice = "BACKOFFICE";

    private readonly List<AcessoUnidade> _unidades = [];
    private readonly List<AcessoProduto> _produtos = [];

    private Acesso()
    {
    }

    public Guid PessoaId { get; private set; }
    public Guid EmpresaId { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public SituacaoAcesso Situacao { get; private set; }
    public Cargo Cargo { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }
    public DateTimeOffset AlteradoEm { get; private set; }

    /// <summary>Token de concorrência otimista (no Postgres, a coluna de sistema <c>xmin</c>).</summary>
    public uint Versao { get; private set; }

    /// <summary>Vazio quando o cargo vale para todas as unidades (<see cref="TodasAsUnidades"/>).</summary>
    public IReadOnlyList<Guid> Unidades => _unidades.Select(u => u.UnidadeId).ToList();

    public IReadOnlyList<string> Produtos => _produtos.Select(p => p.Produto).ToList();

    public bool TodasAsUnidades => Cargo.TodasAsUnidades();

    /// <summary>Alguma mudança pede que as sessões e renovações deste acesso caiam (visão §7.3). Não é persistido.</summary>
    public bool RevogacaoPendente { get; private set; }

    public static Result<Acesso> Criar(Pessoa pessoa, Guid empresaId, Usuario usuario, Cargo cargo,
        IEnumerable<Guid> unidades, IEnumerable<string> produtos,
        IReadOnlyCollection<string> produtosDeCliente, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(pessoa);
        ArgumentNullException.ThrowIfNull(usuario);
        var acesso = new Acesso
        {
            PessoaId = pessoa.Id,
            EmpresaId = empresaId,
            Usuario = usuario.Valor,
            Situacao = SituacaoAcesso.Pendente,
            CriadoEm = agora,
            AlteradoEm = agora,
        };

        return acesso.Aplicar(pessoa, cargo, unidades, produtos, produtosDeCliente) is { } erro ? erro : Result<Acesso>.Success(acesso);
    }

    public Result<Unit> Alterar(Pessoa pessoa, Cargo cargo, IEnumerable<Guid> unidades, IEnumerable<string> produtos,
        IReadOnlyCollection<string> produtosDeCliente, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(pessoa);
        var antes = (Cargo, Unidades: string.Join(',', Unidades.Order()), Produtos: string.Join(',', Produtos.Order()));
        if (Aplicar(pessoa, cargo, unidades, produtos, produtosDeCliente) is { } erro)
        {
            return erro;
        }

        AlteradoEm = agora;
        if (antes != (Cargo, string.Join(',', Unidades.Order()), string.Join(',', Produtos.Order())))
        {
            RevogacaoPendente = true;
        }

        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Convite aceito ou primeira troca da senha provisória.</summary>
    public Result<Unit> Ativar(DateTimeOffset agora)
    {
        if (Situacao != SituacaoAcesso.Pendente)
        {
            return new Error(Error.Codigos.Conflito, $"O acesso está {Situacao}; só um acesso Pendente é ativado.");
        }

        (Situacao, AlteradoEm) = (SituacaoAcesso.Ativo, agora);
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> Desativar(DateTimeOffset agora)
    {
        if (Situacao == SituacaoAcesso.Desativado)
        {
            return new Error(Error.Codigos.Conflito, "O acesso já está desativado.");
        }

        (Situacao, AlteradoEm, RevogacaoPendente) = (SituacaoAcesso.Desativado, agora, true);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Volta a <c>Ativo</c> se a pessoa já tem senha; senão volta a <c>Pendente</c> (data-model.md, transições).</summary>
    public Result<Unit> Reativar(bool pessoaTemSenha, DateTimeOffset agora)
    {
        if (Situacao != SituacaoAcesso.Desativado)
        {
            return new Error(Error.Codigos.Conflito, "Só um acesso desativado é reativado.");
        }

        (Situacao, AlteradoEm) = (pessoaTemSenha ? SituacaoAcesso.Ativo : SituacaoAcesso.Pendente, agora);
        return Result<Unit>.Success(Unit.Value);
    }

    /// <summary>Pede a revogação das sessões sem outra mudança (ex.: troca ou redefinição de senha).</summary>
    public void PedirRevogacao() => RevogacaoPendente = true;

    private Error? Aplicar(Pessoa pessoa, Cargo cargo, IEnumerable<Guid> unidades, IEnumerable<string> produtos,
        IReadOnlyCollection<string> produtosDeCliente)
    {
        ArgumentNullException.ThrowIfNull(unidades);
        ArgumentNullException.ThrowIfNull(produtos);
        if (pessoa.ValidarEmailPara(cargo) is { } erroEmail)
        {
            return erroEmail;
        }

        var listaUnidades = cargo.TodasAsUnidades() ? [] : unidades.Distinct().ToList();
        if (!cargo.TodasAsUnidades() && listaUnidades.Count == 0)
        {
            return ErrosIdentidade.Campo("unidades", "Gerente e Colaborador precisam de ao menos uma unidade.");
        }

        var listaProdutos = produtos.Select(p => (p ?? string.Empty).Trim().ToUpperInvariant()).Distinct().ToList();
        if (cargo == Cargo.StaffTarsys)
        {
            if (listaProdutos.Count != 1 || listaProdutos[0] != ProdutoBackoffice)
            {
                return new Error(Error.Codigos.RegraNegocio, "O staff da Tarsys tem só o produto BACKOFFICE.");
            }
        }
        else if (listaProdutos.Any(p => !produtosDeCliente.Contains(p, StringComparer.Ordinal)))
        {
            return new Error(Error.Codigos.RegraNegocio, "Clientes recebem só produtos do catálogo.");
        }

        Cargo = cargo;
        _unidades.RemoveAll(u => !listaUnidades.Contains(u.UnidadeId));
        _unidades.AddRange(listaUnidades.Where(id => _unidades.TrueForAll(u => u.UnidadeId != id)).Select(id => new AcessoUnidade(Id, id)));
        _produtos.RemoveAll(p => !listaProdutos.Contains(p.Produto, StringComparer.Ordinal));
        _produtos.AddRange(listaProdutos.Where(c => _produtos.TrueForAll(p => p.Produto != c)).Select(c => new AcessoProduto(Id, c)));
        return null;
    }
}

/// <summary>Unidade do acesso (id da <c>gestao.Unidade</c>, sem FK).</summary>
public sealed class AcessoUnidade
{
    private AcessoUnidade()
    {
    }

    internal AcessoUnidade(Guid acessoId, Guid unidadeId) => (AcessoId, UnidadeId) = (acessoId, unidadeId);

    public Guid AcessoId { get; private set; }
    public Guid UnidadeId { get; private set; }
}

/// <summary>Produto liberado para o acesso (do catálogo ou, só para o staff, <c>BACKOFFICE</c>).</summary>
public sealed class AcessoProduto
{
    private AcessoProduto()
    {
    }

    internal AcessoProduto(Guid acessoId, string produto) => (AcessoId, Produto) = (acessoId, produto);

    public Guid AcessoId { get; private set; }
    public string Produto { get; private set; } = string.Empty;
}
