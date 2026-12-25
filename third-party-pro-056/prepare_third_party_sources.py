"""Reproduce the exact public third-party source/notice archive, no proprietary code."""
import hashlib, io, json, pathlib, re, subprocess, tarfile, tempfile, urllib.request, zipfile
import zstandard
LOCK=pathlib.Path(__file__).with_name('third-party-source-lock.json')
lock=json.loads(LOCK.read_text())
OUT=pathlib.Path('source-dist')
ROOT=OUT/'third-party-sources'
LIC=OUT/'third-party-licenses'
for d in (ROOT,LIC): d.mkdir(parents=True,exist_ok=True)
def digest(b):return hashlib.sha256(b).hexdigest()
def get(urls,expected=None,maximum=160_000_000):
    errors=[]
    for url in urls:
        assert url.startswith('https://')
        try:
            req=urllib.request.Request(url,headers={'User-Agent':'MyMiniCNC third-party source archive'})
            with urllib.request.urlopen(req,timeout=75) as f: b=f.read(maximum+1)
            if len(b)>maximum or (expected and digest(b)!=expected): raise ValueError('size or hash mismatch')
            return b
        except Exception as e: errors.append(f'{url}: {type(e).__name__}: {e}')
    raise RuntimeError('\n'.join(errors))
def write(root,rel,b):
    rel=pathlib.PurePosixPath(rel)
    assert not rel.is_absolute() and '..' not in rel.parts
    p=root.joinpath(*rel.parts);p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(b)
def conda_metadata(data):
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        ns=[n for n in z.namelist() if n.endswith('.tar.zst')]
        assert len(ns)>=1
        for n in ns:
            with z.open(n) as c,zstandard.ZstdDecompressor().stream_reader(c) as r,tarfile.open(fileobj=r,mode='r|') as t:
                for m in t:
                    name=m.name.removeprefix('./')
                    if m.isfile() and m.size<10_000_000 and name.startswith(('info/licenses/','info/recipe/','info/about.json','info/index.json')):
                        yield name,t.extractfile(m).read()
def tar_licenses(data, expected):
    with tarfile.open(fileobj=io.BytesIO(data),mode='r:*') as t:
        for m in t:
            if m.isfile() and pathlib.PurePosixPath(m.name).name in expected and m.size<2_000_000:
                yield pathlib.PurePosixPath(m.name).name,t.extractfile(m).read()
def git_archive(spec):
    with tempfile.TemporaryDirectory() as tmp:
        subprocess.run(['git','init','-q',tmp],check=True)
        subprocess.run(['git','-C',tmp,'fetch','--depth=1',spec['repo'],spec['commit']],check=True,timeout=180)
        assert subprocess.check_output(['git','-C',tmp,'rev-parse','FETCH_HEAD'],text=True).strip()==spec['commit']
        return subprocess.check_output(['git','-C',tmp,'archive','--format=tar.gz','--prefix='+spec['name']+'/',spec['commit']],timeout=180)
for pkg,v in lock['packages'].items():
    assert pkg.startswith('win-64/')
    name=pkg.split('/')[1].removesuffix('.conda')
    archive=get([v['url']],v['sha256'])
    lic_count=0
    for n,b in conda_metadata(archive):
        write(ROOT,'recipes/'+name+'/'+n,b)
        if n.startswith('info/licenses/'):
            write(LIC,name+'/'+n.removeprefix('info/licenses/'),b);lic_count+=1
    assert lic_count, name
    for i,src in enumerate(v['sources']):
        b=get(src['urls'],src['sha256'])
        write(ROOT,'original/'+name+'/'+str(i)+'-'+src['basename'],b)
    print('VERIFIED',name,'licenses',lic_count,'source archives',len(v['sources']),flush=True)
for spec in lock['native_sources']:
    b=get([spec['url']],spec['sha256'])
    write(ROOT,'native/'+spec['name'],b)
    if spec['name'].startswith('OCCT-'):
        expected={'LICENSE_LGPL_21.txt','OCCT_LGPL_EXCEPTION.txt'}
        found=dict(tar_licenses(b,expected));assert set(found)==expected
        for n,v in found.items():write(LIC,'OCCT-7.9.3/'+n,v)
    print('VERIFIED native',spec['name'],flush=True)
