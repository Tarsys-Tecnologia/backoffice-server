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
        var medianas = new Dictionary<string, double>();
        foreach (var (caso, dados) in casos)
        {
            var tempos = new List<double>();
            for (var i = 0; i < _chamadas + 5; i++)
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
                    tempos.Add(relogio.Elapsed.TotalMilliseconds);
                }
            }

            tempos.Sort();
            medianas[caso] = (tempos[_chamadas / 2 - 1] + tempos[_chamadas / 2]) / 2;
        }

        var maior = medianas.Values.Max();
        var diferenca = maior - medianas.Values.Min();
        var descricao = string.Join(", ", medianas.Select(m => $"{m.Key}: {m.Value:F1} ms"));
        diferenca.Should().BeLessThan(50, descricao);
        diferenca.Should().BeLessThan(maior * 0.2, descricao);
    }
}
