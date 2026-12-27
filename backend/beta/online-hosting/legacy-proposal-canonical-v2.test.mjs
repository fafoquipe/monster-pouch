import test from 'node:test';import assert from 'node:assert/strict';
import fs from 'node:fs';import {createHash} from 'node:crypto';
import {baseState,pack} from './legacy-proposal-canonical-v2.fixtures.mjs';
import {legacyProposalCanonicalV2 as binary} from './legacy-proposal-canonical-v2.mjs';
import {CanonicalProfiles,legacyProposalHash} from './canonical-profile.mjs';
import {MatchSQLiteStore} from '../rooms/persistent-match-sqlite.mjs';
const vectors=JSON.parse(fs.readFileSync(new URL('./legacy-proposal-canonical-v2.vectors.json',import.meta.url),'utf8'));
const prefix=Buffer.from('eronya-legacy-proposal-v2\n').toString('hex'),sha=v=>createHash('sha256').update(v).digest('hex');
const stable=v=>Array.isArray(v)?v.map(stable):v&&typeof v==='object'?Object.fromEntries(Object.keys(v).sort().map(k=>[k,stable(v[k])])):v;
function setup(t){const store=new MatchSQLiteStore(':memory:');t.after(()=>store.close());return {store,profiles:new CanonicalProfiles(store,{now:()=>100000})};}
for(const v of vectors)test('F1 binary vector '+v.label,()=>{
 const actual=binary(JSON.parse(v.json));assert.equal(Buffer.from(actual).toString('hex'),prefix+v.bodyHex);
 assert.equal(sha(actual),sha(Buffer.from(prefix+v.bodyHex,'hex')));
});
test('F1 rejects non JSON values and unsafe/nonfinite numeric values',()=>{
 for(const v of [NaN,Infinity,-Infinity,9007199254740992,undefined,1n,new Date(),[undefined],{x:undefined}])assert.throws(()=>binary(v));
 const hashes=[null,false,true,0,'0',[],{},[0],['0']].map(v=>sha(binary(v)));assert.equal(new Set(hashes).size,hashes.length);
 assert.notEqual(sha(binary([1,2])),sha(binary([2,1])));
 assert.notEqual(sha(binary('\ud800')),sha(binary('\ufffd')));assert.notEqual(sha(binary('\udc00')),sha(binary('\ufffd')));
 assert.equal(sha(binary({b:1,a:0})),sha(binary({a:-0,b:1.0})));
});
test('F1 integral double lexical variants share exact approval while changed numeric value rejects',async t=>{
 const f=setup(t),b=await pack();const text=JSON.stringify(b.p),floatText=text.replace(/"Weight":1(?=[,}])/g,'"Weight":1.0');
 assert.notEqual(text,floatText);assert.equal(await legacyProposalHash(JSON.parse(floatText)),b.a.proposalSha256);
 assert.notEqual(sha(JSON.stringify(stable(JSON.parse(text)))),b.a.proposalSha256);
 const oldApproval={...b.a,proposalSha256:sha(JSON.stringify(stable(b.p)))};
 await assert.rejects(f.profiles.importApprovedLegacy(b.p,oldApproval,b.e),/exact_legacy_approval_required/);
 assert.equal(f.store.entries('accounts').length,0);assert.equal(f.store.entries('migration').length,0);
 await f.profiles.importApprovedLegacy(JSON.parse(floatText),b.a,b.e);
 const changed=structuredClone(b.p);changed.legacyState.guest.VendingMachines[0].Configuration.Policy.RewardWeights[0].Weight=1.1;
 assert.notEqual(await legacyProposalHash(changed),b.a.proposalSha256);
});
const rejects=[
 ['boolean',d=>d.OriginalLegacyWhelps=[true]],['object',d=>d.OriginalLegacyWhelps=[{}]],
 ['whelp-4097',d=>d.OriginalLegacyWhelps=['x'.repeat(4097)]],['monster-4097',d=>d.OriginalLegacyMonster='x'.repeat(4097)],
 ['whelp-C0',d=>d.OriginalLegacyWhelps=['preserve\u0001me']],['monster-DEL',d=>d.OriginalLegacyMonster='preserve\u007fme'],
 ['array-2001',d=>d.OriginalLegacyWhelps=Array(2001).fill('retained')]
];
for(const [label,mutate] of rejects)test('F2 '+label+' rejected before any row with exact approval/archive',async t=>{
 const f=setup(t),s=baseState();mutate(s.deckRecord);const b=await pack(s),archive=Buffer.from(b.e.archive),original=structuredClone(b.p);
 await assert.rejects(f.profiles.importApprovedLegacy(b.p,b.a,b.e),/invalid_legacy_string|legacy_list_capacity/);
 for(const ns of ['accounts','migration','matches','receipts'])assert.equal(f.store.entries(ns).length,0,ns);
 assert.deepEqual(b.p,original);assert.deepEqual(Buffer.from(b.e.archive),archive);
});
for(const nullList of [false,true])test('F2 native nulls and exact UTF16/list bounds '+nullList,async t=>{
 const f=setup(t),s=baseState();s.deckRecord.OriginalLegacyMonster='m'.repeat(4096);
 s.deckRecord.OriginalLegacyWhelps=nullList?null:[null,'😀'.repeat(2048),'\u0085',...Array(1997).fill('')];
 const b=await pack(s);await f.profiles.importApprovedLegacy(b.p,b.a,b.e);
 const d=f.profiles.read({id:b.p.userId,expiresAt:999999},{}).legacyRecognition.selections.deckRecord;
 assert.deepEqual(d,s.deckRecord);
});
test('v1 exact historical stable JSON hash stays unchanged for native fixture',async()=>{
 const p={"schema":1,"source":"owner-approved-legacy","userId":"ugs:FictionalLegacyUser","profileId":"b55694fb9fdf494c97b9ea74fc4f56f0","sourceRevision":4,"archiveSha256":"6eba8cc898a18be63f53df28f4267f0b60ca145b09483cb11898e542a52c63c3","archiveBytes":24411,"catalogueSha256":"bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399","baseline":{"trophies":5,"highestTrophies":5,"earthkens":143,"sunkens":107,"earnedSaturnkens":0,"revision":4,"inventory":{"characterIds":["arboreo","cael","guarda-veterano"],"abilityAccess":{"unrestricted":false,"entries":[{"characterId":"arboreo","abilityIds":["arboreo-bosque-cerrado","arboreo-corazon-ancestral","arboreo-corteza-renovada"]},{"characterId":"cael","abilityIds":["cael-hojas-tenaces","cael-mandato-de-raiz-madre","cael-savia-dorada"]},{"characterId":"guarda-veterano","abilityIds":["guarda-veterano-corteza-compartida","guarda-veterano-vinculo-profundo","guarda-veterano-zarza-despierta"]}]}},"progress":{"level":12,"experience":99,"unlocks":["road:old-unlock","map.fixture"],"completedMatches":["match:old-2","match:old-1"]}}};
 const old="31f04e4f26b83b9130a4c7bd849b9b1be74614960825adfd046a4374bbdb865d";
 assert.equal(p.schema,1);assert.equal(await legacyProposalHash(p),old);assert.equal(sha(JSON.stringify(stable(p))),old);
});
