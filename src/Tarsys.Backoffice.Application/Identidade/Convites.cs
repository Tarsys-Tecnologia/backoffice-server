using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Domain.Identidade.Sessoes;

namespace Tarsys.Backoffice.Application.Identidade;

/// <summary>Convite de um acesso pendente com e-mail (spec FR-012): usado ao criar o acesso, ao reenviar e pelo comando criar-staff.</summary>
public interface IConvites
{
    Task<Result<Unit>> EnviarAsync(Acesso acesso, Pessoa pessoa, CancellationToken ct);
}

public sealed class Convites(
    ISessaoRepositorio sessoes,
    IGestaoConsulta gestao,
    IGeradorSegredo gerador,
    IFilaEmail fila,
    IEnderecosLogin enderecos,
    IParametros parametros,
    TimeProvider relogio) : IConvites
{
    public async Task<Result<Unit>> EnviarAsync(Acesso acesso, Pessoa pessoa, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(acesso);
        ArgumentNullException.ThrowIfNull(pessoa);
        var agora = relogio.GetUtcNow();
        if (pessoa.Email is null)
        {
            return new Error(Error.Codigos.RegraNegocio, "O acesso não tem e-mail: use a senha provisória.");
        }

        if (acesso.Situacao != SituacaoAcesso.Pendente)
        {
            return new Error(Error.Codigos.Conflito, "Só um acesso pendente recebe convite.");
        }

        foreach (var anterior in await sessoes.TokensValidosAsync(acesso.Id, FinalidadeToken.Convite, agora, ct).ConfigureAwait(false))
        {
            anterior.Invalidar(agora);
        }

        var empresa = await gestao.ObterEmpresaAsync(acesso.EmpresaId, ct).ConfigureAwait(false)
                      ?? throw new InvalidOperationException($"Empresa {acesso.EmpresaId} do acesso {acesso.Id} não existe.");
        var horas = await parametros.ObterAsync<int>("auth.convite.validadeHoras", acesso.EmpresaId, ct).ConfigureAwait(false);
        var token = gerador.TokenLink();
        sessoes.Adicionar(TokenUsoUnico.Criar(acesso.Id, FinalidadeToken.Convite, token, agora, TimeSpan.FromHours(horas)));
        fila.Enfileirar(ModelosEmail.Convite(pessoa.Email, pessoa.Nome, empresa.Codigo, empresa.Nome, acesso.Usuario, enderecos.Ativar(token), horas));
        return Result<Unit>.Success(Unit.Value);
    }
}
