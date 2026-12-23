import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';
import { normaliser, byggVisning, tilMarkdown, tilTekst, tilHtml, tilHtmlDokument, vis, byggPartsvisning, partsMarkdown, partsHtml, partsTekst } from '../../site/assets/js/forklaring-visning.mjs';

// Fixturene er de innspilte svarene fra et ekte API-kall (se site/eksempel/data).
const her = dirname(fileURLToPath(import.meta.url));
const data = join(her, '..', '..', 'site', 'eksempel', 'data');
const indeks = JSON.parse(readFileSync(join(data, 'index.json'), 'utf8'));
const hent = (metode, sti, gruppe) => {
  const e = indeks.find((x) => x.method === metode && x.path === sti && x.group.startsWith(gruppe));
  assert.ok(e, `fant ikke ${metode} ${sti} for ${gruppe}`);
  return JSON.parse(readFileSync(join(data, e.file), 'utf8'));
};
const sakA = () => hent('GET', '/api/saker/{sakId}/forklaring', 'Sak A');
const sakB = () => hent('GET', '/api/saker/{sakId}/forklaring', 'Sak B');
const vedtakA = () => hent('GET', '/api/vedtak/{vedtakId}/forklaring', 'Sak A');
const kopi = (x) => JSON.parse(JSON.stringify(x));

test('sak med vedtak: tall, tre og ingen advarsler', () => {
  const vm = byggVisning(sakA());
  assert.equal(vm.endepunkt, 'sak');
  assert.match(vm.tittel, /Eiganesveien/);
  assert.deepEqual(vm.tall, { vedtak: 1, faktum: 3, faktumLaast: 3, vurderinger: 4, vurderingerLaast: 4, eskalerte: 0, anbefalingerVurdert: 0, anbefalingerFulgt: 0, avvikFraAnbefaling: 0, rotvurderinger: 1 });
  assert.equal(vm.vurderinger[0].barn.length, 3);
  assert.equal(vm.vedtak[0].automatiseringsgrad, 'Helautomatisert');
  assert.equal(vm.vedtak[0].virkninger[0].beskrivelse.andre.length, 1, 'nb som hovedspråk og nn som annen variant');
  assert.equal(vm.merknader.filter((m) => m.niva === 'advarsel').length, 0);
  assert.ok(!vm.merknader.some((m) => /ikke noe vedtak/.test(m.tekst)));
});

test('sak uten vedtak: merknadene regnes ut av strukturen', () => {
  const vm = byggVisning(sakB());
  assert.equal(vm.tall.vedtak, 0);
  assert.equal(vm.vedtak.length, 0);
  assert.equal(vm.tall.eskalerte, 2);
  const tekster = vm.merknader.map((m) => m.tekst);
  assert.ok(tekster.some((t) => /ikke noe vedtak/.test(t)));
  assert.ok(tekster.some((t) => /2 vurdering\(er\) er eskalert/.test(t)));
  // «Ikke oppfylt» er en konklusjon (regel 3.14), så bare roten (Uavklart) telles som uten konklusjon.
  assert.ok(tekster.some((t) => /^Vurderinger uten konklusjon: Uavklart \(1\)\.$/.test(t)));
  assert.equal(vm.merknader.filter((m) => m.niva === 'advarsel').length, 0);
});

test('vedtak-forklaringen normaliseres til samme form', () => {
  const d = normaliser(vedtakA());
  assert.equal(d.endepunkt, 'vedtak');
  assert.equal(d.vedtak.length, 1);
  const vm = byggVisning(vedtakA());
  assert.match(vm.tittel, /^Vedtak: /);
  assert.equal(vm.tall.vurderinger, 4);
  assert.equal(vm.vurderinger[0].barn.length, 3);
});

test('pakket svar ({response}) og rått svar gir samme visning', () => {
  const pakket = sakA();
  assert.ok(pakket.response);
  assert.deepEqual(byggVisning(pakket), byggVisning(pakket.response));
});

