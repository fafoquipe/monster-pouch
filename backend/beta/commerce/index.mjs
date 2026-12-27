import { fileURLToPath } from 'node:url';
import { loadProducts } from './common.mjs';
import { GooglePlayAdapter } from './google-play.mjs';
import { CommerceLedger } from './ledger.mjs';
import { CommerceService } from './service.mjs';
import { createCommerceHandler } from './http.mjs';

// Composition for an existing HTTPS host. Does not listen, deploy, mint credentials,
// or pretend to provide the identity verifier, deployment or background scheduler.
export function createCommerceModule({ databasePath, encryptionKey, authenticate, accessTokenProvider,
  cataloguePath = fileURLToPath(new URL('../../../Assets/resources/MonsterPouch/Economy/SaturnProducts.json', import.meta.url)),
  enabled = false, authoritativeSpendingReady = false, allowTestPurchases = false, requireTestPurchases = false, testAccountBindings = [] } = {}) {
  if (typeof authenticate !== 'function') throw new Error('verified_authenticator_required');
  const products = loadProducts(cataloguePath);
  const play = new GooglePlayAdapter({ accessTokenProvider });
  const ledger = new CommerceLedger({ path: databasePath, encryptionKey });
  const service = new CommerceService({ ledger, products, play, enabled, authoritativeSpendingReady, allowTestPurchases, requireTestPurchases, testAccountBindings });
  const handle = createCommerceHandler({ service, authenticate });
  return { handle, service, close: () => ledger.close() };
}
