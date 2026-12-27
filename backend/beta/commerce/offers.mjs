import { CommerceFault } from './common.mjs';

// Server-owned, approved cosmetic prices. No client price, RNG or local balance.
export const premiumMapOffers = new Map([
  ['map.lounge', Object.freeze({ price: 20, entitlement: 'map:lounge' })],
  ['map.casino-night', Object.freeze({ price: 20, entitlement: 'map:casino-night' })]
]);

export function spendInput(body, offers) {
  if (!body || typeof body !== 'object' || Array.isArray(body) ||
      Object.keys(body).sort().join(',') !== 'offerId,requestId' ||
      typeof body.requestId !== 'string' || !/^[a-zA-Z0-9_-]{16,100}$/.test(body.requestId) ||
      typeof body.offerId !== 'string' || !offers.has(body.offerId))
    throw new CommerceFault(400, 'invalid_spend');
  return body;
}

export function linkedAccount(principal) {
  if (principal?.commerceLinked !== true) throw new CommerceFault(403, 'linked_account_required');
}
