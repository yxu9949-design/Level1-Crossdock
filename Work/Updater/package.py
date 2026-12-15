"""Build an immutable release. Usage: python package.py game.zip previous.zip v0.2.2 202 out
Input game.zip is a complete Windows-HDRP + 实体模型 tree WITHOUT user data.
Run on the signing account with Python 3.10+, cryptography and PowerShell 7.
Never replace a previous release's assets: old catalogs can refer to them.
"""
from pathlib import Path
import base64,gzip,hashlib,json,os,re,struct,subprocess,sys,zipfile
import xml.etree.ElementTree as ET
from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.asymmetric import rsa,padding
HERE=Path(__file__).resolve().parent
BS=262144
def sha(data):return hashlib.sha256(data).hexdigest()
def verify(raw):
    root=ET.parse(HERE/'public.xml')
    def number(n):return int.from_bytes(base64.b64decode(root.findtext(n)),'big')
    pub=rsa.RSAPublicNumbers(number('Exponent'),number('Modulus')).public_key()
    pub.verify(raw[:384],raw[384:],padding.PKCS1v15(),hashes.SHA256())
    result=json.loads(raw[384:])
    assert result['product']=='Crossdock-1497699263-win64-v1' and result['block']==BS
    return result
def chunks(buf):
    for i in range(0,len(buf),BS):
        blob=buf[i:i+BS]
        yield sha(blob),blob
def names(z):
    res=[]
    for item in z.infolist():
        name=item.filename
        if name in ('更新游戏.exe','update.dat') or item.is_dir():continue
        assert name.startswith(('Windows-HDRP/','实体模型/')) and all(x not in ('','.','..') and x.rstrip('. ')==x for x in name.split('/')),name
        assert not set(name)&set(':"|\\*?<>') and not name.lower().endswith(('.key','.log','.pdb','.pem','.pfx','.ps1','.bat','.cmd','.py','.cs','.dmp','.bak','.lnk','.vbs','.js'))
        assert 'donotship' not in name.lower()
        res.append(name)
    assert len(set(n.casefold() for n in res))==len(res)
    assert all(n in res for n in ('Windows-HDRP/Level0.exe','Windows-HDRP/UnityPlayer.dll','Windows-HDRP/Level0_Data/Managed/Assembly-CSharp.dll'))
    return res
def run(game,previous,tag,build,out):
    assert re.fullmatch(r'v[0-9]+\.[0-9]+\.[0-9]+',tag) and build>=201
    out=Path(out).resolve()
    out.mkdir(parents=True,exist_ok=True)
    assert not list(out.iterdir())
    target=out/'Crossdock-Win64.zip'
    tmp=out.parent/('build-'+tag);tmp.mkdir(exist_ok=True);assert not list(tmp.iterdir())
    exe=tmp/'更新游戏.exe'
    ps=[os.environ.get('CROSSDOCK_PWSH','pwsh.exe'),'-NoProfile','-NonInteractive','-File']
    subprocess.run(ps+[HERE/'Build.ps1','-Out',exe],check=True)
    old=set(); inherited={};gone={}
    with zipfile.ZipFile(previous) as z:
        if 'update.dat' in z.namelist():
            last=verify(z.read('update.dat'));assert last['build']<build and last['tag']!=tag
            old={h for row in last['files'] for h in row['pieces']}
            inherited=last['locations'];gone=last['obsolete']
            for f in last['files']:gone[f['name']]=f['sha']
        else:
            assert build==201 and sha(Path(previous).read_bytes())=='749934d3cfbbe9ac29cb71790683f6dccf9f6de9205c6b959b9429a26303b48a'
            for n in names(z):
                b=z.read(n);old.update(h for h,_ in chunks(b));gone[n]=sha(b)
    files=[];loc={};pack=bytearray();pending=[];number=0
    def flush():
        nonlocal number
        if not pack:return
        blob=gzip.compress(bytes(pack),compresslevel=6,mtime=0)
        key='blocks-%04d.dat'%number;number+=1
        (out/key).write_bytes(blob)
        ref=dict(tag=tag,name=key,size=len(blob),sha=sha(blob))
        for h in pending:loc[h]=ref
        pending.clear();pack.clear()
    def add(n,b,dst):
        gone.pop(n,None)
        dst.writestr(n,b)
        info=dst.getinfo(n)
        assert info.compress_type==8 and len(b)<2000000000
        pieces=[]
        for digest,block in chunks(b):
            pieces.append(digest)
            if digest in inherited:loc[digest]=inherited[digest]
            elif digest not in old and digest not in loc and digest not in pending:
                if len(pack)+len(block)+36>8*1024*1024:flush()
                pending.append(digest);pack.extend(bytes.fromhex(digest)+struct.pack('<I',len(block))+block)
        files.append(dict(name=n,size=len(b),sha=sha(b),pieces=pieces,offset=info.header_offset+30+len(n.encode('utf8')),compressed=info.compress_size))
    with zipfile.ZipFile(game) as src,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED,compresslevel=3) as dst:
        for n in names(src):
            if n!='Windows-HDRP/更新说明.txt':add(n,src.read(n),dst)
        flush()
        add('Windows-HDRP/更新说明.txt',(HERE/'使用说明.txt').read_text(encoding='utf8').replace('\n','\r\n').encode('utf-8-sig'),dst)
        flush()
        catalog=dict(product='Crossdock-1497699263-win64-v1',tag=tag,build=build,block=BS,files=files,locations=loc,obsolete=gone)
        body=tmp/'catalog.json';body.write_text(json.dumps(catalog,ensure_ascii=False,separators=(',',':')),encoding='utf8')
        manifest=out/'update.dat'
        subprocess.run(ps+[HERE/'Sign.ps1','-Manifest',body,'-Destination',manifest],check=True)
        assert verify(manifest.read_bytes())==catalog
        dst.write(exe,exe.name);dst.write(manifest,manifest.name)
    with zipfile.ZipFile(out/'Crossdock-Updater.zip','x',zipfile.ZIP_DEFLATED) as z:
        z.write(exe,exe.name)
    import zlib
    with target.open('rb') as raw,zipfile.ZipFile(target) as z:
        assert z.testzip() is None
        for f in files:
            raw.seek(f['offset']);assert sha(zlib.decompress(raw.read(f['compressed']),-15))==f['sha']
    print('Files',len(files),'delta packs',number,'new block count',len([k for k,v in loc.items() if v['tag']==tag]))
    for f in sorted(out.iterdir()):print(f.name,f.stat().st_size,sha(f.read_bytes()))
if __name__=='__main__':
    if not __debug__:raise RuntimeError('Checks must not be disabled')
    a,b,tag,num,out=sys.argv[1:];run(a,b,tag,int(num),out)