test('all tekst kommer fra svaret: hver beregningsspor og hvert faktum står i Markdown og HTML', () => {
  for (const svar of [sakA(), sakB(), vedtakA()]) {
    const r = svar.response;
    const vm = byggVisning(svar);
    const md = tilMarkdown(vm);
    const html = tilHtml(vm);
    for (const v of r.vurderinger) {
      assert.ok(md.includes(v.beregningsspor), `Markdown mangler: ${v.beregningsspor}`);
      assert.ok(html.includes(v.beregningsspor.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')), `HTML mangler: ${v.beregningsspor}`);
    }
    for (const f of r.faktum) assert.ok(md.includes(f.verdi), `Markdown mangler faktum: ${f.verdi}`);
  }
});

test('Markdown har forventet oppbygning', () => {
  const md = tilMarkdown(byggVisning(sakA()));
  for (const overskrift of ['# ', '## Sammendrag', '## Vedtak', '## Vurderinger', '## Faktum', '## Kilder og hjemler']) {
    assert.ok(md.includes(overskrift), `mangler ${overskrift}`);
  }
  assert.match(md, /Tillatelse til rehabilitering av skorstein \(innvendig fôring\) \[nb\] \/ Løyve til rehabilitering av skorstein \(innvendig fôring\) \[nn\]/);
  assert.ok(!/\n{3,}/.test(md));
});

test('ren tekst har ingen markdown-tegn', () => {
  const t = tilTekst(byggVisning(sakB()));
  assert.ok(!/\*\*|^#{1,3} /m.test(t));
  assert.match(t, /Sammendrag/);
});

test('--en-sprak og språkvalg', () => {
  const nn = byggVisning(sakA(), { sprak: 'nn' });
  assert.match(nn.referanser.vilkar[0].tekst.tekst, /godkjennast/);
  const md = tilMarkdown(byggVisning(sakA()), { alleSprak: false });
  assert.ok(!/\[nb\]/.test(md));
});

test('HTML escapes tekst fra svaret', () => {
  const svar = kopi(sakA());
  svar.response.vurderinger[0].beregningsspor = '<script>alert(1)</script> & "sitat"';
  svar.response.vurderingstre[0].beregningsspor = svar.response.vurderinger[0].beregningsspor;
  svar.response.sak.tittel = '<img src=x onerror=alert(1)>';
  const html = tilHtml(byggVisning(svar));
  assert.ok(!html.includes('<script>'));
  assert.ok(!html.includes('<img'));
  assert.ok(html.includes('&lt;script&gt;'));
});

test('manglende oppslag gir advarsel i stedet for krasj', () => {
  const svar = kopi(sakA());
  svar.response.referansedata.kilder = [];
  svar.response.referansedata.rettskilder = [];
  const vm = byggVisning(svar);
  const advarsel = vm.merknader.find((m) => m.niva === 'advarsel');
  assert.ok(advarsel);
  assert.match(advarsel.tekst, /kilde/);
  assert.match(advarsel.tekst, /rettskilde/);
});

test('uten ferdig nøstet tre bygges treet fra den flate listen', () => {
  const svar = kopi(sakA());
  const med = byggVisning(svar);
  svar.response.vurderingstre = [];
  const uten = byggVisning(svar);
  assert.equal(uten.vurderinger.length, med.vurderinger.length);
  assert.equal(uten.vurderinger[0].barn.length, med.vurderinger[0].barn.length);
});

test('skjønn uten hovedhensyn gir advarsel (regel 3.2)', () => {
  const svar = kopi(sakA());
  svar.response.vurderingstre[0].type = 'Skjonn';
  svar.response.vurderingstre[0].hovedhensyn = [];
  const vm = byggVisning(svar);
  assert.ok(vm.merknader.some((m) => m.niva === 'advarsel' && /hovedhensyn/.test(m.tekst)));
});

test('ukjent form gir tydelig feil', () => {
  assert.throws(() => byggVisning({ noe: 'annet' }), /Kjenner ikke igjen formen/);
  assert.throws(() => byggVisning(null), /Forventet et JSON-objekt/);
});

test('hele dokumentet og format-bryteren', () => {
  const vm = byggVisning(sakA());
  const dok = tilHtmlDokument(vm);
  assert.match(dok, /^<!doctype html>/);
  assert.match(dok, /<style>/);
  assert.ok(vis(sakA(), 'md').startsWith('# '));
  assert.throws(() => vis(sakA(), 'xml'), /Ukjent format/);
  assert.equal(JSON.parse(vis(sakA(), 'json')).versjon, 1);
});

test('kommandolinjen leser en fil og skriver Markdown', () => {
  const e = indeks.find((x) => x.method === 'GET' && x.path === '/api/saker/{sakId}/forklaring' && x.group.startsWith('Sak B'));
  const ut = execFileSync(process.execPath, [join(her, '..', 'cli.mjs'), join(data, e.file)], { encoding: 'utf8' });
  assert.match(ut, /^# Søknad om rehabilitering av skorstein/);
  assert.match(ut, /Saken har ikke noe vedtak/);
});

test('statistisk modell: eget resultat og terskel, ikke konfidens (regel 3.19)', () => {
  const x = kopi(sakB());
  const rot = x.response.vurderingstre[0];
  Object.assign(rot, { type: 'StatistiskModell', konfidens: null, modellResultat: 0.83, modellTerskel: 0.7 });
  const vm = byggVisning(x);
  const n = vm.vurderinger[0];
  assert.equal(n.type, 'Statistisk modell');
  assert.equal(n.modellResultat, 0.83);
  assert.equal(n.konfidens, null);
  assert.match(tilMarkdown(vm), /Statistisk modell · .*modellresultat 0\.83 \(terskel 0\.7\)/);
  assert.match(tilHtml(vm), /modellresultat 0\.83 \(terskel 0\.7\)/);
});

test('bidrag per faktum: vises med metode og sorteres etter betydning (regel 3.20)', () => {
  const x = kopi(sakA());
  const rot = x.response.vurderingstre[0];
  const barn = rot.delvurderinger.find((b) => b.faktumIder.length >= 1);
  const id = barn.faktumIder[0];
  barn.forklaringsmetode = 'SHAP (TreeExplainer)';
  barn.faktumBidrag = [{ faktumId: id, bidrag: -0.04 }];
  const vm = byggVisning(x);
  const n = vm.vurderinger[0].barn.find((b) => b.forklaringsmetode);
  assert.equal(n.faktum.find((f) => f.id === id).bidrag, -0.04);
  const md = tilMarkdown(vm);
  assert.match(md, /bidrag -0\.04/);
  assert.match(md, /Bidrag beregnet med: SHAP \(TreeExplainer\)/);
  assert.match(tilHtml(vm), /class="fv-bidrag">bidrag -0\.04</);
});

test('bidrag: faktum med størst absolutt bidrag kommer først', () => {
  const x = kopi(sakA());
  const rot = x.response.vurderingstre[0];
  const ider = x.response.faktum.map((f) => f.faktumId);
  rot.faktumIder = ider;
  rot.forklaringsmetode = 'SHAP';
  rot.faktumBidrag = [{ faktumId: ider[0], bidrag: 0.05 }, { faktumId: ider[1], bidrag: -0.4 }];
  const n = byggVisning(x).vurderinger[0];
  assert.deepEqual(n.faktum.map((f) => f.bidrag), [-0.4, 0.05, null]);
});

test('KI-anbefaling: fulgt eller ikke, med begrunnelse og telling (regel 3.21)', () => {
  const x = kopi(sakB());
  const r = x.response;
  const rot = r.vurderingstre[0];
  const ki = rot.delvurderinger[0];
  const flatKi = r.vurderinger.find((v) => v.vurderingId === ki.vurderingId);
  for (const v of [ki, flatKi]) Object.assign(v, { type: 'StatistiskModell', modellResultat: 0.83, modellTerskel: 0.7, utfall: 'IkkeOppfylt' });
  const menneske = { ...kopi(rot), vurderingId: 'm1', type: 'Skjonn', utfall: 'Oppfylt', delvurderinger: [], hovedhensyn: [{ spraakKode: 'nb', verdi: 'Lukkede avvik' }],
    anbefalingVurderingId: ki.vurderingId, anbefalingFulgt: false, avvikBegrunnelse: [{ spraakKode: 'nb', verdi: 'Modellen vekter gamle avvik for tungt.' }] };
  r.vurderingstre.push(menneske);
  r.vurderinger.push({ ...menneske });
  const vm = byggVisning(x);
  assert.equal(vm.tall.anbefalingerVurdert, 1);
  assert.equal(vm.tall.avvikFraAnbefaling, 1);
  const n = vm.vurderinger.find((v) => v.id === 'm1');
  assert.equal(n.anbefaling.fulgt, false);
  assert.equal(n.anbefaling.type, 'Statistisk modell');
  const md = tilMarkdown(vm);
  assert.match(md, /Fulgte ikke anbefalingen \(Statistisk modell: Ikke oppfylt, modellresultat 0\.83\)/);
  assert.match(md, /Begrunnelse for avvik: Modellen vekter gamle avvik for tungt\./);
  assert.ok(vm.merknader.some((m) => /1 vurdering tok stilling til en KI- eller modellanbefaling: 0 fulgt, 1 ikke fulgt/.test(m.tekst)));
  assert.match(tilHtml(vm), /fulgte ikke anbefalingen/);
});

// --- Partsvisning -------------------------------------------------------------------------

/** Sak B med en modellvurdering og en saksbehandler som ikke fulgte den, og et vedtak som fryser begge. */
function sakMedKiOgVedtak() {
  const a = kopi(sakA());
  const r = a.response;
  const rot = r.vurderingstre[0];
  const ider = r.faktum.map((f) => f.faktumId);
  const ki = { ...kopi(rot.delvurderinger[0]), vurderingId: 'ki1', type: 'StatistiskModell', utfall: 'IkkeOppfylt', modellResultat: 0.83, modellTerskel: 0.7, konfidens: null,
    faktumIder: ider, forklaringsmetode: 'SHAP', faktumBidrag: [{ faktumId: ider[1], bidrag: 0.3 }, { faktumId: ider[2], bidrag: -0.1 }], delvurderinger: [], erLaast: true };
  const menneske = { ...kopi(rot.delvurderinger[0]), vurderingId: 'm1', type: 'Skjonn', utfall: 'Oppfylt', erLaast: true, delvurderinger: [],
    hovedhensyn: [{ spraakKode: 'nb', verdi: 'Avvikene er lukket.' }], anbefalingVurderingId: 'ki1', anbefalingFulgt: false,
    avvikBegrunnelse: [{ spraakKode: 'nb', verdi: 'Modellen vekter gamle avvik for tungt.' }] };
  rot.delvurderinger = [menneske, ki, ...rot.delvurderinger.slice(1)];
  r.vurderinger.push(kopi(ki), kopi(menneske));
  return a;
}

test('partsvisning: vedtak, automatisering og utslagsgivende, uten interne opplysninger', () => {
  const pm = byggPartsvisning(sakA());
  assert.equal(pm.avgjort, true);
  assert.equal(pm.vedtak[0].automatisering, 'Vedtaket ble fattet automatisk. Ingen saksbehandler vurderte saken.');
  assert.equal(pm.automatisering.automatisk, 4);
  assert.equal(pm.utslagsgivende.length, 1);
  assert.equal(pm.utslagsgivende[0].delvilkar.length, 3);
  assert.equal(pm.utslagsgivende[0].delvilkar[0].tittel, null, 'gjentar ikke vilkårsnavnet');
  const md = partsMarkdown(pm);
  for (const intern of [/låst/i, /levende/i, /forklaringslogg/i, /eskalert/i, /konfidens/i, /Regel:/, /DiBK nasjonal sjekkliste \(/, /[0-9a-f]{8}-[0-9a-f]{4}/]) {
    assert.doesNotMatch(md, intern, `partsvisningen skal ikke vise ${intern}`);
  }
  assert.match(md, /## Det som var utslagsgivende/);
  assert.match(md, /## Opplysninger vi har brukt/);
});

test('partsvisning: KI-anbefaling vises under saksbehandlerens vurdering, med de viktigste opplysningene', () => {
  const pm = byggPartsvisning(sakMedKiOgVedtak());
  const rot = pm.utslagsgivende[0];
  assert.ok(!rot.delvilkar.some((p) => p.hvem === 'KI eller statistisk modell'), 'anbefalingen vises ikke som eget punkt');
  const menneske = rot.delvilkar.find((p) => p.ki);
  assert.equal(menneske.ki.fulgt, false);
  assert.equal(menneske.ki.begrunnelse, 'Modellen vekter gamle avvik for tungt.');
  assert.equal(menneske.ki.viktigsteOpplysninger[0].retning, 'økte');
  assert.equal(menneske.ki.viktigsteOpplysninger[1].retning, 'senket');
  assert.equal(pm.automatisering.kiIkkeFulgt, 1);
  const md = partsMarkdown(pm);
  assert.match(md, /Saksbehandleren fulgte ikke anbefalingen\./);
  assert.match(md, /Hvorfor anbefalingen ikke ble fulgt: Modellen vekter gamle avvik for tungt\./);
  assert.match(md, /Opplysningene som betydde mest for modellen: .*økte modellens resultat/);
  assert.doesNotMatch(md, /0\.83|SHAP|modellresultat/i, 'tall og metode er for forvaltningen, ikke parten');
  assert.match(partsHtml(pm), /anbefalingen ble ikke fulgt/);
  assert.doesNotMatch(partsTekst(pm), /\*\*/);
});

test('partsvisning: avgjørende delvilkår framheves når hovedvilkåret ikke er oppfylt', () => {
  const x = kopi(sakA());
  const rot = x.response.vurderingstre[0];
  rot.utfall = 'IkkeOppfylt';
  rot.delvurderinger[1].utfall = 'IkkeOppfylt';
  const pm = byggPartsvisning(x);
  assert.deepEqual(pm.utslagsgivende[0].delvilkar.map((p) => p.avgjorende), [false, true, false]);
  assert.match(partsMarkdown(pm), /Ikke oppfylt\*\* \(avgjørende\)/);
});

test('partsvisning: sak uten vedtak sier at ingenting er avgjort, og eskalerte regler er «sendt videre»', () => {
  const pm = byggPartsvisning(sakB());
  assert.equal(pm.avgjort, false);
  assert.equal(pm.automatisering.sendtVidere, 2);
  assert.equal(pm.automatisering.saksbehandler, 0);
  assert.match(partsMarkdown(pm), /Det er ikke fattet vedtak i saken ennå/);
});

test('vis med part: true og CLI --part gir partsvisningen', () => {
  assert.match(vis(sakA(), 'md', { part: true }), /## Det som var utslagsgivende/);
  assert.match(vis(sakA(), 'html', { part: true }), /class="fv fv-part"/);
  const fil = join(data, indeks.find((x) => x.path === '/api/saker/{sakId}/forklaring' && x.group.startsWith('Sak A')).file);
  const ut = execFileSync(process.execPath, [join(her, '..', 'cli.mjs'), fil, '--part'], { encoding: 'utf8' });
  assert.match(ut, /## Hva som ble gjort automatisk/);
});
