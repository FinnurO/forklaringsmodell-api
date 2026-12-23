using Forklaringsmodell.Application.Dtos;
using Forklaringsmodell.Application.Options;
using Forklaringsmodell.Application.Services;
using Forklaringsmodell.Application.Validators;
using Forklaringsmodell.Domain.Entities;
using Forklaringsmodell.Domain.Enums;
using Forklaringsmodell.Infrastructure.Repositories;
using Microsoft.Extensions.Options;

namespace Forklaringsmodell.Tests.Unit;

/// <summary>Regel 3.20: valgfritt bidrag per faktum, alltid med forklaringsmetoden som ga det.</summary>
public class FaktumBidragTests : IDisposable
{
    private readonly OpprettVurderingDtoValidator _validator = new();
    private readonly TestDbContext _testDb;
    private readonly VurderingService _service;
    private readonly Sak _sak;
    private readonly Regel _regel;
    private readonly Faktum _f1;
    private readonly Faktum _f2;

    public FaktumBidragTests()
    {
        _testDb = TestDbContextFactory.Create();
        var db = _testDb.Context;
        _sak = new Sak { SakId = Guid.NewGuid(), Tittel = "Test", Status = SakStatus.UnderBehandling, Opprettet = DateTimeOffset.UtcNow, SistEndret = DateTimeOffset.UtcNow };
        var rettskilde = new Rettskilde { RettskildeId = Guid.NewGuid(), Type = RettskildeType.Lov, Henvisning = "Test" };
        var kilde = new Kilde { KildeId = Guid.NewGuid(), Navn = "Register", Type = KildeType.AutoritativtRegister, Autoritativ = true };
        kilde.KildeRettskilde.Add(new KildeRettskilde { KildeId = kilde.KildeId, RettskildeId = rettskilde.RettskildeId });
        _regel = new Regel { RegelId = Guid.NewGuid(), Teknologi = "Risikomodell", Type = VurderingsType.StatistiskModell };
        _f1 = new Faktum { FaktumId = Guid.NewGuid(), SakId = _sak.SakId, KildeId = kilde.KildeId, Verdi = "Tre avvik ved tilsyn siste fem år", InnhentetTidspunkt = DateTimeOffset.UtcNow };
        _f2 = new Faktum { FaktumId = Guid.NewGuid(), SakId = _sak.SakId, KildeId = kilde.KildeId, Verdi = "Foretaket er 14 måneder gammelt", InnhentetTidspunkt = DateTimeOffset.UtcNow };
        db.Saker.Add(_sak);
        db.Rettskilder.Add(rettskilde);
        db.Kilder.Add(kilde);
        db.Regler.Add(_regel);
        db.Faktum.AddRange(_f1, _f2);
        db.SaveChanges();
        _service = new VurderingService(new ForklaringsmodellRepository(db), _validator,
            Options.Create(new KonfidensTerskelOptions()), Options.Create(new ModellEskaleringOptions()));
    }

    public void Dispose() => _testDb.Dispose();

    private OpprettVurderingDto Dto(string? metode, params (Guid id, decimal bidrag)[] bidrag) => new()
    {
        RegelId = _regel.RegelId,
        Type = VurderingsType.StatistiskModell,
        Utfall = UtfallType.IkkeOppfylt,
        ModellResultat = 0.83m,
        FaktumIder = new List<Guid> { _f1.FaktumId, _f2.FaktumId },
        Forklaringsmetode = metode,
        FaktumBidrag = bidrag.Select(b => new FaktumBidragDto { FaktumId = b.id, Bidrag = b.bidrag }).ToList()
    };

    [Fact]
    public async Task Bidrag_lagres_paa_koblingen_og_mappes_tilbake()
    {
        var v = await _service.OpprettAsync(_sak.SakId, Dto("SHAP (TreeExplainer)", (_f1.FaktumId, 0.31m), (_f2.FaktumId, -0.04m)));

        Assert.Equal("SHAP (TreeExplainer)", v.Forklaringsmetode);
        Assert.Equal(2, v.FaktumBidrag.Count);
        Assert.Equal(0.31m, v.FaktumBidrag.Single(b => b.FaktumId == _f1.FaktumId).Bidrag);
        Assert.Equal(-0.04m, v.FaktumBidrag.Single(b => b.FaktumId == _f2.FaktumId).Bidrag);
    }

    [Fact]
    public async Task Faktum_uten_bidrag_er_fortsatt_med_i_faktumider()
    {
        var v = await _service.OpprettAsync(_sak.SakId, Dto("SHAP", (_f1.FaktumId, 0.31m)));

        Assert.Equal(2, v.FaktumIder.Count);
        Assert.Single(v.FaktumBidrag);
    }

    [Fact]
    public async Task Uten_bidrag_er_alt_som_foer()
    {
        var v = await _service.OpprettAsync(_sak.SakId, Dto(null));

        Assert.Null(v.Forklaringsmetode);
        Assert.Empty(v.FaktumBidrag);
    }

    [Fact]
    public async Task Bidrag_uten_forklaringsmetode_gir_valideringsfeil()
    {
        var result = await _validator.ValidateAsync(Dto(null, (_f1.FaktumId, 0.31m)));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.Forklaringsmetode));
    }

    [Fact]
    public async Task Forklaringsmetode_uten_bidrag_gir_valideringsfeil()
    {
        var result = await _validator.ValidateAsync(Dto("SHAP"));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.Forklaringsmetode));
    }

    [Fact]
    public async Task Bidrag_for_faktum_som_ikke_er_i_faktumider_gir_valideringsfeil()
    {
        var result = await _validator.ValidateAsync(Dto("SHAP", (Guid.NewGuid(), 0.2m)));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.FaktumBidrag));
    }

    [Fact]
    public async Task To_bidrag_for_samme_faktum_gir_valideringsfeil()
    {
        var result = await _validator.ValidateAsync(Dto("SHAP", (_f1.FaktumId, 0.2m), (_f1.FaktumId, 0.1m)));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(OpprettVurderingDto.FaktumBidrag));
    }

    [Fact]
    public async Task Bidrag_er_tillatt_for_andre_vurderingstyper()
    {
        var dto = Dto("Poengsum i sjekkliste", (_f1.FaktumId, 2m));
        dto.Type = VurderingsType.Deterministisk;
        dto.ModellResultat = null;

        var result = await _validator.ValidateAsync(dto);

        Assert.True(result.IsValid);
    }
}
