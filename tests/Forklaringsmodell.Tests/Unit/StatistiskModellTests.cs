using Forklaringsmodell.Application.Dtos;
using Forklaringsmodell.Application.Exceptions;
using Forklaringsmodell.Application.Options;
using Forklaringsmodell.Application.Services;
using Forklaringsmodell.Application.Validators;
using Forklaringsmodell.Domain.Entities;
using Forklaringsmodell.Domain.Enums;
using Forklaringsmodell.Infrastructure.Repositories;
using Microsoft.Extensions.Options;

namespace Forklaringsmodell.Tests.Unit;

/// <summary>
/// Regel 3.19: statistiske modeller har en egen vurderingstype. Resultatet registreres i
/// ModellResultat, ikke i Konfidens, og eskalering skjer bare nær terskelen.
/// </summary>
public class StatistiskModellTests : IDisposable
{
    private readonly OpprettVurderingDtoValidator _validator = new();
    private readonly TestDbContext _testDb;
    private readonly Sak _sak;
    private readonly Regel _regel;
    private readonly ForklaringsmodellRepository _repository;

    public StatistiskModellTests()
    {
        _testDb = TestDbContextFactory.Create();
        var db = _testDb.Context;
        _sak = new Sak { SakId = Guid.NewGuid(), Tittel = "Test", Status = SakStatus.UnderBehandling, Opprettet = DateTimeOffset.UtcNow, SistEndret = DateTimeOffset.UtcNow };
        _regel = new Regel { RegelId = Guid.NewGuid(), Teknologi = "Risikomodell v2 (gradient boosting)", Type = VurderingsType.StatistiskModell };
        db.Saker.Add(_sak);
        db.Regler.Add(_regel);
        db.SaveChanges();
        _repository = new ForklaringsmodellRepository(db);
    }

    public void Dispose() => _testDb.Dispose();

    private VurderingService Service(decimal margin = 0m, decimal konfidensterskel = 0.7m) =>
        new(_repository, _validator,
            Options.Create(new KonfidensTerskelOptions { Default = konfidensterskel }),
            Options.Create(new ModellEskaleringOptions { Margin = margin }));

    private OpprettVurderingDto Modell(decimal? resultat, decimal? terskel = null) => new()
    {
        RegelId = _regel.RegelId,
        Type = VurderingsType.StatistiskModell,
        Utfall = UtfallType.IkkeOppfylt,
        ModellResultat = resultat,
        ModellTerskel = terskel
    };

    [Fact]
    public async Task Statistisk_modell_uten_modellresultat_gir_valideringsfeil()
    {
        var result = await _validator.ValidateAsync(Modell(null));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.ModellResultat));
    }

    [Fact]
    public async Task Statistisk_modell_med_konfidens_gir_valideringsfeil()
    {
        var dto = Modell(0.83m);
        dto.Konfidens = 0.83m;

        var result = await _validator.ValidateAsync(dto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.Konfidens));
    }

    [Theory]
    [InlineData(VurderingsType.Deterministisk)]
    [InlineData(VurderingsType.GenerativKI)]
    [InlineData(VurderingsType.Skjonn)]
    public async Task Modellresultat_og_terskel_er_bare_tillatt_for_statistisk_modell(VurderingsType type)
    {
        var dto = new OpprettVurderingDto
        {
            RegelId = Guid.NewGuid(),
            Type = type,
            Utfall = UtfallType.Oppfylt,
            Hovedhensyn = new List<TekstVariantDto> { new() { SpraakKode = "nb", Verdi = "Hensyn" } },
            ModellResultat = 0.4m,
            ModellTerskel = 0.7m
        };

        var result = await _validator.ValidateAsync(dto);

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.ModellResultat));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.ModellTerskel));
    }

    [Fact]
    public async Task Modellresultat_kan_ligge_utenfor_null_til_en()
    {
        var result = await _validator.ValidateAsync(Modell(412.5m, 400m));

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task Lav_risikoskaar_eskaleres_ikke_selv_under_konfidensterskelen()
    {
        // Kjernen i hullet artikkelen beskriver: 0,12 er lavt, men ikke usikkert.
        var vurdering = await Service(margin: 0.05m).OpprettAsync(_sak.SakId, Modell(0.12m, 0.70m));

        Assert.False(vurdering.Eskalert);
        Assert.Equal(0.12m, vurdering.ModellResultat);
        Assert.Null(vurdering.Konfidens);
    }

    [Fact]
    public async Task Resultat_naer_terskelen_eskaleres_automatisk()
    {
        var vurdering = await Service(margin: 0.05m).OpprettAsync(_sak.SakId, Modell(0.72m, 0.70m));

        Assert.True(vurdering.Eskalert);
    }

    [Fact]
    public async Task Resultat_utenfor_marginen_eskaleres_ikke()
    {
        var vurdering = await Service(margin: 0.05m).OpprettAsync(_sak.SakId, Modell(0.83m, 0.70m));

        Assert.False(vurdering.Eskalert);
        Assert.Equal(0.70m, vurdering.ModellTerskel);
    }

    [Fact]
    public async Task Margin_null_slaar_av_automatisk_eskalering()
    {
        var vurdering = await Service(margin: 0m).OpprettAsync(_sak.SakId, Modell(0.70m, 0.70m));

        Assert.False(vurdering.Eskalert);
    }

    [Fact]
    public async Task Uten_terskel_eskaleres_ikke_automatisk_men_klienten_kan_eskalere_selv()
    {
        var utenTerskel = await Service(margin: 0.05m).OpprettAsync(_sak.SakId, Modell(0.70m));
        var dto = Modell(0.70m);
        dto.Eskalert = true;
        var klientEskalert = await Service(margin: 0.05m).OpprettAsync(_sak.SakId, dto);

        Assert.False(utenTerskel.Eskalert);
        Assert.True(klientEskalert.Eskalert);
    }

    [Fact]
    public void Margin_per_regel_overstyrer_standard()
    {
        var options = new ModellEskaleringOptions { Margin = 0m, PerRegel = { [_regel.RegelId.ToString()] = 0.1m } };

        Assert.True(options.BorEskaleres(_regel.RegelId, 0.75m, 0.70m));
        Assert.False(options.BorEskaleres(Guid.NewGuid(), 0.75m, 0.70m));
    }

    [Fact]
    public async Task Ukjent_sak_gir_notfound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Service().OpprettAsync(Guid.NewGuid(), Modell(0.5m)));
    }
}
