using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Domain.Abstractions;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Conexao;

/// <summary>Uma conexão por request, compartilhada pelos contextos de banco (research R3).</summary>
public sealed class ConexaoBanco(NpgsqlDataSource dataSource) : IAsyncDisposable
{
    private NpgsqlConnection? _conexao;

    public NpgsqlConnection Conexao => _conexao ??= dataSource.CreateConnection();

    public async ValueTask DisposeAsync()
    {
        if (_conexao is not null)
        {
            await _conexao.DisposeAsync().ConfigureAwait(false);
        }
    }
}

/// <summary>
/// Transação única do command: todos os contextos de módulo entram nela, e o <see cref="ConfirmarAsync"/>
/// grava as alterações de cada um antes do commit. Handlers não chamam SaveChanges.
/// </summary>
public sealed class UnidadeDeTrabalho(ConexaoBanco conexao, IServiceProvider services, TraducaoUnicidade traducao)
    : IUnidadeDeTrabalho, IAsyncDisposable
{
    private DbTransaction? _transacao;

    private IEnumerable<DbContext> Contextos =>
        services.GetServices<ContextoDeModulo>().Cast<DbContext>().Append(services.GetRequiredService<ComumDbContext>());

    public async Task IniciarAsync(CancellationToken ct)
    {
        if (_transacao is not null)
        {
            throw new InvalidOperationException("Já existe uma transação aberta neste request.");
        }

        if (conexao.Conexao.State != System.Data.ConnectionState.Open)
        {
            await conexao.Conexao.OpenAsync(ct).ConfigureAwait(false);
        }

        _transacao = await conexao.Conexao.BeginTransactionAsync(ct).ConfigureAwait(false);
        foreach (var contexto in Contextos)
        {
            await contexto.Database.UseTransactionAsync(_transacao, ct).ConfigureAwait(false);
        }
    }

    public async Task<Error?> ConfirmarAsync(CancellationToken ct)
    {
        var transacao = _transacao ?? throw new InvalidOperationException("Nenhuma transação aberta.");
        try
        {
            foreach (var contexto in Contextos.Where(c => c.ChangeTracker.HasChanges()))
            {
                await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            // Versão lida pelo cliente ficou para trás (xmin, research R4 da 002).
            await DesfazerAsync(CancellationToken.None).ConfigureAwait(false);
            return new Error(Error.Codigos.Conflito, "O registro foi alterado por outra pessoa. Recarregue e tente de novo.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violacao
                                           && traducao.Traduzir(violacao.ConstraintName) is { } erro)
        {
            // Corrida resolvida pelo índice único (research R2 da 002): vira código do catálogo, não 500.
            await DesfazerAsync(CancellationToken.None).ConfigureAwait(false);
            return erro;
        }

        await transacao.CommitAsync(ct).ConfigureAwait(false);
        await EncerrarAsync().ConfigureAwait(false);
        return null;
    }

    public async Task DesfazerAsync(CancellationToken ct)
    {
        if (_transacao is null)
        {
            return;
        }

        await _transacao.RollbackAsync(ct).ConfigureAwait(false);
        foreach (var contexto in Contextos)
        {
            contexto.ChangeTracker.Clear();
        }

        await EncerrarAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync() => await EncerrarAsync().ConfigureAwait(false);

    private async Task EncerrarAsync()
    {
        if (_transacao is null)
        {
            return;
        }

        foreach (var contexto in Contextos)
        {
            await contexto.Database.UseTransactionAsync(null).ConfigureAwait(false);
        }

        await _transacao.DisposeAsync().ConfigureAwait(false);
        _transacao = null;
    }
}
