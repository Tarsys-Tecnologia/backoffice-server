using Microsoft.EntityFrameworkCore;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;
using Tarsys.Backoffice.Domain.Identidade.Suporte;

namespace Tarsys.Backoffice.Infrastructure.Persistence.Identidade;

/// <summary>Escrita de pessoas e acessos pelo contexto do Identidade (entra na transação do command).</summary>
public sealed class AcessoRepositorio(IdentidadeDbContext contexto) : IAcessoRepositorio
{
    public async Task<(Acesso Acesso, Pessoa Pessoa)?> ObterPorUsuarioAsync(Guid empresaId, string usuario, CancellationToken ct)
    {
        var acesso = await contexto.Set<Acesso>()
            .SingleOrDefaultAsync(a => a.EmpresaId == empresaId && a.Usuario == usuario, ct).ConfigureAwait(false);
        return acesso is null ? null : (acesso, await PessoaAsync(acesso, ct).ConfigureAwait(false));
    }

    public async Task<(Acesso Acesso, Pessoa Pessoa)?> ObterAsync(Guid acessoId, CancellationToken ct)
    {
        var acesso = await contexto.Set<Acesso>().SingleOrDefaultAsync(a => a.Id == acessoId, ct).ConfigureAwait(false);
        return acesso is null ? null : (acesso, await PessoaAsync(acesso, ct).ConfigureAwait(false));
    }

    public Task<bool> UsuarioExisteAsync(Guid empresaId, string usuario, CancellationToken ct) =>
        contexto.Set<Acesso>().AnyAsync(a => a.EmpresaId == empresaId && a.Usuario == usuario, ct);

    public void Adicionar(Pessoa pessoa, Acesso acesso)
    {
        contexto.Set<Pessoa>().Add(pessoa);
        contexto.Set<Acesso>().Add(acesso);
    }

    public void DefinirVersaoEsperada(Acesso acesso, uint versao) =>
        contexto.Entry(acesso).Property(a => a.Versao).OriginalValue = versao;

    public Task<int> ContarAdministradoresAtivosAsync(Guid empresaId, CancellationToken ct) =>
        contexto.Set<Acesso>().CountAsync(a => a.EmpresaId == empresaId && a.Cargo == Cargo.Administrador && a.Situacao == SituacaoAcesso.Ativo, ct);

    public Task<bool> ExisteStaffAtivoAsync(CancellationToken ct) =>
        contexto.Set<Acesso>().AnyAsync(a => a.Cargo == Cargo.StaffTarsys && a.Situacao == SituacaoAcesso.Ativo, ct);

    public Task TravarEmpresaAsync(Guid empresaId, CancellationToken ct) =>
        // Trava de transação do Postgres pela empresa: alterações de acessos da mesma empresa rodam uma depois da outra.
        contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({empresaId.ToString()}, 0))", ct);

    private Task<Pessoa> PessoaAsync(Acesso acesso, CancellationToken ct) =>
        contexto.Set<Pessoa>().SingleAsync(p => p.Id == acesso.PessoaId, ct);
}

/// <summary>Sessões de login, códigos, tokens de uso único e registro de autenticação.</summary>
public sealed class SessaoRepositorio(IdentidadeDbContext contexto) : ISessaoRepositorio
{
    public Task<SessaoLogin?> ObterSessaoAsync(Guid sessaoId, CancellationToken ct) =>
        contexto.Set<SessaoLogin>().SingleOrDefaultAsync(s => s.Id == sessaoId, ct);

    public void Adicionar(SessaoLogin sessao) => contexto.Set<SessaoLogin>().Add(sessao);

    public Task<CodigoVerificacao?> ObterCodigoVivoAsync(Guid sessaoId, CancellationToken ct) =>
        contexto.Set<CodigoVerificacao>()
            .Where(c => c.SessaoLoginId == sessaoId && c.UsadoEm == null)
            .OrderByDescending(c => c.EnviadoEm)
            .FirstOrDefaultAsync(ct);

    public void Adicionar(CodigoVerificacao codigo) => contexto.Set<CodigoVerificacao>().Add(codigo);

    public Task<TokenUsoUnico?> ObterTokenAsync(string hashToken, CancellationToken ct) =>
        contexto.Set<TokenUsoUnico>().SingleOrDefaultAsync(t => t.HashToken == hashToken, ct);

    public async Task<IReadOnlyList<TokenUsoUnico>> TokensValidosAsync(Guid acessoId, FinalidadeToken finalidade,
        DateTimeOffset agora, CancellationToken ct) =>
        await contexto.Set<TokenUsoUnico>()
            .Where(t => t.AcessoId == acessoId && t.Finalidade == finalidade && t.UsadoEm == null && t.InvalidadoEm == null && t.ExpiraEm > agora)
            .ToListAsync(ct).ConfigureAwait(false);

    public void Adicionar(TokenUsoUnico token) => contexto.Set<TokenUsoUnico>().Add(token);

    public void Registrar(RegistroAutenticacao registro) => contexto.Set<RegistroAutenticacao>().Add(registro);
}

/// <summary>Sessões de suporte pelo contexto do Identidade (spec 006).</summary>
public sealed class SessaoSuporteRepositorio(IdentidadeDbContext contexto) : ISessaoSuporteRepositorio
{
    public Task<SessaoSuporte?> ObterAsync(Guid sessaoId, CancellationToken ct) =>
        contexto.Set<SessaoSuporte>().SingleOrDefaultAsync(s => s.Id == sessaoId, ct);

    public Task<SessaoSuporte?> ObterAtivaAsync(Guid staffAcessoId, Guid empresaId, string produto, DateTimeOffset agora, CancellationToken ct) =>
        contexto.Set<SessaoSuporte>()
            .Where(s => s.StaffAcessoId == staffAcessoId && s.EmpresaId == empresaId && s.Produto == produto
                        && s.EncerradaEm == null && s.FimPrevisto > agora)
            .OrderByDescending(s => s.IniciadaEm)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<SessaoSuporte>> AtivasDoStaffAsync(Guid staffAcessoId, DateTimeOffset agora, CancellationToken ct) =>
        await contexto.Set<SessaoSuporte>()
            .Where(s => s.StaffAcessoId == staffAcessoId && s.EncerradaEm == null && s.FimPrevisto > agora)
            .ToListAsync(ct).ConfigureAwait(false);

    public void Adicionar(SessaoSuporte sessao) => contexto.Set<SessaoSuporte>().Add(sessao);
}
