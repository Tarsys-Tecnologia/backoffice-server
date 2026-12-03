using System.Diagnostics;
using System.Net;
using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Infra;

namespace Tarsys.Backoffice.IntegrationTests.Identidade;

/// <summary>
/// SC-003 (spec 003, T062): empresa inexistente, usuário inexistente, senha errada e acesso desativado recebem a mesma
/// resposta, e o tempo não denuncia o caso: 30 chamadas por caso depois de aquecer, diferença entre as medianas menor
/// que 50 ms e menor que 20% da maior mediana.
/// </summary>
[Collection(ColecaoBackoffice.Nome)]
public sealed class TempoRespostaTests(BackofficeFactory factory)
{
    private const int _chamadas = 30;
    private readonly Identidades _identidades = new(factory);

    [Fact]
    public async Task Recusas_MesmaRespostaETempoIndistinguivel()
    {
        var empresa = await _identidades.EmpresaAsync("CRM");
        // Cada caso com o seu acesso: o bloqueio (5 erros) não pode mudar o caminho da "senha errada" no meio da medida.
        var desativado = await _identidades.AcessoAsync(empresa, Cargo.Colaborador, ajustar: (a, _) => a.Desativar(DateTimeOffset.UtcNow));
        var casos = new Dictionary<string, Func<int, (string Codigo, string Usuario, string Senha)>>
        {
            ["empresa inexistente"] = _ => ("ZZZNAOEXISTE", "joana", "senha qualquer 1"),
            ["usuario inexistente"] = _ => (empresa.Codigo, "naoexiste", "senha qualquer 1"),
            ["acesso desativado"] = _ => (desativado.Codigo, desativado.Usuario, desativado.Senha),
        };
        var comSenhaErrada = new List<Identidades.AcessoTeste>();
        for (var i = 0; i < (_chamadas + 5) / 4 + 1; i++)
        {
            comSenhaErrada.Add(await _identidades.AcessoAsync(empresa));
        }

        casos["senha errada"] = i => (comSenhaErrada[i / 4].Codigo, comSenhaErrada[i / 4].Usuario, "senha errada demais");

        var navegador = new ClienteOidc(factory);
        var csrf = await navegador.CsrfAsync();
        // Casos intercalados (um de cada por rodada): a carga da máquina, que varia com a suíte rodando em paralelo,
        // afeta todos os casos igual e não vira diferença entre eles.
        var tempos = casos.Keys.ToDictionary(c => c, _ => new List<double>());
        for (var i = 0; i < _chamadas + 5; i++)
        {
            foreach (var (caso, dados) in casos)
            {
                var (codigo, usuario, senha) = dados(i);
                using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/autenticacao/entrar")
                {
                    Content = System.Net.Http.Json.JsonContent.Create(new { codigoEmpresa = codigo, usuario, senha }),
                };
                pedido.Headers.Add("X-CSRF-TOKEN", csrf);
                var relogio = Stopwatch.StartNew();
                var resposta = await navegador.Http.SendAsync(pedido, TestContext.Current.CancellationToken);
                relogio.Stop();
                resposta.StatusCode.Should().Be(HttpStatusCode.Unauthorized, caso);
                (await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("CREDENCIAIS_INVALIDAS", caso);
                if (i >= 5)
                {
                    tempos[caso].Add(relogio.Elapsed.TotalMilliseconds);
                }
            }
        }

        var medianas = tempos.ToDictionary(t => t.Key, t =>
        {
            t.Value.Sort();
            return (t.Value[_chamadas / 2 - 1] + t.Value[_chamadas / 2]) / 2;
        });

        var maior = medianas.Values.Max();
        var diferenca = maior - medianas.Values.Min();
        var descricao = string.Join(", ", medianas.Select(m => $"{m.Key}: {m.Value:F1} ms"));
        diferenca.Should().BeLessThan(50, descricao);
        diferenca.Should().BeLessThan(maior * 0.2, descricao);
    }

    /// <summary>
    /// Esqueci a senha (decisão do Lucas na revisão da 003, T079): 202 sempre e tempo mínimo fixo, para o tempo não
    /// denunciar se o acesso existe (com e-mail confirmado, o caminho gera link e enfileira o e-mail).
    /// </summary>
    [Fact]
    public async Task EsqueciSenha_ExistenteEInexistente_202ETempoIndistinguivel()
    {
        const int chamadas = 12;
        var empresa = await _identidades.EmpresaAsync("CRM");
        var existente = await _identidades.AcessoAsync(empresa, Cargo.Colaborador, email: null, ajustar: (_, p) =>
        {
            p.Editar(p.Nome, $"{p.Nome.Split(' ')[1]}@exemplo.test", false);
            p.ConfirmarEmail();
        });
        var casos = new Dictionary<string, string> { ["existente"] = existente.Usuario, ["inexistente"] = "naoexiste" };

        var navegador = new ClienteOidc(factory);
        var csrf = await navegador.CsrfAsync();
        var medianas = new Dictionary<string, double>();
        foreach (var (caso, usuario) in casos)
        {
            var tempos = new List<double>();
            for (var i = 0; i < chamadas + 2; i++)
            {
                using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/autenticacao/esqueci-senha")
                {
                    Content = System.Net.Http.Json.JsonContent.Create(new { codigoEmpresa = empresa.Codigo, usuario }),
                };
                pedido.Headers.Add("X-CSRF-TOKEN", csrf);
                var relogio = Stopwatch.StartNew();
                var resposta = await navegador.Http.SendAsync(pedido, TestContext.Current.CancellationToken);
                relogio.Stop();
                resposta.StatusCode.Should().Be(HttpStatusCode.Accepted, caso);
                if (i >= 2)
                {
                    tempos.Add(relogio.Elapsed.TotalMilliseconds);
                }
            }

            tempos.Sort();
            medianas[caso] = (tempos[chamadas / 2 - 1] + tempos[chamadas / 2]) / 2;
            tempos[0].Should().BeGreaterThanOrEqualTo(290, $"{caso}: tempo mínimo fixo de 300 ms");
        }

        var maior = medianas.Values.Max();
        var diferenca = maior - medianas.Values.Min();
        var descricao = string.Join(", ", medianas.Select(m => $"{m.Key}: {m.Value:F1} ms"));
        diferenca.Should().BeLessThan(50, descricao);
        diferenca.Should().BeLessThan(maior * 0.2, descricao);
    }
}
