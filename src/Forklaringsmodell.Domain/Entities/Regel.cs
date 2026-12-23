using Forklaringsmodell.Domain.Enums;

namespace Forklaringsmodell.Domain.Entities;

public class Regel
{
    public Guid RegelId { get; set; }
    public string Teknologi { get; set; } = string.Empty; // f.eks. "DMN", "Python", "LLM-prompt v3"
    public VurderingsType Type { get; set; }               // regelens konfigurerte type
    public string? CpsvRegelReferanse { get; set; }          // valgfri IRI til cpsvno:Rule i CPSV-AP-NO
    /// <summary>
    /// Valgfri URI til selve regelartefaktet (regel 3.16). Kan være en fri adresse (regelrepo,
    /// versjonskontroll) eller identifikatoren til et regelsett beskrevet med CPRMV
    /// (Core Public Rule Management Vocabulary), som også gir versjon, metode og
    /// avledning fra lovteksten. Feltet tolkes og valideres ikke.
    /// </summary>
    public string? RegeldefinisjonReferanse { get; set; }

    /// <summary>
    /// Skrivebeskyttet fordi denne raden allerede er referert av minst én Vurdering (regel 3.4).
    /// Beregnet felt, ikke lagret i databasen.
    /// </summary>
    public bool ErLaast { get; set; }

    public ICollection<RegelRettskilde> RegelRettskilde { get; set; } = new List<RegelRettskilde>();
    public ICollection<Vurdering> Vurderinger { get; set; } = new List<Vurdering>();
}
