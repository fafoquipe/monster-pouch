import { join } from 'node:path';
import { writeFileSync } from 'node:fs';
import { CommerceLedger } from '../ledger.mjs';
import { CommerceService } from '../service.mjs';
import { accountBinding, PACKAGE_NAME } from '../common.mjs';
const [dir, mode] = process.argv.slice(2);
const principal = { verified: true, commerceLinked: true, issuer: 'https://identity.example', subject: 'player-a' };
const ledger = new CommerceLedger({ path: join(dir, 'wallet.sqlite'), encryptionKey: Buffer.alloc(32, 9) });
const play = { get: async () => ({
  obfuscatedExternalAccountId: accountBinding(principal), purchaseStateContext: { purchaseState: 'PURCHASED' },
  productLineItem: [{ productId: 'moe.saturn.40', productOfferDetails: {
    quantity: 1, refundableQuantity: 1, consumptionState: 'CONSUMPTION_STATE_YET_TO_BE_CONSUMED' } }]
}), consume: async () => {
  if (mode === 'after-consume') writeFileSync(join(dir, 'remote-consumed'), 'yes');
  process.exit(91); // Deliberately no close: exercise real WAL crash recovery.
} };
const service = new CommerceService({ ledger, products: new Map([['moe.saturn.40', 40]]), play, enabled: true, authoritativeSpendingReady: true });
await service.verify(principal, { packageName: PACKAGE_NAME, productId: 'moe.saturn.40', purchaseToken: 'purchase-token' });
