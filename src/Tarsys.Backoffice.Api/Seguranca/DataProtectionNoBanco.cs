using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Tarsys.Backoffice.Api.Seguranca;

/// <summary>
/// Chaves do Data Protection na tabela <c>comum."ChaveDataProtection"</c> (research R12 da spec 003): sobrevivem a deploy
/// (o disco do Render é efêmero) e valem para todas as instâncias. Sem pacote: SQL direto pelo Npgsql.
/// </summary>
public sealed class RepositorioChavesNoBanco(string connectionString) : IXmlRepository
{
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var conexao = new NpgsqlConnection(connectionString);
        conexao.Open();
        using var comando = new NpgsqlCommand("select \"Xml\" from comum.\"ChaveDataProtection\" order by \"Id\"", conexao);
        using var leitor = comando.ExecuteReader();
        var elementos = new List<XElement>();
        while (leitor.Read())
        {
            elementos.Add(XElement.Parse(leitor.GetString(0)));
        }

        return elementos;
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        ArgumentNullException.ThrowIfNull(element);
        using var conexao = new NpgsqlConnection(connectionString);
        conexao.Open();
        using var comando = new NpgsqlCommand(
            "insert into comum.\"ChaveDataProtection\" (\"NomeAmigavel\", \"Xml\") values (@nome, @xml)", conexao);
        comando.Parameters.AddWithValue("nome", (object?)friendlyName ?? DBNull.Value);
        comando.Parameters.AddWithValue("xml", element.ToString(SaveOptions.DisableFormatting));
        comando.ExecuteNonQuery();
    }
}

public static class DataProtectionNoBanco
{
    /// <summary>Chaves no banco; em Staging e Production cifradas pelo certificado <c>DataProtection:Certificado</c>.</summary>
    public static IServiceCollection AddDataProtectionNoBanco(this IServiceCollection services, IConfiguration configuracao,
        IHostEnvironment ambiente, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var dp = services.AddDataProtection().SetApplicationName("tarsys-backoffice");
        services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(_ =>
            new ConfigureOptions<KeyManagementOptions>(o => o.XmlRepository = new RepositorioChavesNoBanco(connectionString)));

        var certificado = Certificados.Um(configuracao.GetSection("DataProtection:Certificado"));
        if (certificado is not null)
        {
            dp.ProtectKeysWithCertificate(certificado).UnprotectKeysWithAnyCertificate(certificado);
        }
        else if (Certificados.ExigeCertificados(ambiente))
        {
            throw new InvalidOperationException("Defina DataProtection:Certificado (PFX em base64 e senha) em Staging e Production.");
        }

        return services;
    }
}
