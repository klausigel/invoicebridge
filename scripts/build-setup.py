# SPDX-License-Identifier: AGPL-3.0-or-later
"""Build a user-level Windows launcher around the verified Haßfa MSI."""
import hashlib,os,subprocess,tempfile,shutil,zipfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
private=Path(os.environ['LOCALAPPDATA'])/'KIG/InvoiceBridge-Paketbau'
msi=private/'build/Hassfa120/InvoiceBridge-Hassfa-1.2.0-win-x64.msi'
dest=private/'Setup120'
source=root/'desktop/Setup.cs'
def digest(path):
    with path.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest().upper()
if __name__=='__main__':
    if private.resolve()!=private or private.resolve().is_relative_to(root):raise ValueError('Unsafe output directory')
    code=source.read_text(encoding='utf-8-sig')
    if not msi.is_file() or 'const long MsiSize = 0;' in code:
        raise ValueError('No reviewed customer MSI bound to this release')
    if 'MsiHash = "'+digest(msi)+'"' not in code or 'MsiSize = '+str(msi.stat().st_size)+';' not in code:
        raise ValueError('MSI does not match the reviewed release')
    with tempfile.TemporaryDirectory(dir=private) as td:
        tmp=Path(td)
        bundle=tmp/'Setup.exe'
        license_zip=tmp/'Setup-Quellen.zip'
        with zipfile.ZipFile(license_zip,'x',zipfile.ZIP_DEFLATED) as z:
            for name in ['LICENSE','desktop/Setup.cs','desktop/wwwroot/InvoiceBridge.ico','desktop/wwwroot/InvoiceBridge.png','scripts/build-setup.py','scripts/invoicebridge-icon.py']:
                z.write(root/name,name)
            z.writestr('README.txt','Build with Python 3.11 and Windows .NET Framework 4.8 csc.exe using scripts/build-setup.py. The MSI is a separate payload. Its matching source is in Quellen-und-Lizenzen.zip in the installation directory. For your own build, supply your own MSI and update MsiHash, MsiSize and the local paths. Never publish private profile data.')
        csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        subprocess.run([csc,'/nologo','/target:winexe','/platform:x64','/optimize+','/define:IB_SETUP',
            '/codepage:65001','/out:'+str(bundle),'/win32icon:desktop/wwwroot/InvoiceBridge.ico',
            '/resource:desktop/wwwroot/InvoiceBridge.png,Logo','/resource:'+str(license_zip)+',Sources',
            '/reference:System.Net.Http.dll',source],cwd=root,check=True)
        with bundle.open('ab') as out,msi.open('rb') as src:shutil.copyfileobj(src,out,1024*1024)
        dest.mkdir()
        bundle.rename(dest/'Setup.exe')
        print('Setup SHA256',digest(dest/'Setup.exe'))
