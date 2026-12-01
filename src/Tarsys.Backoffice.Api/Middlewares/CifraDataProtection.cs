using Microsoft.AspNetCore.DataProtection;
using Tarsys.Backoffice.Infrastructure.Email;

namespace Tarsys.Backoffice.Api.Middlewares;

/// <summary>Cifra dos e-mails da fila com ASP.NET Core Data Protection, propósito <c>Tarsys.Backoffice.Email.v1</c> (research R8).</summary>
public sealed class CifraDataProtection(IDataProtectionProvider provedor) : ICifra
{
    private readonly IDataProtector _protetor = provedor.CreateProtector("Tarsys.Backoffice.Email.v1");

    public string Proteger(string texto) => _protetor.Protect(texto);

    public string Desproteger(string textoCifrado) => _protetor.Unprotect(textoCifrado);
}
