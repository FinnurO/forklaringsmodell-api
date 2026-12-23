using Forklaringsmodell.Application.Dtos;
using Forklaringsmodell.Domain.Enums;
using FluentValidation;

namespace Forklaringsmodell.Application.Validators;

/// <summary>
/// Håndhever regel 3.2 (skjønn må alltid forklares: Hovedhensyn er obligatorisk når
/// Type == Skjonn), regel 3.3 (Konfidens skal være mellom 0 og 1, og kun satt når
/// Type == GenerativKI) og regel 3.19 (statistiske modeller har sitt resultat i
/// ModellResultat, ikke i Konfidens).
/// </summary>
public class OpprettVurderingDtoValidator : AbstractValidator<OpprettVurderingDto>
{
    public OpprettVurderingDtoValidator()
    {
        RuleFor(x => x.RegelId).NotEmpty();

        // Regel 3.14: en Vurdering-rad skal opprettes selv når vilkåret ikke faktisk ble
        // vurdert, og Utfall skiller reell manglende vurdering fra reelle konklusjoner —
        // feltet er derfor obligatorisk, ikke bare et nullable "hvis du vil".
        RuleFor(x => x.Utfall)
            .NotNull()
            .WithMessage("Utfall er obligatorisk.");

        RuleFor(x => x.Hovedhensyn)
            .NotEmpty()
            .WithMessage("Hovedhensyn er obligatorisk når Vurdering.Type == Skjonn.")
            .When(x => x.Type == VurderingsType.Skjonn);

        // Regel 3.17: flerspråklig tekst — ingen duplikate språkkoder, og hver variant må
        // ha både språkkode og verdi utfylt.
        RuleFor(x => x.Hovedhensyn)
            .Must(TekstVariantDtoValidator.IngenDuplikateSpraakkoder)
            .WithMessage("Hovedhensyn kan ikke ha flere varianter for samme språk.");
        RuleForEach(x => x.Hovedhensyn).SetValidator(new TekstVariantDtoValidator());

        RuleFor(x => x.ForkastedeUtfall)
            .Must(TekstVariantDtoValidator.IngenDuplikateSpraakkoder)
            .WithMessage("ForkastedeUtfall kan ikke ha flere varianter for samme språk.");
        RuleForEach(x => x.ForkastedeUtfall).SetValidator(new TekstVariantDtoValidator());

        RuleFor(x => x.Konfidens)
            .InclusiveBetween(0m, 1m)
            .WithMessage("Konfidens skal være mellom 0 og 1.")
            .When(x => x.Konfidens.HasValue);

        RuleFor(x => x.Konfidens)
            .Null()
            .WithMessage("Konfidens bør kun være satt når Type == GenerativKI.")
            .When(x => x.Type != VurderingsType.GenerativKI);

        // Regel 3.19: en statistisk modell skal ha resultatet sitt registrert, og bare den
        // typen kan ha modellresultat og modellterskel. En risikoskår er ikke en konfidens.
        RuleFor(x => x.ModellResultat)
            .NotNull()
            .WithMessage("ModellResultat er obligatorisk når Type == StatistiskModell.")
            .When(x => x.Type == VurderingsType.StatistiskModell);

        RuleFor(x => x.ModellResultat)
            .Null()
            .WithMessage("ModellResultat kan bare være satt når Type == StatistiskModell.")
            .When(x => x.Type != VurderingsType.StatistiskModell);

        RuleFor(x => x.ModellTerskel)
            .Null()
            .WithMessage("ModellTerskel kan bare være satt når Type == StatistiskModell.")
            .When(x => x.Type != VurderingsType.StatistiskModell);

        // Regel 3.20: bidrag per faktum er valgfritt, men skal gjelde faktum vurderingen
        // faktisk bygger på, og skal alltid si hvilken metode som ga det.
        RuleFor(x => x.FaktumBidrag)
            .Must(b => b.Select(x => x.FaktumId).Distinct().Count() == b.Count)
            .WithMessage("FaktumBidrag kan ha høyst ett bidrag per faktum.");

        RuleFor(x => x)
            .Must(x => x.FaktumBidrag.All(b => x.FaktumIder.Contains(b.FaktumId)))
            .OverridePropertyName(nameof(OpprettVurderingDto.FaktumBidrag))
            .WithMessage("Hvert faktum i FaktumBidrag må også stå i FaktumIder.");

        RuleFor(x => x.Forklaringsmetode)
            .NotEmpty()
            .WithMessage("Forklaringsmetode er obligatorisk når FaktumBidrag er fylt ut.")
            .When(x => x.FaktumBidrag.Count > 0);

        RuleFor(x => x.Forklaringsmetode)
            .Empty()
            .WithMessage("Forklaringsmetode kan bare være satt når FaktumBidrag er fylt ut.")
            .When(x => x.FaktumBidrag.Count == 0);

        RuleFor(x => x.Forklaringsmetode).MaximumLength(200);

        // Regel 3.21: når et menneske tar stilling til en KI-/modellanbefaling, skal det
        // registreres om den ble fulgt, og et avvik skal begrunnes. Selve pekeren (samme
        // sak, riktig type) kontrolleres i VurderingService, som har databasen.
        RuleFor(x => x.AnbefalingFulgt)
            .NotNull()
            .WithMessage("AnbefalingFulgt er obligatorisk når AnbefalingVurderingId er satt.")
            .When(x => x.AnbefalingVurderingId.HasValue);

        RuleFor(x => x.AnbefalingVurderingId)
            .NotNull()
            .WithMessage("AnbefalingVurderingId er obligatorisk når AnbefalingFulgt er satt.")
            .When(x => x.AnbefalingFulgt.HasValue);

        RuleFor(x => x.Type)
            .Equal(VurderingsType.Skjonn)
            .WithMessage("Bare en skjønnsvurdering (Type == Skjonn) kan ta stilling til en KI-anbefaling.")
            .When(x => x.AnbefalingVurderingId.HasValue);

        RuleFor(x => x.AvvikBegrunnelse)
            .NotEmpty()
            .WithMessage("AvvikBegrunnelse er obligatorisk når AnbefalingFulgt == false.")
            .When(x => x.AnbefalingFulgt == false);

        RuleFor(x => x.AvvikBegrunnelse)
            .Empty()
            .WithMessage("AvvikBegrunnelse kan bare fylles ut når AnbefalingFulgt == false.")
            .When(x => x.AnbefalingFulgt != false);

        RuleFor(x => x.AvvikBegrunnelse)
            .Must(TekstVariantDtoValidator.IngenDuplikateSpraakkoder)
            .WithMessage("AvvikBegrunnelse kan ikke ha flere varianter for samme språk.");
        RuleForEach(x => x.AvvikBegrunnelse).SetValidator(new TekstVariantDtoValidator());
    }
}
