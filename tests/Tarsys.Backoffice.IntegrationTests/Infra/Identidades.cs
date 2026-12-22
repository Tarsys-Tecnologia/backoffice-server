using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.Domain.Identidade.Pessoas;
using Tarsys.Backoffice.Infrastructure.Persistence.Identidade;
using Tarsys.Backoffice.IntegrationTests.Gestao;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>T021 (spec 003): monta empresas, licenças e acessos para os testes do login.</summary>
public sealed class Identidades(BackofficeFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public sealed record EmpresaTeste(Guid Id, string Codigo, Guid Loja1, Guid Loja2);

    public sealed record AcessoTeste(Guid Id, Guid PessoaId, Guid EmpresaId, string Codigo, string Usuario, string Senha);

    /// <summary>A empresa da Tarsys (seed da 002): o staff é um acesso dela.</summary>
    public static readonly EmpresaTeste Tarsys = new(global::Tarsys.Backoffice.Application.Contratos.IGestaoConsulta.IdEmpresaTarsys, "TARSYS",
        Guid.Parse("0193a100-0000-7000-8000-000000000002"), Guid.Parse("0193a100-0000-7000-8000-000000000002"));

    /// <summary>Empresa com duas lojas e licença <c>Trial</c> nos produtos pedidos.</summary>
    public async Task<EmpresaTeste> EmpresaAsync(params string[] licencas)
    {
        var cliente = EmpresasTests.ClienteStaff(factory);
        var codigo = EmpresasTests.CodigoNovo();
        var criada = await cliente.PostAsJsonAsync("/api/v1/empresas",
            new { codigo, nome = $"Empresa {codigo}", unidades = new[] { new { nome = "Loja 1" }, new { nome = "Loja 2" } } }, Ct);
        criada.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await criada.Content.ReadAsStringAsync(Ct));
        var id = json.RootElement.GetProperty("id").GetGuid();
        foreach (var produto in licencas)
        {
            (await cliente.PostAsJsonAsync($"/api/v1/empresas/{id}/licencas",
                new { produto, plano = await factory.PlanoPadraoAsync(produto), status = "Trial", validaDe = DateTimeOffset.UtcNow.AddDays(-1), validaAte = (DateTimeOffset?)null }, Ct))
                .EnsureSuccessStatusCode();
        }

        var loja1 = await factory.ConsultarAsync<Guid>($"select \"Id\" from gestao.\"Unidade\" where \"EmpresaId\" = '{id}' and \"Nome\" = 'Loja 1'");
        var loja2 = await factory.ConsultarAsync<Guid>($"select \"Id\" from gestao.\"Unidade\" where \"EmpresaId\" = '{id}' and \"Nome\" = 'Loja 2'");
        return new EmpresaTeste(id, codigo, loja1, loja2);
    }

    /// <summary>Acesso ativo com senha definida (sem convite), direto no banco.</summary>
    public async Task<AcessoTeste> AcessoAsync(EmpresaTeste empresa, Cargo cargo = Cargo.Colaborador, string[]? produtos = null,
        Guid[]? unidades = null, string? email = null, bool doisFatores = false, string senha = "cavalo bateria grampo",
        Action<Acesso, Pessoa>? ajustar = null, bool ativo = true, bool comSenha = true)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        var usuario = $"u{Guid.NewGuid():N}"[..12];
        await using var escopo = factory.Services.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<IdentidadeDbContext>();
        var hash = escopo.ServiceProvider.GetRequiredService<IHashSenha>();
        var agora = DateTimeOffset.UtcNow;
        var pessoa = Pessoa.Criar($"Pessoa {usuario}", email ?? (cargo.Privilegiado() || doisFatores ? $"{usuario}@exemplo.test" : null), doisFatores, agora).Value;
        if (comSenha)
        {
            pessoa.DefinirSenha(hash.Gerar(senha));
        }

        var acesso = Acesso.Criar(pessoa, empresa.Id, Usuario.Criar(usuario).Value, cargo, unidades ?? [empresa.Loja1],
            produtos ?? (cargo == Cargo.StaffTarsys ? ["BACKOFFICE"] : ["CRM"]), ["CRM", "TARSYSBOT", .. produtos ?? []], agora).Value;
        if (ativo)
        {
            acesso.Ativar(agora);
        }

        ajustar?.Invoke(acesso, pessoa);
        contexto.AddRange(pessoa, acesso);
        await contexto.SaveChangesAsync(Ct);
        return new AcessoTeste(acesso.Id, pessoa.Id, empresa.Id, empresa.Codigo, usuario, senha);
    }
}
