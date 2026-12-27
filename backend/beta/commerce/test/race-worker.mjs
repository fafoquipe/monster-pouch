import { workerData, parentPort } from 'node:worker_threads';
import { CommerceLedger } from '../ledger.mjs';
import { sha256 } from '../common.mjs';
const ledger = new CommerceLedger({ path: workerData.path, encryptionKey: Buffer.alloc(32, 9) });
parentPort.postMessage('ready');
Atomics.wait(new Int32Array(workerData.barrier), 0, 0, 5000);
try {
  const granted = ledger.credit({ id: sha256('raced-token'), account: workerData.account,
    product: 'moe.saturn.40', amount: 40, token: 'raced-token', now: Date.now() });
  parentPort.postMessage({ granted });
} catch (error) { parentPort.postMessage({ error: error.code ?? error.message }); }
finally { ledger.close(); }
