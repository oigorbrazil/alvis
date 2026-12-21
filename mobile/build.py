"""Build the native Android client with JDK 21, Android SDK 35 and ZXing Core."""
from pathlib import Path
import hashlib
import json
import os
import secrets
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import zipfile

HERE=Path(__file__).resolve().parent
ROOT=HERE.parent
ANDROID=HERE/'android'
SDK=Path(os.environ.get('ANDROID_HOME',Path.home()/'AppData/Local/OpusAgent-Android'))
JDK=Path(os.environ['JAVA_HOME'])/'bin'
TOOLS=SDK/'build-tools/35.0.0'
if not TOOLS.exists():
    TOOLS=SDK/'android-15'
PLATFORM=SDK/'platforms/android-35/android.jar'
if not PLATFORM.exists():
    PLATFORM=SDK/'android-35/android.jar'
KEYS=Path.home()/'.opus-android-signing'
KEYS.mkdir(exist_ok=True)
ZX=KEYS/'core-3.5.3.jar'
if not ZX.exists():
    urllib.request.urlretrieve('https://repo.maven.apache.org/maven2/com/google/zxing/core/3.5.3/core-3.5.3.jar', ZX)
if hashlib.sha256(ZX.read_bytes()).hexdigest()!='8d8064c1636fdaef7189dd9055c7d59950a8940a12f2293956446ec3c109fd82':
    sys.exit("Incorrect ZXing Core hash")
WS=KEYS/'nv-2.14.jar'
if not WS.exists():
    urllib.request.urlretrieve('https://repo.maven.apache.org/maven2/com/neovisionaries/nv-websocket-client/2.14/nv-websocket-client-2.14.jar', WS)
if hashlib.sha256(WS.read_bytes()).hexdigest()!='eed0fb6f5ef5db17d087039f1e829cfe827363b2863265258a96f0ed323313b7':
    sys.exit("Incorrect WebSocket client hash")
sys.path.insert(0,str(ROOT/'skills/coding/scripts'))
from connector_catalog import SERVICES, GROUPS


def run(*args):
    subprocess.run(list(map(str,args)),check=True)


def resources(tmp):
    res=tmp/'res'
    shutil.copytree(ANDROID/'res',res)
    for icon,path in json.loads((ANDROID/'glyphs.json').read_text()).items():
        fill="#ffffff" if icon.endswith("_on") else "#00000000"
        (res/'drawable'/('ic_'+icon+'.xml')).write_text(f"""<vector xmlns:android="http://schemas.android.com/apk/res/android"
            android:width="24dp" android:height="24dp" android:viewportWidth="24" android:viewportHeight="24">
            <path android:fillColor="{fill}" android:strokeWidth="1.5" android:strokeColor="#ffffff" android:strokeLineJoin="round"
                android:strokeLineCap="round" android:pathData="{path}"/></vector>""",encoding='utf8')
    assets=tmp/'assets'
    desktop=ROOT/'native-desktop'
    shutil.copytree(desktop/'ConnectorIcons',assets/'icons')
    shutil.copytree(desktop/'Fonts',assets/'fonts')
    config=json.loads((ROOT/'skills/coding/assets/opus-account.json').read_text(encoding='utf8'))
    if not config['key'].startswith('sb_publishable_') or not config['url'].startswith('https://'):
        sys.exit('Configure the public Alvis account service first')
    (assets/'account.json').write_text(json.dumps({k:config[k] for k in ('url','key')}))
    services=[]
    for id,(name,_,_,group,about,_,asks) in SERVICES.items():
        icon,=(assets/'icons').glob(id+'.*')
        services.append(dict(id=id,name=name,icon=icon.name,category=GROUPS[group],about=about,ask=asks[0]))
    (assets/'services.json').write_text(json.dumps(services),encoding='utf8')
    shutil.copy2(HERE/'NOTICES.txt',assets/'NOTICES.txt')
    aapt=TOOLS/'aapt2.exe'
    run(aapt,'compile','--dir',res,'-o',tmp/'resources.zip')
    run(aapt,'link','-o',tmp/'base.apk','-I',PLATFORM,'--manifest',ANDROID/'AndroidManifest.xml',
        '-A',assets,tmp/'resources.zip')


def build(tmp, dist):
    resources(tmp)
    classes=tmp/'classes'
    classes.mkdir()
    run(JDK/'javac.exe','--release','11','-encoding','UTF-8','-classpath',os.pathsep.join(map(str,[PLATFORM,ZX,WS])),
        '-d',classes,*ANDROID.glob('*.java'))
    run(JDK/'jar.exe','cf',tmp/'code.jar','-C',classes,'.')
    run(JDK/'java.exe','-cp',TOOLS/'lib/d8.jar','com.android.tools.r8.D8','--min-api','24',
        '--lib',PLATFORM,'--output',tmp,tmp/'code.jar',ZX,WS)
    # Rebuild both ZIP headers together before alignment (aapt2 and Python use different defaults).
    with zipfile.ZipFile(tmp/'base.apk') as base, zipfile.ZipFile(tmp/'code.apk','w') as apk:
        for item in base.infolist():
            apk.writestr(item.filename,base.read(item),compress_type=item.compress_type)
        apk.write(tmp/'classes.dex','classes.dex',compress_type=zipfile.ZIP_DEFLATED)
    run(TOOLS/'zipalign.exe','-f','4',tmp/'code.apk',tmp/'aligned.apk')
    store=KEYS/'local.p12'
    secret=KEYS/'password'
    if not store.exists():
        secret.write_text(secrets.token_hex(32))
        run(JDK/'keytool.exe','-genkeypair','-keystore',store,'-storepass:file',secret,'-alias','opus',
            '-keyalg','RSA','-keysize','3072','-validity','10000','-dname','CN=Alvis local')
    output=dist/'Alvis.apk'
    signer=[JDK/'java.exe','-jar',TOOLS/'lib/apksigner.jar']
    run(*signer,'sign','--ks',store,'--ks-pass','file:'+str(secret),'--out',output,tmp/'aligned.apk')
    run(*signer,'verify','--verbose',output)
    run(TOOLS/'zipalign.exe','-c','4',output)
    for name in ("Conectar celular.cmd","bridge.py","project_tools.py","pair.py","connect.py","internet.py","README.md","NOTICES.txt"):
        shutil.copy2(HERE/name,dist/name)
    with zipfile.ZipFile(dist/'Alvis-Mobile.zip','w',compression=zipfile.ZIP_DEFLATED) as package:
        for name in ("Alvis.apk","Conectar celular.cmd","bridge.py","project_tools.py","pair.py","connect.py","internet.py","README.md","NOTICES.txt"):
            package.write(dist/name,name)
    print(output,output.stat().st_size,'bytes')


if __name__=='__main__':
    sys.path.insert(0, str(ROOT / "tools"))
    from alvis_release import release
    with release("mobile") as stage, tempfile.TemporaryDirectory() as tmp:
        build(Path(tmp), stage)
