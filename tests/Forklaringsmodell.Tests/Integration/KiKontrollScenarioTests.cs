using System.Net;
using System.Net.Http.Json;

namespace Forklaringsmodell.Tests.Integration;

/// <summary>
/// v1.9.0, etter Sivilombudets uttalelse om innsikt i og kontroll med KI: en statistisk
/// modell gir en risikoskår med bidrag per faktum (regel 3.19 og 3.20), og saksbehandleren
/// tar stilling til anbefalingen og registrerer om den ble fulgt (regel 3.21).
/// Hele løpet går gjennom HTTP-API-et.
/// </summary>
public class KiKontrollScenarioTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public KiKontrollScenarioTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static List<TekstVariant> Tekst(params (string Kode, string Verdi)[] v) => v.Select(x => new TekstVariant(x.Kode, x.Verdi)).ToList();

    private sealed record Oppsett(HttpClient Client, Guid SakId, Guid ModellRegelId, Guid SkjonnRegelId, Guid DetRegelId, Guid F1, Guid F2, Guid F3);

    private async Task<Oppsett> OpprettAsync()
    {
        var c = _factory.CreateClient();
        async Task<Guid> Id(HttpResponseMessage r, string felt)
        {
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            var json = await r.Content.ReadFromJsonAsync<Dictionary<string, object>>();
            return Guid.Parse(json![felt].ToString()!);
        }

        var rk = await Id(await c.PostAsJsonAsync("/api/rettskilder", new { type = "Lov", henvisning = "plan- og bygningsloven § 23-3", versjonDato = DateTimeOffset.UtcNow }), "rettskildeId");
        var kilde = await Id(await c.PostAsJsonAsync("/api/kilder", new { navn = "Tilsynsregisteret", type = "AutoritativtRegister", autoritativ = true, rettskildeIder = new[] { rk } }), "kildeId");
        var modell = await Id(await c.PostAsJsonAsync("/api/regler", new { rettskildeIder = new[] { rk }, teknologi = "Risikomodell ansvarsrett v2", type = "StatistiskModell" }), "regelId");
        var skjonn = await Id(await c.PostAsJsonAsync("/api/regler", new { rettskildeIder = new[] { rk }, teknologi = "Manuell vurdering av ansvarsrett", type = "Skjonn" }), "regelId");
        var det = await Id(await c.PostAsJsonAsync("/api/regler", new { rettskildeIder = new[] { rk }, teknologi = "Sjekkliste", type = "Deterministisk" }), "regelId");
        var sak = await Id(await c.PostAsJsonAsync("/api/saker", new { tittel = "Søknad om ansvarsrett – KI-kontroll " + Guid.NewGuid(), status = "UnderBehandling", utlosendeHendelse = "Soknad" }), "sakId");
        async Task<Guid> Faktum(string verdi) => await Id(await c.PostAsJsonAsync($"/api/saker/{sak}/faktum", new { kildeId = kilde, type = "Raatt", struktur = "Strukturert", verdi }), "faktumId");
        return new Oppsett(c, sak, modell, skjonn, det, await Faktum("Tre avvik ved tilsyn siste fem år"), await Faktum("Foretaket er 14 måneder gammelt"), await Faktum("Gyldig sentral godkjenning"));
    }

    private static async Task<Vurd> Vurdering(Oppsett o, object body)
    {
        var r = await o.Client.PostAsJsonAsync($"/api/saker/{o.SakId}/vurderinger", body);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<Vurd>())!;
    }

    private static object Modell(Oppsett o, decimal resultat) => new
    {
        regelId = o.ModellRegelId,
        type = "StatistiskModell",
        utfall = "IkkeOppfylt",
        modellResultat = resultat,
        modellTerskel = 0.70m,
        faktumIder = new[] { o.F1, o.F2, o.F3 },
        forklaringsmetode = "SHAP (TreeExplainer)",
        faktumBidrag = new[] { new { faktumId = o.F1, bidrag = 0.31m }, new { faktumId = o.F2, bidrag = 0.09m }, new { faktumId = o.F3, bidrag = -0.12m } }
    };

    [Fact]
    public async Task Hele_loepet_fra_risikoskaar_til_avvik_og_frosset_vedtak()
    {
        var o = await OpprettAsync();

        var modell = await Vurdering(o, Modell(o, 0.83m));
        Assert.Equal("StatistiskModell", modell.Type);
        Assert.Equal(0.83m, modell.ModellResultat);
        Assert.Null(modell.Konfidens);
        Assert.False(modell.Eskalert); // 0,83 er langt over terskelen: ingen tvil, ingen automatisk eskalering
        Assert.Equal(3, modell.FaktumBidrag.Count);

        var menneske = await Vurdering(o, new
        {
            regelId = o.SkjonnRegelId,
            type = "Skjonn",
            utfall = "Oppfylt",
            hovedhensyn = Tekst(("nb", "Avvikene gjaldt et tidligere fagområde og er lukket.")),
            faktumIder = new[] { o.F1, o.F3 },
            anbefalingVurderingId = modell.VurderingId,
            anbefalingFulgt = false,
            avvikBegrunnelse = Tekst(("nb", "Modellen vekter gamle, lukkede avvik for tungt."), ("nn", "Modellen vektar gamle, lukka avvik for tungt."))
        });
        Assert.Equal(modell.VurderingId, menneske.AnbefalingVurderingId);
        Assert.False(menneske.AnbefalingFulgt);
        Assert.Equal(2, menneske.AvvikBegrunnelse.Count);

        var sakForklaring = await o.Client.GetFromJsonAsync<SakForklaring>($"/api/saker/{o.SakId}/forklaring");
        Assert.Equal(1, sakForklaring!.Oppsummering.AntallAnbefalingerVurdert);
        Assert.Equal(0, sakForklaring.Oppsummering.AntallAnbefalingerFulgt);
        Assert.Equal(1, sakForklaring.Oppsummering.AntallAvvikFraAnbefaling);

        // Regel 3.21: anbefalingen må fryses sammen med vurderingen som tok stilling til den.
        var utenAnbefaling = await o.Client.PostAsJsonAsync($"/api/saker/{o.SakId}/vedtak", Vedtak(o, menneske.VurderingId));
        Assert.Equal(HttpStatusCode.BadRequest, utenAnbefaling.StatusCode);

        var vedtak = await o.Client.PostAsJsonAsync($"/api/saker/{o.SakId}/vedtak", Vedtak(o, menneske.VurderingId, modell.VurderingId));
        Assert.Equal(HttpStatusCode.Created, vedtak.StatusCode);
        var vedtakId = (await vedtak.Content.ReadFromJsonAsync<VedtakR>())!.VedtakId;

        var frosset = await o.Client.GetFromJsonAsync<VedtakForklaring>($"/api/vedtak/{vedtakId}/forklaring");
        var frossetModell = frosset!.Vurderinger.Single(v => v.VurderingId == modell.VurderingId);
        Assert.True(frossetModell.ErLaast);
        Assert.Equal("SHAP (TreeExplainer)", frossetModell.Forklaringsmetode);
        Assert.Equal(0.31m, frossetModell.FaktumBidrag.Single(b => b.FaktumId == o.F1).Bidrag);
        Assert.False(frosset.Vurderinger.Single(v => v.VurderingId == menneske.VurderingId).AnbefalingFulgt);
    }

    [Fact]
    public async Task Resultat_naer_terskelen_eskaleres_via_konfigurasjonen()
    {
        var o = await OpprettAsync();

        // appsettings.json: ModellEskalering:Margin = 0,05
        var naer = await Vurdering(o, Modell(o, 0.72m));

        Assert.True(naer.Eskalert);
    }

    [Fact]
    public async Task Anbefaling_som_ikke_er_ki_eller_modell_avvises()
    {
        var o = await OpprettAsync();
        var det = await Vurdering(o, new { regelId = o.DetRegelId, type = "Deterministisk", utfall = "Oppfylt" });

        var r = await o.Client.PostAsJsonAsync($"/api/saker/{o.SakId}/vurderinger", new
        {
            regelId = o.SkjonnRegelId,
            type = "Skjonn",
            utfall = "Oppfylt",
            hovedhensyn = Tekst(("nb", "Hensyn")),
            anbefalingVurderingId = det.VurderingId,
            anbefalingFulgt = true
        });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Anbefaling_i_en_annen_sak_gir_notfound()
    {
        var a = await OpprettAsync();
        var b = await OpprettAsync();
        var modellIA = await Vurdering(a, Modell(a, 0.83m));

        var r = await b.Client.PostAsJsonAsync($"/api/saker/{b.SakId}/vurderinger", new
        {
            regelId = b.SkjonnRegelId,
            type = "Skjonn",
            utfall = "Oppfylt",
            hovedhensyn = Tekst(("nb", "Hensyn")),
            anbefalingVurderingId = modellIA.VurderingId,
            anbefalingFulgt = true
        });

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task Avvik_uten_begrunnelse_avvises()
    {
        var o = await OpprettAsync();
        var modell = await Vurdering(o, Modell(o, 0.83m));

        var r = await o.Client.PostAsJsonAsync($"/api/saker/{o.SakId}/vurderinger", new
        {
            regelId = o.SkjonnRegelId,
            type = "Skjonn",
            utfall = "Oppfylt",
            hovedhensyn = Tekst(("nb", "Hensyn")),
            anbefalingVurderingId = modell.VurderingId,
            anbefalingFulgt = false
        });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    private static object Vedtak(Oppsett o, params Guid[] vurderinger) => new
    {
        utfall = "Ansvarsrett godkjent",
        faktumIder = new[] { o.F1, o.F2, o.F3 },
        vurderingIder = vurderinger,
        partsmedvirkningIder = Array.Empty<Guid>(),
        virkninger = new[]
        {
            new { type = "Tillatelse", beskrivelse = Tekst(("nb", "Ansvarsrett godkjent")), fastsettelsesmate = "Skjonnsbasert", varighet = "Varig", vurderingIder = new[] { vurderinger[0] }, faktumIder = new[] { o.F3 } }
        }
    };

    private record TekstVariant(string SpraakKode, string Verdi);
    private record BidragR(Guid FaktumId, decimal Bidrag);
    private record Vurd(Guid VurderingId, string Type, decimal? Konfidens, bool Eskalert, bool ErLaast, decimal? ModellResultat, decimal? ModellTerskel,
        string? Forklaringsmetode, List<BidragR> FaktumBidrag, Guid? AnbefalingVurderingId, bool? AnbefalingFulgt, List<TekstVariant> AvvikBegrunnelse);
    private record Oppsummering(int AntallAnbefalingerVurdert, int AntallAnbefalingerFulgt, int AntallAvvikFraAnbefaling);
    private record SakForklaring(Oppsummering Oppsummering);
    private record VedtakR(Guid VedtakId);
    private record VedtakForklaring(List<Vurd> Vurderinger);
}
