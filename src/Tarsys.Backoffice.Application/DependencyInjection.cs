using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Tarsys.Backoffice.Application.Abstractions;
using Tarsys.Backoffice.Application.Behaviors;
using Tarsys.Backoffice.Application.Dispatching;

namespace Tarsys.Backoffice.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registra o dispatcher, os comportamentos (na ordem Log → Validacao → Transacao), os handlers e os validadores
    /// deste assembly e dos assemblies extras (ex.: o projeto de testes com o command de exemplo).
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services, params Assembly[] assembliesExtras)
    {
        ArgumentNullException.ThrowIfNull(assembliesExtras);
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddScoped<Gestao.Produtos.AvisosProdutos>();
        services.AddScoped<Gestao.Cobranca.Faturamento>();
        services.AddScoped<Identidade.IConvites, Identidade.Convites>();
        services.AddScoped<Identidade.Features.Acessos.ResolvedorAtor>();
        services.AddScoped<Identidade.Features.Acessos.VagasDeUsuario>();

        services.AddScoped(typeof(IComportamento<,>), typeof(LogComportamento<,>));
        services.AddScoped(typeof(IComportamento<,>), typeof(ValidacaoComportamento<,>));
        services.AddScoped(typeof(IComportamento<,>), typeof(TransacaoComportamento<,>));

        Assembly[] assemblies = [typeof(DependencyInjection).Assembly, .. assembliesExtras];
        foreach (var assembly in assemblies.Distinct())
        {
            RegistrarHandlers(services, assembly);
            services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Scoped, includeInternalTypes: true);
        }

        return services;
    }

    private static void RegistrarHandlers(IServiceCollection services, Assembly assembly)
    {
        var tipos = assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false });
        foreach (var tipo in tipos)
        {
            foreach (var contrato in tipo.GetInterfaces().Where(i => i.IsGenericType &&
                         (i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>) ||
                          i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>))))
            {
                services.AddScoped(contrato, tipo);
            }
        }
    }
}
