"""Read-only APK size/ABI/CRC/gap audit. Does not build, rewrite or sign APKs.

Examples:
  python verify-apk-packaging.py game.apk --build-report build-report.json --check-crc --output audit.json
  python verify-apk-packaging.py compact.apk --baseline game.apk --require-identical-payload --check-crc --max-gap-bytes 1048576 --output compact-audit.json
Android apksigner and zipalign validation remain separate mandatory checks.
"""
import argparse
from collections import defaultdict
import hashlib,json,re,struct,zipfile
from pathlib import Path

def digest(path):
    with path.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def signature_entry(name):
    return bool(re.fullmatch(r'META-INF/(MANIFEST\.MF|[^/]+\.(SF|RSA|DSA|EC))',name,re.I))

def group(name):
    if name.startswith('assets/bin/Data/'):return 'UnityData'
    if name.startswith('lib/'):return 'Native'
    if name.lower().endswith(('.ogg','.mp3','.wav')):return 'StreamingAudio'
    return 'Other'

def audit(path,check_crc=False,payload_hashes=False):
    before=digest(path)
    categories=defaultdict(lambda:dict(entries=0,compressedBytes=0,uncompressedBytes=0))
    gaps=[];hashes={};negative=[];signing=0
    with zipfile.ZipFile(path) as z,path.open('rb') as f:
        items=sorted(z.infolist(),key=lambda i:i.header_offset)
        if z.start_dir>=24:
            f.seek(z.start_dir-24); tail=f.read(24)
            if tail[8:]==b'APK Sig Block 42':
                total=struct.unpack_from('<Q',tail)[0]+8
                if 32<=total<=z.start_dir:
                    f.seek(z.start_dir-total)
                    if struct.unpack('<Q',f.read(8))[0]==total-8:signing=total
        for idx,i in enumerate(items):
            if i.file_size>=0xffffffff or i.compress_size>=0xffffffff:
                raise ValueError('ZIP64 entry not supported by this Android APK audit')
            c=categories[group(i.filename)]
            c['entries']+=1;c['compressedBytes']+=i.compress_size;c['uncompressedBytes']+=i.file_size
            f.seek(i.header_offset);h=f.read(30)
            if h[:4]!=b'PK\x03\x04':raise ValueError('Invalid local header: '+i.filename)
            nl,xl=struct.unpack_from('<HH',h,26)
            end=i.header_offset+30+nl+xl+i.compress_size
            if i.flag_bits&8:
                f.seek(end);end+=16 if f.read(4)==b'PK\x07\x08' else 12
            nxt=items[idx+1].header_offset if idx+1<len(items) else z.start_dir-signing
            if nxt>end:gaps.append(dict(after=i.filename,offset=end,bytes=nxt-end))
            elif nxt<end:negative.append(i.filename)
            if payload_hashes or check_crc:
                with z.open(i) as entry:
                    if payload_hashes:
                        hashes[i.filename]=hashlib.file_digest(entry,'sha256').hexdigest()
                    else:
                        while entry.read(1024*1024):pass
        names=[i.filename for i in items]
        packed=sum(i.compress_size for i in items)
        result=dict(apk=str(path.resolve()),sha256=before,bytes=path.stat().st_size,
            entryCount=len(items),uniqueEntryNames=len(names)==len(set(names)),
            abis=sorted({n.split('/')[1] for n in names if n.startswith('lib/') and n.endswith('.so')}),
            compressedPayloadBytes=packed,overheadBytes=path.stat().st_size-packed,
            signingBlockBytes=signing,gapBytesExcludingSigningBlock=sum(x['bytes'] for x in gaps),gapCount=len(gaps),
            largestGaps=sorted(gaps,key=lambda x:-x['bytes'])[:12],overlappingEntries=negative,
            categories=dict(categories),crcChecked=check_crc or payload_hashes,signatureVerified=False,deviceTested=False)
    if digest(path)!=before:raise ValueError('APK changed during audit')
    return result,hashes

def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('apk',type=Path);ap.add_argument('--build-report',type=Path)
    ap.add_argument('--baseline',type=Path);ap.add_argument('--require-identical-payload',action='store_true')
    ap.add_argument('--check-crc',action='store_true');ap.add_argument('--max-gap-bytes',type=int)
    ap.add_argument('--output',type=Path,required=True)
    a=ap.parse_args()
    if a.require_identical_payload and not a.baseline:ap.error('--require-identical-payload needs --baseline')
    result,hashes=audit(a.apk,a.check_crc,a.require_identical_payload)
    checks=dict(uniqueNames=result['uniqueEntryNames'],arm64Only=result['abis']==['arm64-v8a'],
        noOverlappingEntries=not result['overlappingEntries'],within700MB=0<result['bytes']<=700_000_000)
    if a.build_report:
        report=json.loads(a.build_report.read_text(encoding='utf-8-sig'))
        checks.update(reportSucceeded=report.get('status')=='Succeeded',reportHashMatches=report.get('sha256')==result['sha256'],
                      reportSizeMatches=report.get('bytes')==result['bytes'])
    if a.max_gap_bytes is not None:checks['withinGapBudget']=result['gapBytesExcludingSigningBlock']<=a.max_gap_bytes
    if a.baseline:
        baseline,oldhashes=audit(a.baseline,a.check_crc,a.require_identical_payload)
        result['baseline']={k:v for k,v in baseline.items() if k not in ('largestGaps','overlappingEntries')}
        result['savedBytes']=baseline['bytes']-result['bytes']
        if a.require_identical_payload:
            old={n:h for n,h in oldhashes.items() if not signature_entry(n)}
            new={n:h for n,h in hashes.items() if not signature_entry(n)}
            changed=sorted(n for n in old.keys()|new.keys() if old.get(n)!=new.get(n))
            result['payloadDifferences']=changed;checks['identicalGamePayload']=not changed
    result['checks']=checks
    a.output.parent.mkdir(parents=True,exist_ok=True)
    a.output.write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
    print(json.dumps({k:v for k,v in result.items() if k not in ('baseline','largestGaps','categories')},indent=2))
    return 0 if all(checks.values()) else 1

if __name__=='__main__':raise SystemExit(main())
