namespace Forklaringsmodell.Application.Options;

/// <summary>
/// Eskalering av vurderinger fra statistiske modeller (regel 3.19).
///
/// En risikoskår er ikke en konfidens: en lav skår betyr ikke at modellen er usikker,
/// og konfidensterskelen (<see cref="KonfidensTerskelOptions"/>) brukes derfor aldri på
/// <c>VurderingsType.StatistiskModell</c>. I stedet kan en vurdering eskaleres automatisk
/// når modellresultatet ligger så nær terskelen at utfallet kunne ha gått begge veier.
///
/// Bindes fra appsettings-seksjonen "ModellEskalering":
/// {
///   "ModellEskalering": {
///     "Margin": 0.05,
///     "PerRegel": { "&lt;regelId-guid&gt;": 0.1 }
///   }
/// }
///
/// Regelen: hvis vurderingen har både ModellResultat og ModellTerskel, og
/// |ModellResultat − ModellTerskel| &lt; margin, settes Eskalert = true. Margin 0
/// (standard) slår automatikken av. Klienten kan alltid sette Eskalert selv.
/// </summary>
public class ModellEskaleringOptions
{
    public const string SectionName = "ModellEskalering";

    public decimal Margin { get; set; } = 0m;
    public Dictionary<string, decimal> PerRegel { get; set; } = new();

    public decimal ForRegel(Guid regelId)
    {
        return PerRegel.TryGetValue(regelId.ToString(), out var margin) ? margin : Margin;
    }

    /// <summary>Sann når resultatet ligger innenfor usikkerhetsmarginen rundt terskelen.</summary>
    public bool BorEskaleres(Guid regelId, decimal? resultat, decimal? terskel)
    {
        if (!resultat.HasValue || !terskel.HasValue)
        {
            return false;
        }

        var margin = ForRegel(regelId);
        return margin > 0m && Math.Abs(resultat.Value - terskel.Value) < margin;
    }
}