for spec in lock['git_sources']:
    b=git_archive(spec)
    write(ROOT,'native/'+spec['name']+'.tar.gz',b)
    if spec['name'].startswith('OCP-7.9.3.1-config'):
        found=dict(tar_licenses(b,{'LICENSE'}));assert 'LICENSE' in found
        write(LIC,'OCP-7.9.3.1/LICENSE',found['LICENSE'])
    print('VERIFIED source commit',spec['commit'],flush=True)
# Python official embedded distribution, source available at python.org.
b=get(['https://www.python.org/ftp/python/3.14.9/python-3.14.9-embed-amd64.zip'],'3c01d7cfc666f746a6f064f60fb2156ab0ec464d3d738ab796371a46a9bb24a2',20_000_000)
with zipfile.ZipFile(io.BytesIO(b)) as z: write(LIC,'CPython-3.14.9/LICENSE.txt',z.read('LICENSE.txt'))
# Header-only attribution: public license files from official version-tag repos.
# These license texts (not binary artifacts) cover the included interfaces.
headers=[
 ('pybind11','https://github.com/pybind/pybind11.git','v2.13.6','LICENSE'),
 ('fmt','https://github.com/fmtlib/fmt.git','12.1.0','LICENSE'),
 ('rapidjson','https://github.com/Tencent/rapidjson.git','v1.1.0','license.txt')]
for name,repo,tag,license_name in headers:
    with tempfile.TemporaryDirectory() as tmp:
        subprocess.run(['git','init','-q',tmp],check=True)
        subprocess.run(['git','-C',tmp,'fetch','--depth=1',repo,'refs/tags/'+tag],check=True,timeout=120)
        commit=subprocess.check_output(['git','-C',tmp,'rev-parse','FETCH_HEAD^{commit}'],text=True).strip()
        b=subprocess.check_output(['git','-C',tmp,'show',commit+':'+license_name])
        write(LIC,name+'/'+license_name,b)
        write(ROOT,'header-licenses/'+name+'-reference.txt',f'{repo}\nReference tag: {tag}\nCommit: {commit}\nLicense attribution reference, not a claim of exact header build provenance.\n'.encode())
# Preserve package recipes, exact source URLs and version-bound notices.
write(ROOT,'third-party-source-lock.json',LOCK.read_bytes());write(LIC,'third-party-source-lock.json',LOCK.read_bytes())
README='''MyMiniCNC Studio PRO 0.5.6 — corresponding third-party source materials
This is a source/notice archive, not an installer and not the MyMiniCNC program.
The STEP runtime uses independent CPython 3.14.9, CadQuery/OCP 7.9.3.1 and
Open CASCADE Technology 7.9.3, which remain subject to their own licenses.
Exact OCP generated Windows sources and exact upstream build recipe are supplied,
including the OCCT build patch. The wheel uses delvewheel DLL name mangling and
import-table changes. The audited original conda packages' source archives and
recipes/patches are provided. Original package URLs and hashes are in the lock.
FreeImage is provided under the FreeImage Public License option; Freetype under
the Freetype License option; LibRaw under LGPL 2.1; OCCT under LGPL 2.1 with the
Open CASCADE exception. These terms and modification/replacement rights are not
restricted by the MyMiniCNC license. No proprietary MyMiniCNC sources, licensed
Microsoft binaries, or purchase/license data appear in this source archive.
CPython source: https://www.python.org/downloads/release/python-3149/
The Microsoft runtime is separate proprietary code, source is not provided.
'''
write(ROOT,'README.txt',README.encode())
# Include all notice files in source archive as well.
for p in LIC.rglob('*'):
    if p.is_file():write(ROOT,'licenses/'+str(p.relative_to(LIC)).replace('\\','/'),p.read_bytes())
def ziptree(path,root):
    with zipfile.ZipFile(path,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=5) as z:
        for p in sorted(root.rglob('*')):
            if p.is_file():z.write(p,str(p.relative_to(root)).replace('\\','/'))
    return hashlib.sha256(path.read_bytes()).hexdigest()
source=OUT/'MyMiniCNC-PRO-0.5.6-third-party-sources.zip'
notice=OUT/'MyMiniCNC-PRO-0.5.6-third-party-licenses.zip'
hs=ziptree(source,ROOT);hl=ziptree(notice,LIC)
(OUT/'SHA256SUMS.txt').write_text(f'{hs}  {source.name}\n{hl}  {notice.name}\n')
print((OUT/'SHA256SUMS.txt').read_text(),flush=True)
