import {MatchFault,CONTRACT} from '../rooms/match-lifecycle.mjs';
import {CanonicalProfiles} from './canonical-profile.mjs';
import {verifiedSkinChoices,validateReservationCosmetics} from './character-skin-entitlements.mjs';
import {CharacterSkinCommerce} from './character-skin-commerce.mjs';
import {CanonicalGeneralShop} from './canonical-general-shop.mjs';
import {CanonicalCases} from './canonical-cases.mjs';
import {CanonicalTrophyRoad} from './canonical-trophy-road.mjs';
const fail=code=>{throw new MatchFault(503,code);};
const json=JSON.stringify,copy=structuredClone;

// Ranked transport is the existing authenticated coordinator WSS. This is NOT a
// Unity Relay allocation, and never fabricates a Relay code or peer seat proof.
export function coordinatorMatchProviders(store,pins,{now=Date.now,generalShop,trophyRoad,victoryCases=false}={}){
  const profiles=new CanonicalProfiles(store,{now}),c=profiles.catalogue;
  const skins=new CharacterSkinCommerce(store,{profiles});
  const shop=generalShop?new CanonicalGeneralShop(store,{...generalShop,profiles}):null;
  const road=trophyRoad?new CanonicalTrophyRoad(store,{...trophyRoad,profiles}):null;
  const cases=victoryCases&&road?new CanonicalCases(road):null;
  if(pins.catalogueSha256!==c.catalogueSha256||pins.mechanicsVersion!==c.mechanicsVersion||pins.abilitySignature!==c.abilitySignature||pins.selectionLimit!==c.selectionLimit||pins.clockPolicy!=='bo5-clock-10ms-v1')fail('canonical_catalogue_pin_mismatch');
  function current(r){
    const m=store.get('matches',r?.matchId);
    if(!m||m.phase==='finished'||json(m.reservation)!==json(r))fail('canonical_reservation_required');
    return m;
  }
  return {
    transport:'coordinator-wss',
    enrollNewPlayer:(p,body)=>profiles.enroll(p,body),
    readProgress:(p,body)=>profiles.read(p,body),
    selectLoadout:(p,body)=>profiles.select(p,body),
    readCharacterSkins:(p,body)=>skins.read(p,body),
    purchaseCharacterSkin:(p,body)=>skins.purchase(p,body),
    ...(shop?{quoteGeneralShop:(p,body)=>shop.quote(p,body),purchaseGeneralShop:(p,body)=>shop.purchase(p,body)}:{}),
    ...(cases?{listCases:(p,body)=>cases.list(p,body),openCase:(p,body)=>cases.open(p,body)}:{}),
    ...(road?{readTrophyRoadClaims:(p,body)=>road.read(p,body),claimTrophyRoadReward:(p,body)=>road.claim(p,body)}:{}),
    assertAdmission:id=>{profiles.loadout(id);},
    // Synchronous: caller freezes this in the same transaction as both seats.
    reserveCosmetics:({reservation:r})=>{
      const loadouts=r.users.map(id=>profiles.loadout(id));
      return validateReservationCosmetics({schema:1,seats:r.users.map(id=>{
        const a=profiles.account(id);
        return {skins:verifiedSkinChoices(store,id,a,a.selectedLoadout.selection)};
      })},loadouts);
    },
    verifyReservation:async({reservation:r})=>{
      current(r);r.users.forEach(id=>profiles.loadout(id));
      return {...copy(r),transport:'coordinator-wss',allocationId:'coordinator-'+r.matchId,checkedAt:now()};
    },
    loadPreparation:async({reservation:r})=>{
      current(r);
      return {schema:1,loadouts:r.users.map(id=>profiles.loadout(id)),mechanicsVersion:c.mechanicsVersion,catalogueSha256:c.catalogueSha256,abilitySignature:c.abilitySignature,clockPolicy:pins.clockPolicy};
    },
    health:async({reservation:r})=>{
      current(r);
      const binding=store.get('bindings',r.matchId);
      if(binding?.transport!=='coordinator-wss'||binding.allocationId!=='coordinator-'+r.matchId||binding.epoch!==r.epoch)fail('canonical_transport_required');
      r.users.forEach(id=>profiles.account(id));
      // Hosted composition must also obtain a healthy service-only Runtime probe
      // before returning this dependency evidence to MatchLifecycle.
      return {...copy(r),contract:CONTRACT,checkedAt:now(),auth:true,coordinator:true,transport:true,simulation:true,ledger:true};
    }
  };
}
