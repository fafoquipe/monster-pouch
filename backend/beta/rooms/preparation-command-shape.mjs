// Structural admission only. Semantic legality is decided by the C# authority.
const kinds=new Set(['buy','buy-place','reroll','upgrade','choose','trick','place','store','sell']);
const fields=new Set(['kind','unit','slot','index','x','y','bench','sourceBench']);
export function validPreparationCommand(value){
  return value!==null&&typeof value==='object'&&!Array.isArray(value)&&Object.keys(value).every(k=>fields.has(k))&&
    kinds.has(value.kind)&&(value.unit==null||typeof value.unit==='string'&&/^[A-Za-z0-9_-]{1,64}$/.test(value.unit))&&
    ['slot','index','x','y'].every(k=>!(k in value)||Number.isSafeInteger(value[k])&&value[k]>=-2147483648&&value[k]<=2147483647)&&
    ['bench','sourceBench'].every(k=>!(k in value)||typeof value[k]==='boolean');
}
