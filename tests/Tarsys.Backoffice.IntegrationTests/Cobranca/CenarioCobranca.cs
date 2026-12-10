using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Gestao.Features.Parametros.DefinirValorParametro;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Identidade.Acessos;
using Tarsys.Backoffice.IntegrationTests.Gestao;
using Tarsys.Backoffice.IntegrationTests.Infra;
using Tarsys.Backoffice.IntegrationTests.MinhaEmpresa;
using Tarsys.Backoffice.IntegrationTests.Planos;

namespace Tarsys.Backoffice.IntegrationTests.Cobranca;

/// <summary>
/// T002 (spec 008, plan "Testing"): o staff, planos com preço, catálogo de extras, licenças no plano e o gateway falso.
/// O catálogo de extras é um por produto e a coleção é compartilhada: cada teste que depende dele grava o seu antes.
/// </summary>
public sealed class CenarioCobranca(BackofficeFactory factory)
{
    /// <summary>Módulos do plano "inicial" do Bot nos testes: sem <c>BOT.ATENDIMENTO</c>, que entra por exceção.</summary>
    public static readonly string[] ModulosBotInicial = ["BOT.CORE", "BOT.FLUXOS"];

    public CenarioPlanos Planos { get; } = new(factory);

    public HttpClient Staff => Planos.Staff;

    public GatewayPagamentoFalso Gateway => factory.Gateway;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<JsonDocument> JsonAsync(HttpResponseMessage resposta) => CenarioPlanos.JsonAsync(resposta);

    public static Task<string> CodigoErroAsync(HttpResponseMessage resposta) => CenarioPlanos.CodigoErroAsync(resposta);

    public Task<HttpResponseMessage> PrecoPlanoAsync(Guid planoId, long? precoMensal, string versao) =>
        Staff.PutAsJsonAsync($"/api/v1/planos/{planoId}/preco", new { precoMensal, versao }, Ct);

    /// <summary>Plano do Bot (limite de 1 número) com o preço dado.</summary>
    public async Task<CenarioPlanos.PlanoTeste> PlanoComPrecoAsync(long? precoMensal, string produto = "TARSYSBOT", string[]? modulos = null,
        object? limites = null)
    {
        var plano = await Planos.PlanoAsync(produto, modulos ?? ModulosBotInicial, limites ?? new Dictionary<string, int> { ["MaxInstancias"] = 1 });
        if (precoMensal is not null)
        {
            var resposta = await PrecoPlanoAsync(plano.Id, precoMensal, await Planos.VersaoPlanoAsync(plano.Id));
            resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, await resposta.Content.ReadAsStringAsync(Ct));
        }

