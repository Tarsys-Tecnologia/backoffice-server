using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>Servidor SMTP de teste (Mailpit) em container; o teste lê as mensagens pela API HTTP dele (research R14).</summary>
public sealed class Mailpit : IAsyncDisposable
{
    private readonly IContainer _container = new ContainerBuilder("axllent/mailpit:latest")
        .WithPortBinding(1025, true)
        .WithPortBinding(8025, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(8025).ForPath("/livez")))
        .Build();

    private HttpClient? _api;

    public string Host => _container.Hostname;

    public int PortaSmtp => _container.GetMappedPublicPort(1025);

    public async Task IniciarAsync()
    {
        await _container.StartAsync();
        _api = new HttpClient { BaseAddress = new Uri($"http://{_container.Hostname}:{_container.GetMappedPublicPort(8025)}") };
    }

    /// <summary>Espera até <paramref name="limite"/> por uma mensagem com o assunto e devolve o JSON completo dela.</summary>
    public async Task<JsonElement?> AguardarMensagemAsync(string assunto, TimeSpan limite, CancellationToken ct)
    {
        var fim = DateTimeOffset.UtcNow + limite;
        while (DateTimeOffset.UtcNow < fim)
        {
            var busca = await _api!.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={Uri.EscapeDataString($"subject:\"{assunto}\"")}", ct);
            var mensagens = busca.GetProperty("messages");
            if (mensagens.GetArrayLength() > 0)
            {
                var id = mensagens[0].GetProperty("ID").GetString();
                return await _api!.GetFromJsonAsync<JsonElement>($"/api/v1/message/{id}", ct);
            }

            await Task.Delay(250, ct);
        }

        return null;
    }

    /// <summary>Último e-mail para o destinatário com o assunto (spec 003: código, convite e redefinição).</summary>
    public async Task<JsonElement?> AguardarMensagemParaAsync(string email, string assunto, TimeSpan limite, CancellationToken ct)
    {
        var fim = DateTimeOffset.UtcNow + limite;
        while (DateTimeOffset.UtcNow < fim)
        {
            var consulta = Uri.EscapeDataString($"to:\"{email}\" subject:\"{assunto}\"");
            var busca = await _api!.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={consulta}", ct);
            var mensagens = busca.GetProperty("messages");
            if (mensagens.GetArrayLength() > 0)
            {
                var id = mensagens[0].GetProperty("ID").GetString();
                return await _api!.GetFromJsonAsync<JsonElement>($"/api/v1/message/{id}", ct);
            }

            await Task.Delay(250, ct);
        }

        return null;
    }

    public async ValueTask DisposeAsync()
    {
        _api?.Dispose();
        await _container.DisposeAsync();
    }
}
