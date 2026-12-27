import { Fault } from './coordinator.mjs';

// Read bytes incrementally. Reject before buffering an arbitrarily large body.
export async function boundedText(body, maxBytes) {
  if (!body) return '';
  const reader = body.getReader(), decoder = new TextDecoder('utf-8', {fatal:true});
  let bytes = 0, text = '';
  try {
    while (true) {
      const {done,value} = await reader.read();
      if (done) break;
      bytes += value.byteLength;
      if (bytes > maxBytes) { reader.cancel().catch(()=>{}); throw new Fault(413,'body_too_large'); }
      text += decoder.decode(value,{stream:true});
    }
    return text + decoder.decode();
  } catch (error) {
    if (error instanceof TypeError) throw new Fault(400,'invalid_utf8');
    throw error;
  } finally { reader.releaseLock(); }
}

// Bounded instance-local abuse protection; not a daily platform quota meter.
export class RequestLimiter {
  constructor({now=Date.now,windowMs=60_000,limit=120,maxKeys=256}={}) {
    Object.assign(this,{now,windowMs,limit,maxKeys}); this.entries=new Map();
  }
  take(key) {
    const now=this.now();
    for (const [id,entry] of this.entries) if(entry.until<=now) this.entries.delete(id);
    let entry=this.entries.get(key);
    if(!entry) {
      if(this.entries.size>=this.maxKeys) throw new Fault(429,'rate_limit_capacity');
      entry={until:now+this.windowMs,count:0};this.entries.set(key,entry);
    }
    if(entry.count>=this.limit) throw new Fault(429,'rate_limited');
    entry.count++;
  }
}
