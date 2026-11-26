using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
    Justification = "Result<T>.Success/Failure é o padrão de fábrica do Result Pattern adotado nos projetos Tarsys.",
    Scope = "type", Target = "~T:Tarsys.Backoffice.Domain.Abstractions.Result`1")]
[assembly: SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
    Justification = "Nome 'Error' é o do padrão do CRM (Result/Error); o projeto é só C#.",
    Scope = "type", Target = "~T:Tarsys.Backoffice.Domain.Abstractions.Error")]
