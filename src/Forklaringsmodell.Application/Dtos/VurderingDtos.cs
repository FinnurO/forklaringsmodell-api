using Forklaringsmodell.Domain.Enums;

namespace Forklaringsmodell.Application.Dtos;

public class VurderingDto
{
    public Guid VurderingId { get; set; }
    public Guid SakId { get; set; }
    public Guid RegelId { get; set; }
    public VurderingsType Type { get; set; }
    public UtfallType Utfall { get; set; }
    public string? Beregningsspor { get; set; }
    public decimal? Konfidens { get; set; }
    public bool Eskalert { get; set; }

    /// <summary>Resultatet fra en statistisk modell (regel 3.19). Kun for Type == StatistiskModell.</summary>
    public decimal? ModellResultat { get; set; }

    /// <summary>Terskelen modellresultatet ble sammenlignet med (regel 3.19). Valgfri.</summary>
    public decimal? ModellTerskel { get; set; }

    /// <summary>Metoden som ga bidragene i <c>FaktumBidrag</c>, for eksempel «SHAP» (regel 3.20).</summary>
    public string? Forklaringsmetode { get; set; }

    /// <summary>Bidrag per faktum (regel 3.20). Hvert FaktumId må også stå i FaktumIder.</summary>
    public List<FaktumBidragDto> FaktumBidrag { get; set; } = new();

    /// <summary>KI- eller modellvurderingen i samme sak denne vurderingen tok stilling til (regel 3.21). Alle vurderingstyper.</summary>
    public Guid? AnbefalingVurderingId { get; set; }

    /// <summary>Om anbefalingen ble fulgt (regel 3.21). Obligatorisk når AnbefalingVurderingId er satt.</summary>
    public bool? AnbefalingFulgt { get; set; }

    /// <summary>Begrunnelse for avviket, obligatorisk når AnbefalingFulgt == false (regel 3.21).</summary>
    public List<TekstVariantDto> AvvikBegrunnelse { get; set; } = new();
    public List<TekstVariantDto> Hovedhensyn { get; set; } = new();
    public List<TekstVariantDto> ForkastedeUtfall { get; set; } = new();
    public Guid? VilkarId { get; set; }
    public Guid? ForelderVurderingId { get; set; }
    public bool ErLaast { get; set; }
    public List<Guid> FaktumIder { get; set; } = new();
    public List<Guid> RettskildeIder { get; set; } = new();
    public List<Guid> RefererteVurderingIder { get; set; } = new();

    /// <summary>Innkommende: vurderinger i samme sak som har denne som ForelderVurderingId. Beregnet, ikke en del av opprettelsen.</summary>
    public List<Guid> DelvurderingIder { get; set; } = new();
}

public class OpprettVurderingDto
{
    public Guid RegelId { get; set; }
    public VurderingsType Type { get; set; }

    /// <summary>
    /// Nullable for at FluentValidation faktisk kan håndheve at feltet er obligatorisk
    /// (regel 3.14) — se tilsvarende kommentar på OpprettSakDto.UtlosendeHendelse.
    /// </summary>
    public UtfallType? Utfall { get; set; }
    public string? Beregningsspor { get; set; }
    public decimal? Konfidens { get; set; }
    public bool Eskalert { get; set; }

    /// <summary>Resultatet fra en statistisk modell (regel 3.19). Kun for Type == StatistiskModell.</summary>
    public decimal? ModellResultat { get; set; }

    /// <summary>Terskelen modellresultatet ble sammenlignet med (regel 3.19). Valgfri.</summary>
    public decimal? ModellTerskel { get; set; }

    /// <summary>Metoden som ga bidragene i <c>FaktumBidrag</c>, for eksempel «SHAP» (regel 3.20).</summary>
    public string? Forklaringsmetode { get; set; }

    /// <summary>Bidrag per faktum (regel 3.20). Hvert FaktumId må også stå i FaktumIder.</summary>
    public List<FaktumBidragDto> FaktumBidrag { get; set; } = new();

    /// <summary>KI- eller modellvurderingen i samme sak denne vurderingen tok stilling til (regel 3.21). Alle vurderingstyper.</summary>
    public Guid? AnbefalingVurderingId { get; set; }

    /// <summary>Om anbefalingen ble fulgt (regel 3.21). Obligatorisk når AnbefalingVurderingId er satt.</summary>
    public bool? AnbefalingFulgt { get; set; }

    /// <summary>Begrunnelse for avviket, obligatorisk når AnbefalingFulgt == false (regel 3.21).</summary>
    public List<TekstVariantDto> AvvikBegrunnelse { get; set; } = new();
    public List<TekstVariantDto> Hovedhensyn { get; set; } = new();
    public List<TekstVariantDto> ForkastedeUtfall { get; set; } = new();
    public Guid? VilkarId { get; set; }
    public Guid? ForelderVurderingId { get; set; }
    public List<Guid> FaktumIder { get; set; } = new();
    public List<Guid> RettskildeIder { get; set; } = new();
    public List<Guid> RefererteVurderingIder { get; set; } = new();
}

/// <summary>Hvor mye ett faktum bidro til resultatet i en vurdering (regel 3.20). Fortegnet viser retningen.</summary>
public class FaktumBidragDto
{
    public Guid FaktumId { get; set; }
    public decimal Bidrag { get; set; }
}