        return plano;
    }

    public async Task<JsonDocument> ExtrasAsync(string produto)
    {
        var resposta = await Staff.GetAsync($"/api/v1/produtos/{produto}/precos-extras", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        return await JsonAsync(resposta);
    }

    public Task<HttpResponseMessage> PutExtrasAsync(string produto, object[] itens, string? versao) =>
        Staff.PutAsJsonAsync($"/api/v1/produtos/{produto}/precos-extras", new { itens, versao }, Ct);

    /// <summary>Troca o catálogo de extras do produto pelo dado, com a versão atual.</summary>
    public async Task ExtrasDoProdutoAsync(string produto, params object[] itens)
    {
        string? versao;
        using (var atual = await ExtrasAsync(produto))
        {
            versao = atual.RootElement.TryGetProperty("versao", out var v) ? v.GetString() : null;
        }

        var resposta = await PutExtrasAsync(produto, itens, versao);
        resposta.StatusCode.Should().Be(HttpStatusCode.NoContent, await resposta.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Catálogo do exemplo da spec: R$ 59,90 por número a mais e R$ 39,90 pelo módulo de atendimento.</summary>
    public Task ExtrasDoExemploAsync() => ExtrasDoProdutoAsync("TARSYSBOT",
        new { tipo = "Limite", item = "MaxInstancias", precoUnitario = 5990 },
        new { tipo = "Modulo", item = "BOT.ATENDIMENTO", precoUnitario = 3990 });

    public Task<HttpResponseMessage> LigarModuloAsync(Guid empresaId, string modulo, bool ligado = true) =>
        Staff.PutAsJsonAsync($"/api/v1/empresas/{empresaId}/modulos/{modulo}", new { ligado }, Ct);

    public async Task<JsonDocument> MensalidadeAsync(Guid licencaId)
    {
        var resposta = await Staff.GetAsync($"/api/v1/licencas/{licencaId}/mensalidade", Ct);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        return await JsonAsync(resposta);
    }

    /// <summary>CPF válido de teste (o documento não é único entre empresas).</summary>
    public const string CpfTeste = "52998224725";

    public const string Fuso = "America/Sao_Paulo";

    /// <summary>"Hoje" no fuso das empresas de teste.</summary>
    public static DateOnly Hoje(DateTimeOffset? agora = null) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora ?? DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(Fuso)).DateTime);

    /// <summary>Meio-dia (no fuso de teste) do dia dado, para rodar o processo diário "naquele dia".</summary>
    public static DateTimeOffset MeioDia(DateOnly dia) => new(dia.ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero);

    /// <summary>Empresa com documento (ou sem), duas lojas e o fuso de teste.</summary>
    public async Task<Identidades.EmpresaTeste> EmpresaAsync(string? documento = CpfTeste)
    {
        var codigo = EmpresasTests.CodigoNovo();
        var criada = await Staff.PostAsJsonAsync("/api/v1/empresas", new
        {
            codigo,
            nome = $"Empresa {codigo}",
            documento,
            fusoHorario = Fuso,
            unidades = new[] { new { nome = "Loja 1" }, new { nome = "Loja 2" } },
        }, Ct);
        criada.StatusCode.Should().Be(HttpStatusCode.Created, await criada.Content.ReadAsStringAsync(Ct));
        using var json = await JsonAsync(criada);
        var id = json.RootElement.GetProperty("id").GetGuid();
        var loja1 = await factory.ConsultarAsync<Guid>($"select \"Id\" from gestao.\"Unidade\" where \"EmpresaId\" = '{id}' and \"Nome\" = 'Loja 1'");
        var loja2 = await factory.ConsultarAsync<Guid>($"select \"Id\" from gestao.\"Unidade\" where \"EmpresaId\" = '{id}' and \"Nome\" = 'Loja 2'");
        return new Identidades.EmpresaTeste(id, codigo, loja1, loja2);
    }

    /// <summary>Administrador ativo com e-mail (destinatário dos avisos de cobrança).</summary>
    public Task<Identidades.AcessoTeste> AdministradorAsync(Identidades.EmpresaTeste empresa) =>
        Planos.Identidades.AcessoAsync(empresa, Cargo.Administrador, unidades: []);

    public Task<HttpResponseMessage> PostarLicencaAsync(Guid empresaId, CenarioPlanos.PlanoTeste plano, string status,
        IReadOnlyDictionary<string, int>? limites = null) =>
        Staff.PostAsJsonAsync($"/api/v1/empresas/{empresaId}/licencas", new
        {
            produto = plano.Produto,
            plano = plano.Codigo,
            status,
            validaDe = DateTimeOffset.UtcNow.AddDays(-1),
            validaAte = (DateTimeOffset?)null,
            limites,
        }, Ct);

    /// <summary>Licença criada já Ativa (com plano pago, gera a primeira fatura).</summary>
    public async Task<Guid> LicencaAtivaAsync(Guid empresaId, CenarioPlanos.PlanoTeste plano, IReadOnlyDictionary<string, int>? limites = null)
    {
        var resposta = await PostarLicencaAsync(empresaId, plano, "Ativa", limites);
        resposta.StatusCode.Should().Be(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        using var json = await JsonAsync(resposta);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    public Task<HttpResponseMessage> AcaoLicencaAsync(Guid licencaId, string acao) =>
        Staff.PostAsync($"/api/v1/licencas/{licencaId}/{acao}", null, Ct);

    /// <summary>Um command do sistema (processo diário) num escopo próprio, como o worker faz.</summary>
    public async Task<Result<T>> ExecutarAsync<T>(ICommand<T> command)
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, Ct);
    }

    public async Task ParametroDaEmpresaAsync(string chave, Guid empresaId, int valor) =>
        (await ExecutarAsync(new DefinirValorParametroCommand(chave, empresaId, valor.ToString(System.Globalization.CultureInfo.InvariantCulture))))
            .IsSuccess.Should().BeTrue();

    public sealed record FaturaLida(Guid Id, string Situacao, DateOnly CicloInicio, DateOnly CicloFim, DateOnly Vencimento, long Total);

    public async Task<IReadOnlyList<FaturaLida>> FaturasAsync(Guid licencaId)
    {
        var linhas = await factory.LinhasAsync($"""
            select "Id", "Situacao", "CicloInicio", "CicloFim", "Vencimento", "Total" from gestao."Fatura"
            where "LicencaId" = '{licencaId}' order by "CicloInicio"
            """);
        return [.. linhas.Select(l => new FaturaLida((Guid)l[0]!, (string)l[1]!, (DateOnly)l[2]!, (DateOnly)l[3]!, (DateOnly)l[4]!, (long)l[5]!))];
    }

    public async Task<IReadOnlyList<string>> ItensAsync(Guid faturaId) =>
        [.. (await factory.LinhasAsync($"""
            select "Descricao", "Quantidade", "PrecoUnitario", "Total" from gestao."ItemFatura" where "FaturaId" = '{faturaId}' order by "Ordem"
            """)).Select(l => $"{l[0]}|{l[1]}|{l[2]}|{l[3]}")];

    public async Task<(int? Dia, DateOnly? Proximo)> CicloAsync(Guid licencaId)
    {
        var linha = (await factory.LinhasAsync($"""select "DiaVencimento", "ProximoVencimento" from gestao."Licenca" where "Id" = '{licencaId}'""")).Single();
        return ((int?)linha[0], (DateOnly?)linha[1]);
    }

    public CenarioMinhaEmpresa MinhaEmpresa { get; } = new(factory);

    /// <summary>Empresa com documento, Administrador logado no conta-web e licença Ativa paga (a primeira fatura já existe).</summary>
    public sealed record Pagante(Identidades.EmpresaTeste Empresa, Identidades.AcessoTeste Admin, HttpClient Cliente, Guid Licenca, Guid Fatura,
        long Total);

    public async Task<Pagante> PaganteAsync(long preco = 14990)
    {
        var plano = await PlanoComPrecoAsync(preco);
        var empresa = await EmpresaAsync();
        var admin = await AdministradorAsync(empresa);
        var licenca = await LicencaAtivaAsync(empresa.Id, plano);
        var fatura = (await FaturasAsync(licenca)).Single();
        return new Pagante(empresa, admin, await MinhaEmpresa.ClienteAsync(admin), licenca, fatura.Id, fatura.Total);
    }

    public static Task<HttpResponseMessage> PedirPixAsync(HttpClient cliente, Guid faturaId) =>
        cliente.PostAsync($"/api/v1/empresa/faturas/{faturaId}/pix", null, Ct);

    /// <summary>Pix pedido pelo Administrador (200 esperado); devolve o id da order no gateway falso.</summary>
    public async Task<string> PixAsync(Pagante pagante)
    {
        var resposta = await PedirPixAsync(pagante.Cliente, pagante.Fatura);
        resposta.StatusCode.Should().Be(HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        return await factory.ConsultarAsync<string>(
            $"select \"IdExterno\" from gestao.\"CobrancaGateway\" where \"FaturaId\" = '{pagante.Fatura}' and \"Situacao\" = 'Pendente'");
    }

    /// <summary>O aviso do Mercado Pago como ele manda: query <c>type</c> e <c>data.id</c>, cabeçalhos assinados e o corpo.</summary>
    public static async Task<HttpResponseMessage> AvisoAsync(HttpClient http, string idExterno, DateTimeOffset? quando = null,
        string segredo = GatewayPagamentoFalso.SegredoAvisoTeste, string tipo = "order", bool assinar = true)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/integracao/mercadopago/avisos?type={tipo}&data.id={idExterno}")
        {
            Content = JsonContent.Create(new { type = tipo, action = "order.processed", data = new { id = idExterno } }),
        };
        if (assinar)
        {
            var (assinatura, idRequisicao) = GatewayPagamentoFalso.Assinar(idExterno, quando ?? DateTimeOffset.UtcNow, segredo);
            pedido.Headers.Add("x-signature", assinatura);
            pedido.Headers.Add("x-request-id", idRequisicao);
        }

        return await http.SendAsync(pedido, Ct);
    }

    public Task<HttpResponseMessage> AvisoAsync(string idExterno, DateTimeOffset? quando = null, string segredo = GatewayPagamentoFalso.SegredoAvisoTeste,
        string tipo = "order", bool assinar = true) =>
        AvisoAsync(factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }),
            idExterno, quando, segredo, tipo, assinar);

    public Task<string> SituacaoFaturaAsync(Guid faturaId) =>
        factory.ConsultarAsync<string>($"select \"Situacao\" from gestao.\"Fatura\" where \"Id\" = '{faturaId}'");

    public Task<string> SituacaoCobrancaAsync(string idExterno) =>
        factory.ConsultarAsync<string>($"select \"Situacao\" from gestao.\"CobrancaGateway\" where \"IdExterno\" = '{idExterno}'");

    public Task<string> StatusLicencaAsync(Guid licencaId) =>
        factory.ConsultarAsync<string>($"select \"Status\" || ' ' || coalesce(\"MotivoSuspensao\", '-') from gestao.\"Licenca\" where \"Id\" = '{licencaId}'");

    public Task<int> LembretesAsync(Guid faturaId) =>
        factory.ConsultarAsync<int>($"select \"LembretesEnviados\" from gestao.\"Fatura\" where \"Id\" = '{faturaId}'");

    /// <summary>Roda uma etapa do processo diário no instante dado; devolve quantos itens ela tratou.</summary>
    public async Task<int> EtapaAsync(ICommand<Application.Gestao.Features.Cobranca.ResultadoEtapa> etapa)
    {
        var resultado = await ExecutarAsync(etapa);
        resultado.IsSuccess.Should().BeTrue(resultado.Error?.Message);
        resultado.Value!.Executou.Should().BeTrue();
        return resultado.Value.Quantidade;
    }
}
