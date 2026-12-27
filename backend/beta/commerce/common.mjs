import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';

export const PACKAGE_NAME = 'monsters_of_eronya.moe';
export class CommerceFault extends Error {
  constructor(status, code) { super(code); this.status = status; this.code = code; }
}
export const sha256 = value => createHash('sha256').update(value).digest('hex');
export function accountBinding(principal) {
  // Only the injected authenticator may construct this object, after token verification.
  if (principal?.verified !== true || ![principal.issuer, principal.subject].every(
    value => typeof value === 'string' && value.length >= 1 && value.length <= 512 && !value.includes('\0')))
    throw new CommerceFault(401, 'unauthorized');
  return sha256(`moe.google-play.account.v1\0${principal.issuer}\0${principal.subject}`);
}
export function loadProducts(path) {
  return parseProducts(JSON.parse(readFileSync(path, 'utf8')));
}
export function parseProducts(data) {
  const result = new Map();
  for (const product of data.Products ?? []) {
    if (!/^moe\.saturn\.[0-9]+$/.test(product.ProductId) || !Number.isSafeInteger(product.Saturnkens) ||
        product.Saturnkens <= 0 || product.Saturnkens > 100000 || result.has(product.ProductId))
      throw new Error('invalid_server_product_catalogue');
    result.set(product.ProductId, product.Saturnkens);
  }
  if (!result.size) throw new Error('empty_server_product_catalogue');
  return result;
}
export function receiptInput(body, products) {
  if (!body || typeof body !== 'object' || Array.isArray(body) ||
      Object.keys(body).sort().join(',') !== 'packageName,productId,purchaseToken' ||
      body.packageName !== PACKAGE_NAME || !products.has(body.productId) ||
      typeof body.purchaseToken !== 'string' || body.purchaseToken.length < 1 ||
      body.purchaseToken.length > 4096 || /[\x00-\x20\x7f]/.test(body.purchaseToken))
    throw new CommerceFault(400, 'invalid_receipt');
  return body;
}
