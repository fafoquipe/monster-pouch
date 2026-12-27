import { workerData, parentPort } from 'node:worker_threads';
import { CommerceLedger } from '../ledger.mjs';
import { premiumMapOffers } from '../offers.mjs';
const ledger=new CommerceLedger({path:workerData.path,encryptionKey:Buffer.alloc(32,9)});
parentPort.postMessage('ready');
while(Atomics.load(new Int32Array(workerData.barrier),0)<2)
  Atomics.wait(new Int32Array(workerData.barrier),0,1,5000);
try{
  const offer=premiumMapOffers.get(workerData.offerId);
  parentPort.postMessage(ledger.spend({...workerData,price:offer.price,entitlement:offer.entitlement,now:Date.now()}));
}catch(error){parentPort.postMessage({error:error.code??'test-failure'});}
finally{ledger.close();}
