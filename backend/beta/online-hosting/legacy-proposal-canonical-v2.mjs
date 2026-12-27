// Versioned binary contract for private schema2 approvals only. No JSON number spelling.
export function legacyProposalCanonicalV2(value){
  const out=Array.from('eronya-legacy-proposal-v2\n',c=>c.charCodeAt(0));
  const count=n=>{if(!Number.isInteger(n)||n<0||n>0xffffffff)throw Error('legacy_canonical_capacity');out.push(n>>>24,(n>>>16)&255,(n>>>8)&255,n&255);};
  const string=s=>{out.push(115);count(s.length);for(let i=0;i<s.length;i++){const unit=s.charCodeAt(i);out.push(unit>>>8,unit&255);}};
  function write(v){
    if(v===null){out.push(110);return;}
    if(typeof v==='boolean'){out.push(v?116:102);return;}
    if(typeof v==='number'){
      if(!Number.isFinite(v)||Number.isInteger(v)&&!Number.isSafeInteger(v))throw Error('legacy_number_not_js_safe');
      out.push(100);const buffer=new ArrayBuffer(8);new DataView(buffer).setFloat64(0,v===0?0:v,false);
      for(const b of new Uint8Array(buffer))out.push(b);return;
    }
    if(typeof v==='string'){string(v);return;}
    if(Array.isArray(v)){out.push(97);count(v.length);for(const item of v)write(item);return;}
    if(v&&typeof v==='object'&&(Object.getPrototypeOf(v)===Object.prototype||Object.getPrototypeOf(v)===null)){
      const keys=Object.keys(v).sort();out.push(111);count(keys.length);for(const key of keys){string(key);write(v[key]);}return;
    }
    throw Error('unsupported_legacy_canonical_type');
  }
  write(value);return Uint8Array.from(out);
}
