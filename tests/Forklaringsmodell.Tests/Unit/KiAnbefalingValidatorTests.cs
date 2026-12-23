using Forklaringsmodell.Application.Dtos;
using Forklaringsmodell.Application.Validators;
using Forklaringsmodell.Domain.Enums;

namespace Forklaringsmodell.Tests.Unit;

/// <summary>Regel 3.21: om en KI-anbefaling ble fulgt, og begrunnelse for avvik.</summary>
public class KiAnbefalingValidatorTests
{
    private readonly OpprettVurderingDtoValidator _validator = new();

    private static OpprettVurderingDto Skjonn(Guid? anbefaling, bool? fulgt, params string[] begrunnelse) => new()
    {
        RegelId = Guid.NewGuid(),
        Type = VurderingsType.Skjonn,
        Utfall = UtfallType.Oppfylt,
        Hovedhensyn = new List<TekstVariantDto> { new() { SpraakKode = "nb", Verdi = "Hensyn" } },
        AnbefalingVurderingId = anbefaling,
        AnbefalingFulgt = fulgt,
        AvvikBegrunnelse = begrunnelse.Select(b => new TekstVariantDto { SpraakKode = "nb", Verdi = b }).ToList()
    };

    [Fact]
    public async Task Fulgt_anbefaling_er_gyldig_uten_begrunnelse()
    {
        Assert.True((await _validator.ValidateAsync(Skjonn(Guid.NewGuid(), true))).IsValid);
    }

    [Fact]
    public async Task Avvik_med_begrunnelse_er_gyldig()
    {
        Assert.True((await _validator.ValidateAsync(Skjonn(Guid.NewGuid(), false, "Modellen vekter gamle avvik for tungt."))).IsValid);
    }

    [Fact]
    public async Task Avvik_uten_begrunnelse_gir_valideringsfeil()
    {
        var r = await _validator.ValidateAsync(Skjonn(Guid.NewGuid(), false));
        Assert.Contains(r.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.AvvikBegrunnelse));
    }

    [Fact]
    public async Task Begrunnelse_naar_anbefalingen_ble_fulgt_gir_valideringsfeil()
    {
        var r = await _validator.ValidateAsync(Skjonn(Guid.NewGuid(), true, "Unødvendig"));
        Assert.Contains(r.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.AvvikBegrunnelse));
    }

    [Fact]
    public async Task Anbefaling_uten_fulgt_gir_valideringsfeil()
    {
        var r = await _validator.ValidateAsync(Skjonn(Guid.NewGuid(), null));
        Assert.Contains(r.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.AnbefalingFulgt));
    }

    [Fact]
    public async Task Fulgt_uten_anbefaling_gir_valideringsfeil()
    {
        var r = await _validator.ValidateAsync(Skjonn(null, true));
        Assert.Contains(r.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.AnbefalingVurderingId));
    }

    [Theory]
    [InlineData(VurderingsType.Deterministisk)]
    [InlineData(VurderingsType.GenerativKI)]
    [InlineData(VurderingsType.StatistiskModell)]
    [InlineData(VurderingsType.Skjonn)]
    public async Task Alle_vurderingstyper_kan_ta_stilling_til_en_anbefaling(VurderingsType type)
    {
        var dto = Skjonn(Guid.NewGuid(), true);
        dto.Type = type;
        dto.ModellResultat = type == VurderingsType.StatistiskModell ? 0.5m : null;

        var r = await _validator.ValidateAsync(dto);

        Assert.DoesNotContain(r.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.Type));
        Assert.DoesNotContain(r.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.AnbefalingVurderingId));
    }

    [Fact]
    public async Task To_varianter_paa_samme_spraak_i_begrunnelsen_gir_valideringsfeil()
    {
        var r = await _validator.ValidateAsync(Skjonn(Guid.NewGuid(), false, "a", "b"));
        Assert.Contains(r.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.AvvikBegrunnelse));
    }
}
