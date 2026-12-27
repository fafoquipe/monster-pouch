import {CommerceFault} from './common.mjs';
export const CANONICAL_COMMERCE='canonical-commerce:v1:';
export const CANONICAL_AUTHORITY='canonical-saturnkens-v1';
export function canonicalDebt(store,user){
  const key=CANONICAL_COMMERCE+'debt:'+user;
  if(!store.has('quota',key))return 0;
  const value=store.get('quota',key);
  if(!Number.isSafeInteger(value)||value<0)throw new CommerceFault(503,'canonical_commerce_corrupt');
  return value;
}
