using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage("Design", "CA1050:Declare types in namespaces",
    Justification = "Program fica no namespace global (top-level statements); é partial só para a WebApplicationFactory.",
    Scope = "type", Target = "~T:Program")]
