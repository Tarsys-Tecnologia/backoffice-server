using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Contratos;
using Tarsys.Backoffice.Application.Gestao.Empresas;
using Tarsys.Backoffice.Application.Gestao.Features.Consultas;
using Tarsys.Backoffice.Application.Gestao.Licencas;
using Tarsys.Backoffice.Application.Gestao.Parametros;
using Tarsys.Backoffice.Application.Identidade;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Infrastructure.Email;
using Tarsys.Backoffice.Infrastructure.Observabilidade;
using Tarsys.Backoffice.Infrastructure.Outbox;
using Tarsys.Backoffice.Infrastructure.Parametros;
using Tarsys.Backoffice.Infrastructure.Persistence;
using Tarsys.Backoffice.Infrastructure.Persistence.Conexao;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao;
using Tarsys.Backoffice.Infrastructure.Persistence.Gestao.Configurations;
using Tarsys.Backoffice.Infrastructure.Persistence.Identidade;
using Tarsys.Backoffice.Infrastructure.Persistence.Identidade.Configurations;
using Tarsys.Backoffice.Infrastructure.Persistence.Interceptors;
using Tarsys.Backoffice.Infrastructure.Seguranca;

namespace Tarsys.Backoffice.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra banco (três contextos numa conexão por request), unidade de trabalho e observabilidade.</summary>
    public static IServiceCollection AddInfraestrutura(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddScoped<ConexaoBanco>();
        services.AddSingleton<TraducaoUnicidade>();
        services.AddSingleton(new TraducaoUnicidade.Registro(EmpresaConfiguration.IndiceCodigo,
            new Error(Error.Codigos.CodigoEmpresaDuplicado, "Já existe uma empresa com este código.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(UnidadeConfiguration.IndiceNome,
            new Error(Error.Codigos.Conflito, "Já existe uma unidade com este nome nesta empresa.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(AcessoConfiguration.IndiceUsuario,
            new Error(Error.Codigos.UsuarioDuplicado, "Já existe um acesso com este usuário na empresa.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(LicencaConfiguration.IndiceVigente,
            new Error(Error.Codigos.Conflito, "Já existe uma licença não cancelada deste produto para a empresa.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(PlanoConfiguration.IndiceCodigo,
            new Error(Error.Codigos.Conflito, "Já existe um plano com este código no produto.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(ProdutoTarsysConfiguration.IndiceCodigo,
            new Error(Error.Codigos.Conflito, "Já existe um produto com este código.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(ProdutoTarsysConfiguration.IndicePrefixo,
            new Error(Error.Codigos.Conflito, "Já existe um produto com este prefixo de módulo.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(ModuloConfiguration.IndiceCodigo,
            new Error(Error.Codigos.Conflito, "Já existe um módulo com este código.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(ModuloConfiguration.IndiceOrdem,
            new Error(Error.Codigos.Conflito, "Já existe um módulo com esta ordem no produto.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(ParametroDefinicaoConfiguration.IndiceChave,
            new Error(Error.Codigos.Conflito, "Já existe um parâmetro com esta chave.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(ParametroValorConfiguration.IndiceEscopo,
            new Error(Error.Codigos.Conflito, "O valor deste parâmetro mudou ao mesmo tempo por outro pedido; tente de novo.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(ExcecaoModuloRepositorio.IndiceEmpresaModulo,
            new Error(Error.Codigos.Conflito, "A exceção deste módulo mudou ao mesmo tempo por outro pedido; tente de novo.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(FaturaConfiguration.IndiceCiclo,
            new Error(Error.Codigos.Conflito, "A fatura deste ciclo já existe.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(PagamentoFaturaConfiguration.IndiceExterno,
            new Error(Error.Codigos.Conflito, "Este pagamento já foi registrado.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(CobrancaGatewayConfiguration.IndiceExterno,
            new Error(Error.Codigos.Conflito, "Esta cobrança já foi registrada.")));
        services.AddSingleton(new TraducaoUnicidade.Registro(PrecoExtraConfiguration.IndiceItem,
            new Error(Error.Codigos.Conflito, "Os preços de extras mudaram ao mesmo tempo por outro pedido; tente de novo.")));
        services.AddScoped<UnidadeDeTrabalho>();
        services.AddScoped<IUnidadeDeTrabalho>(sp => sp.GetRequiredService<UnidadeDeTrabalho>());

        AdicionarContexto<GestaoDbContext>(services, Esquemas.Gestao);
        AdicionarContexto<IdentidadeDbContext>(services, Esquemas.Identidade);
        AdicionarContexto<ComumDbContext>(services, Esquemas.Comum);
        services.AddScoped<ContextoDeModulo>(sp => sp.GetRequiredService<GestaoDbContext>());
        services.AddScoped<ContextoDeModulo>(sp => sp.GetRequiredService<IdentidadeDbContext>());

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IRegistroCasoDeUso, RegistroCasoDeUso>();
        services.TryAddScoped<IUsuarioAtual, UsuarioSistema>();
        services.TryAddScoped<ICorrelacao, CorrelacaoDeJob>();
        services.AddScoped<AuditoriaInterceptor>();

        services.AddScoped<IParametros, Parametros.Parametros>();
        services.AddScoped<IParametroRepositorio, ParametroRepositorio>();
        services.AddScoped<IEmpresaRepositorio, EmpresaRepositorio>();
        services.AddScoped<ILicencaRepositorio, LicencaRepositorio>();
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Planos.IPlanoRepositorio, PlanoRepositorio>();
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Features.Planos.IConsultasPlanos, ConsultasPlanos>();
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Produtos.IProdutoRepositorio, ProdutoRepositorio>();
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Features.Cobranca.IConsultasCobranca, ConsultasCobranca>();
        services.AddScoped<IConsultasGestao, ConsultasGestao>();
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Features.Parametros.IConsultasParametros, ConsultasParametros>();
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Features.Modulos.IExcecaoModuloRepositorio, ExcecaoModuloRepositorio>();
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Features.Configuracao.IConsultaConfiguracao, ConsultaConfiguracao>();
        services.AddScoped<Tarsys.Backoffice.Application.Contratos.ICatalogoProdutos, CatalogoProdutos>();
        services.AddScoped<IGestaoConsulta, GestaoConsulta>();
        // Cobrança (spec 008).
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Cobranca.ICobrancaRepositorio, CobrancaRepositorio>();
        services.AddScoped<Tarsys.Backoffice.Application.Contratos.IContatosDaEmpresa, Persistence.Identidade.ContatosDaEmpresa>();
        services.AddScoped<ITravaLimites, TravaLimites>();
        services.AddScoped<IAcessoRepositorio, AcessoRepositorio>();
        services.AddScoped<ISessaoRepositorio, SessaoRepositorio>();
        services.AddScoped<ISessaoSuporteRepositorio, SessaoSuporteRepositorio>();
        services.AddScoped<IRevogacaoSessoes, RevogacaoSessoes>();
        services.AddScoped<Application.Identidade.Features.Integracao.ICredenciaisIntegracaoRepositorio, CredenciaisIntegracaoRepositorio>();
        services.AddScoped<Application.Identidade.Features.Integracao.IClientesIntegracao, ClientesIntegracaoOidc>();
        services.AddScoped<ISessoesDaEmpresa, SessoesDaEmpresa>();
        services.AddScoped<Tarsys.Backoffice.Application.Gestao.Produtos.IProdutosDaEmpresa, ProdutosDaEmpresa>();
        services.AddScoped<IAuditoria, Persistence.Comum.Auditoria>();
        services.AddScoped<Tarsys.Backoffice.Application.Identidade.Features.Acessos.IConsultasAcessos, ConsultasAcessos>();
        services.AddScoped<Tarsys.Backoffice.Application.Identidade.Features.Suporte.IConsultasSuporte, ConsultasSuporte>();

        services.AddScoped<EnvioEmailSmtp>();
        services.AddScoped<IEnvioEmail>(sp => sp.GetRequiredService<EnvioEmailSmtp>());
        services.AddScoped<IFilaEmail, FilaEmail>();
        services.AddScoped<EntregadorEmail>();

        services.AddScoped<IOutbox, OutboxWriter>();
        services.AddScoped<Application.Outbox.IOutboxAdministracao, OutboxAdministracao>();
        services.AddScoped<Application.Comum.Auditoria.IConsultasAuditoria, Persistence.Comum.ConsultasAuditoria>();
        services.AddScoped<ProcessadorOutbox>();
        services.AddScoped<LimpezaOutbox>();
        services.AddSingleton<MetricasOutbox>();
        return services;
    }

    /// <summary>Registra um contexto na conexão compartilhada do request (também usado pelos testes).</summary>
    public static void AdicionarContexto<TContexto>(this IServiceCollection services, string esquema)
        where TContexto : DbContext =>
        services.AddDbContext<TContexto>((sp, options) =>
        {
            options.UseNpgsql(sp.GetRequiredService<ConexaoBanco>().Conexao,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", esquema));
            if (typeof(ContextoDeModulo).IsAssignableFrom(typeof(TContexto)))
            {
                options.AddInterceptors(sp.GetRequiredService<AuditoriaInterceptor>());
            }
        });
}
