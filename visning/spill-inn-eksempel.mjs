#!/usr/bin/env node
// Spiller inn eksempeldataene på nytt mot et kjørende API.
//
//   node visning/spill-inn-eksempel.mjs --url http://localhost:5013 [--kun-sjekk]
//
// Kallene for Sak A og Sak B leses fra de innspilte filene selv (site/eksempel/data): hver fil har
// forespørselen som ble sendt. Id-er i forespørselen byttes ut med id-ene API-et gir denne gangen,
// og stien fylles ut etter gruppen filen hører til. Sak C er definert her i skriptet. Alle svar
// skrives tilbake som {method, path, status, request, response}, og index.json lages på nytt.
//
// Bruk en tom database: skriptet oppretter referansedata og saker selv.

import { readFileSync, writeFileSync, readdirSync, unlinkSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const her = dirname(fileURLToPath(import.meta.url));
const DATA = join(her, '..', 'site', 'eksempel', 'data');
const args = process.argv.slice(2);
const BASE = (args[args.indexOf('--url') + 1] || 'http://localhost:5013').replace(/\/$/, '');
const KUN_SJEKK = args.includes('--kun-sjekk');

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
/** Id-feltet et POST-svar oppretter, etter stien. Svarene har også id-er de bare peker til. */
const ID_FOR_STI = [
  [/\/api\/rettskilder$/, 'rettskildeId'], [/\/api\/kilder$/, 'kildeId'], [/\/api\/regler$/, 'regelId'], [/\/api\/vilkar$/, 'vilkarId'],
  [/\/api\/saker$/, 'sakId'], [/\/faktum$/, 'faktumId'], [/\/vurderinger$/, 'vurderingId'], [/\/vedtak$/, 'vedtakId'],
];

const gammelTilNy = new Map();
const byttIder = (x) => {
  if (typeof x === 'string') return GUID.test(x) && gammelTilNy.has(x) ? gammelTilNy.get(x) : x;
  if (Array.isArray(x)) return x.map(byttIder);
  if (x && typeof x === 'object') return Object.fromEntries(Object.entries(x).map(([k, v]) => [k, byttIder(v)]));
  return x;
};
const hovedId = (sti, svar) => {
  const treff = ID_FOR_STI.find(([m]) => m.test(sti));
  return treff && svar ? svar[treff[1]] : undefined;
};

async function kall(method, sti, request) {
  const r = await fetch(BASE + sti, {
    method,
    headers: request ? { 'content-type': 'application/json' } : {},
    body: request ? JSON.stringify(request) : undefined,
  });
  const tekst = await r.text();
  let response;
  try { response = tekst ? JSON.parse(tekst) : null; } catch { response = tekst; }
  return { status: r.status, response };
}

// --- Manus for Sak A og Sak B: de innspilte filene selv ---------------------------------------

const gammelIndeks = JSON.parse(readFileSync(join(DATA, 'index.json'), 'utf8'));
const manusAB = gammelIndeks.filter((e) => !e.group.startsWith('Sak C'));

const nyIndeks = [];
const ider = {};   // navngitte id-er fra denne kjøringen, til Sak C og stiene
const sakIGruppe = {};
let vedtakIGruppe = {};

function lagre(nr, navn, gruppe, desc, method, path, request, svar) {
  const file = `${String(nr).padStart(2, '0')}-${navn}.json`;
  const doc = { method, path, status: svar.status, request: request ?? null, response: svar.response };
  const innhold = JSON.stringify(doc, null, 2) + '\n';
  if (!KUN_SJEKK) writeFileSync(join(DATA, file), innhold, 'utf8');
  nyIndeks.push({ file, group: gruppe, desc, method, path, status: svar.status, bytes: Buffer.byteLength(innhold, 'utf8') });
  return svar.response;
}

function fyllSti(path, gruppe) {
  return path
    .replace('{sakId}', sakIGruppe[gruppe])
    .replace('{vedtakId}', vedtakIGruppe[gruppe]);
}

let nr = 0;
for (const e of manusAB) {
  nr += 1;
  const gammel = JSON.parse(readFileSync(join(DATA, e.file), 'utf8'));
  const request = gammel.request == null ? null : byttIder(gammel.request);
  const svar = await kall(e.method, fyllSti(e.path, e.group), request);
  if (svar.status !== e.status) {
    throw new Error(`${e.file}: forventet ${e.status}, fikk ${svar.status}: ${JSON.stringify(svar.response)}`);
  }
  const gammelId = hovedId(e.path, gammel.response);
  const nyId = hovedId(e.path, svar.response);
  if (e.method === 'POST' && gammelId && nyId) gammelTilNy.set(gammelId, nyId);
  if (e.path === '/api/saker' && e.method === 'POST') sakIGruppe[e.group] = nyId;
  if (e.path.endsWith('/vedtak') && e.method === 'POST') vedtakIGruppe[e.group] = nyId;
  ider[e.file.replace(/^\d+-/, '').replace(/\.json$/, '')] = nyId;
  lagre(nr, e.file.replace(/^\d+-/, '').replace(/\.json$/, ''), e.group, e.desc, e.method, e.path, request, svar);
}

// --- Sak C: en risikomodell gir en anbefaling, og saksbehandleren følger den ikke -------------

const C = 'Sak C – risikomodell, saksbehandler fulgte ikke anbefalingen';
const tekst = (nb, nn) => [{ spraakKode: 'nb', verdi: nb }, ...(nn ? [{ spraakKode: 'nn', verdi: nn }] : [])];
const rkSoknadsplikt = ider['rettskilde-soknadsplikt'];
const rkAnsvarsrett = ider['rettskilde-ansvarsrett'];
const kildeSoknad = ider['kilde-soknadsportal'];
const kildeGodkjenning = ider['kilde-sentral-godkjenning'];
const regelSjekkliste = ider['regel-sjekkliste'];

async function steg(navn, desc, method, path, request) {
  nr += 1;
  const svar = await kall(method, path, request);
  if (svar.status >= 300) throw new Error(`${navn}: ${svar.status} ${JSON.stringify(svar.response)}`);
  return lagre(nr, navn, C, desc, method, path.replace(/[0-9a-f-]{36}/, (m) => (m === ider.sakC ? '{sakId}' : '{vedtakId}')), request, svar);
}

const rkTilsyn = (await steg('sak-c-rettskilde-tilsyn', 'Rettskilde: kommunens tilsyn (pbl § 25-1)', 'POST', '/api/rettskilder', {
  type: 'Lov', henvisning: 'plan- og bygningsloven § 25-1 (kommunens plikt til tilsyn)', versjonDato: '2026-07-01T00:00:00+00:00', eliReferanse: 'https://lovdata.no/lov/2008-06-27-71',
})).rettskildeId;

const kildeTilsyn = (await steg('sak-c-kilde-tilsynsregister', 'Kilde: kommunens tilsynsregister (autoritativt)', 'POST', '/api/kilder', {
  navn: 'Kommunens tilsynsregister', type: 'AutoritativtRegister', autoritativ: true, rettskildeIder: [rkTilsyn],
})).kildeId;

const regelModell = (await steg('sak-c-regel-risikomodell', 'Regel: statistisk risikomodell for ansvarsrett (ny type, regel 3.19)', 'POST', '/api/regler', {
  rettskildeIder: [rkAnsvarsrett], teknologi: 'Risikomodell for ansvarsrett v2 (gradient boosting)', type: 'StatistiskModell',
  regeldefinisjonReferanse: 'https://modellregister.example.test/ansvarsrett/v2',
})).regelId;

const regelSkjonn = (await steg('sak-c-regel-manuell', 'Regel: saksbehandlers vurdering av ansvarsrett (skjønn)', 'POST', '/api/regler', {
  rettskildeIder: [rkAnsvarsrett], teknologi: 'Manuell vurdering av ansvarsrett', type: 'Skjonn',
})).regelId;

ider.sakC = (await steg('sak-c-opprett', 'Opprett sak C', 'POST', '/api/saker', {
  tittel: 'Søknad om rehabilitering av skorstein – Madlaveien 7, Stavanger (tenkt eksempel med risikomodell)', status: 'UnderBehandling', utlosendeHendelse: 'Soknad',
})).sakId;
const sakC = ider.sakC;

const faktum = async (navn, desc, kildeId, verdi) => (await steg(navn, desc, 'POST', `/api/saker/${sakC}/faktum`, { kildeId, type: 'Raatt', struktur: 'Strukturert', verdi })).faktumId;
const fOmfang = await faktum('sak-c-faktum-omfang', 'Faktum: tiltakets omfang', kildeSoknad, 'Tiltaket er innvendig fôring av eksisterende skorstein. Ingen endring av utvendige dimensjoner.');
const fAnsvarsrett = await faktum('sak-c-faktum-ansvarsrett', 'Faktum: sentral godkjenning (gyldig, riktig kategori)', kildeGodkjenning, 'Ansvarlig foretak har gyldig sentral godkjenning for ansvarsrett, tiltaksklasse 1, brannsikkerhet/ildsted og skorstein. Godkjent for 14 måneder siden.');
const fTilsyn = await faktum('sak-c-faktum-tilsyn', 'Faktum: tilsynshistorikk', kildeTilsyn, 'Tre avvik ved kommunens tilsyn med foretaket 2023–2025, alle innen våtrom og alle lukket innen fristen.');
const fFredning = await faktum('sak-c-faktum-fredning', 'Faktum: fredningsstatus', kildeSoknad, 'Bygningen er ikke registrert som fredet eller verneverdig i kommunens kulturminneregister.');

const vurdering = async (navn, desc, body) => (await steg(navn, desc, 'POST', `/api/saker/${sakC}/vurderinger`, body)).vurderingId;

const vRot = await vurdering('sak-c-vurdering-rot', 'Vurdering: rot, oppfylt etter manuell vurdering av ansvarsrett', {
  regelId: regelSjekkliste, type: 'Deterministisk', utfall: 'Oppfylt', eskalert: true, rettskildeIder: [rkSoknadsplikt],
  beregningsspor: 'Omfang og fredning oppfylt automatisk. Ansvarsrett ble sendt til saksbehandler etter risikomodellens anbefaling, og saksbehandler fant vilkåret oppfylt => alle tre delvilkår oppfylt',
});
await vurdering('sak-c-delvurdering-omfang', 'Delvurdering: tiltakets omfang', {
  regelId: regelSjekkliste, type: 'Deterministisk', utfall: 'Oppfylt', forelderVurderingId: vRot, faktumIder: [fOmfang], rettskildeIder: [rkSoknadsplikt],
  beregningsspor: 'Innvendig fôring uten utvendig dimensjonsendring => rehabilitering, jf. § 20-1 bokstav f',
});
await vurdering('sak-c-delvurdering-fredning', 'Delvurdering: fredning', {
  regelId: regelSjekkliste, type: 'Deterministisk', utfall: 'Oppfylt', forelderVurderingId: vRot, faktumIder: [fFredning],
  beregningsspor: 'Ikke fredet eller verneverdig => ingen tilleggsvilkår',
});
const vModell = await vurdering('sak-c-delvurdering-risikomodell', 'Delvurdering: risikomodellen, med modellresultat og bidrag per faktum (regel 3.19 og 3.20)', {
  regelId: regelModell, type: 'StatistiskModell', utfall: 'IkkeOppfylt', eskalert: true, forelderVurderingId: vRot,
  modellResultat: 0.83, modellTerskel: 0.70,
  beregningsspor: 'Risiko for mangelfull utførelse 0,83 er over terskelen 0,70 => modellen anbefaler at ansvarsretten ikke godkjennes uten manuell kontroll',
  faktumIder: [fTilsyn, fAnsvarsrett, fOmfang],
  forklaringsmetode: 'SHAP (TreeExplainer)',
  faktumBidrag: [{ faktumId: fTilsyn, bidrag: 0.31 }, { faktumId: fAnsvarsrett, bidrag: -0.12 }, { faktumId: fOmfang, bidrag: 0.04 }],
});
const vSaksbehandler = await vurdering('sak-c-delvurdering-saksbehandler', 'Delvurdering: saksbehandler fulgte ikke anbefalingen (regel 3.21)', {
  regelId: regelSkjonn, type: 'Skjonn', utfall: 'Oppfylt', forelderVurderingId: vRot,
  faktumIder: [fAnsvarsrett, fTilsyn], rettskildeIder: [rkAnsvarsrett],
  hovedhensyn: tekst(
    'Foretaket har gyldig sentral godkjenning for akkurat denne kategorien. Avvikene ved tidligere tilsyn gjaldt våtrom, ikke skorstein, og er lukket.',
    'Føretaket har gyldig sentral godkjenning for akkurat denne kategorien. Avvika ved tidlegare tilsyn galdt våtrom, ikkje skorstein, og er lukka.'),
  forkastedeUtfall: tekst('Å be om tilleggsdokumentasjon ble vurdert, men ville ikke gitt mer enn den sentrale godkjenningen allerede viser.'),
  anbefalingVurderingId: vModell, anbefalingFulgt: false,
  avvikBegrunnelse: tekst(
    'Modellen legger stor vekt på tilsynsavvik fra et annet fagområde. De sier lite om kompetansen på skorstein, som den sentrale godkjenningen dokumenterer.',
    'Modellen legg stor vekt på tilsynsavvik frå eit anna fagområde. Dei seier lite om kompetansen på skorstein, som den sentrale godkjenninga dokumenterer.'),
});

const vedtakC = (await steg('sak-c-vedtak-opprett', 'Opprett vedtak (fryser også modellvurderingen saksbehandleren tok stilling til)', 'POST', `/api/saker/${sakC}/vedtak`, {
  utfall: 'Tillatelse til rehabilitering av skorstein innvilget',
  faktumIder: [fOmfang, fAnsvarsrett, fTilsyn, fFredning],
  vurderingIder: [vRot, ...(await (await fetch(`${BASE}/api/saker/${sakC}/vurderinger`)).json()).map((v) => v.vurderingId).filter((id) => id !== vRot)],
  partsmedvirkningIder: [],
  virkninger: [{
    type: 'Tillatelse', beskrivelse: tekst('Tillatelse til rehabilitering av skorstein (innvendig fôring)', 'Løyve til rehabilitering av skorstein (innvendig fôring)'),
    fastsettelsesmate: 'Parametrisert', varighet: 'Varig', vurderingIder: [vRot], faktumIder: [fOmfang],
  }],
})).vedtakId;
ider.vedtakC = vedtakC;

await steg('sak-c-forklaring', 'Hent hydrert forklaring for vedtaket', 'GET', `/api/vedtak/${vedtakC}/forklaring`);
await steg('sak-c-sak-forklaring', 'Hent hele saken samlet: modellresultat, bidrag og avvik fra anbefalingen', 'GET', `/api/saker/${sakC}/forklaring`);

// --- Skriv oversikten og rydd bort filer som ikke lenger finnes i den -------------------------

if (!KUN_SJEKK) {
  writeFileSync(join(DATA, 'index.json'), JSON.stringify(nyIndeks, null, 2) + '\n', 'utf8');
  const behold = new Set([...nyIndeks.map((e) => e.file), 'index.json']);
  for (const f of readdirSync(DATA)) if (f.endsWith('.json') && !behold.has(f)) unlinkSync(join(DATA, f));
}
console.log(`${nyIndeks.length} kall spilt inn mot ${BASE}${KUN_SJEKK ? ' (kun sjekk, ingenting skrevet)' : ''}.`);
