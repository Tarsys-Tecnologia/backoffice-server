namespace Tarsys.Backoffice.IntegrationTests.Infra;

/// <summary>Relógio que o teste adianta (spec 003, fase 7: ocioso e máximo). Sem pacote: só o <see cref="TimeProvider"/> do .NET.</summary>
public sealed class RelogioDeTeste : TimeProvider
{
    private TimeSpan _adiantado = TimeSpan.Zero;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + _adiantado;

    public void Adiantar(TimeSpan tempo) => _adiantado += tempo;
}
