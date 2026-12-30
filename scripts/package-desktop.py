# SPDX-License-Identifier: AGPL-3.0-or-later
"""Build a per-user offline Windows installer. No private inputs before release approval."""
from pathlib import Path
import argparse, os
import hashlib, json, shutil, subprocess, uuid, xml.etree.ElementTree as ET
from zipfile import ZipFile, ZIP_DEFLATED

root = Path(__file__).resolve().parents[1]
tools = root / '.tools'
parser=argparse.ArgumentParser()
editions=parser.add_mutually_exclusive_group()
for name in ('pilot-test','hassfa-internal','hassfa-acceptance','hassfa'):
    editions.add_argument('--'+name,action='store_true')
args=parser.parse_args()
pilot=args.pilot_test
internal=args.hassfa_internal
acceptance=args.hassfa_acceptance
customer=args.hassfa or internal or acceptance

variant='Pilot140' if pilot else 'Neutral140'
folder='InvoiceBridge-Hassfa-Test' if pilot else 'InvoiceBridge'
title='InvoiceBridge - Haßfa TEST' if pilot else 'InvoiceBridge'
if customer:
    variant='HassfaInternal140' if internal else 'Hassfa140'
    folder='InvoiceBridge-Hassfa-Intern' if internal else 'InvoiceBridge-Hassfa'
    title='InvoiceBridge für Haßfa'+(' - INTERN TEST' if internal else '')
if acceptance:
    variant='HassfaAbnahme140'
    folder='InvoiceBridge-Hassfa-Abnahme'
    title='InvoiceBridge für Haßfa - ABNAHME'
# Never stage the customer payload or compiler intermediates inside the checkout.
private = Path(os.environ['LOCALAPPDATA'])/'KIG'/'InvoiceBridge-Paketbau' if args.hassfa or acceptance else None
work = private/'build'/variant if private else root / 'artifacts' / 'Windows140' / variant
if private and (not private.is_absolute() or private.resolve().is_relative_to(root)):
    raise ValueError('Privater Ausgabeordner erforderlich.')
pub = work / 'publish'
stage = work / 'staging'
version = ET.parse(root/'desktop/InvoiceBridge.Desktop.csproj').findtext('.//Version')
stem='InvoiceBridge-Hassfa-INTERN-TEST' if internal else 'InvoiceBridge-Hassfa-ABNAHME' if acceptance else folder.replace('-Test','-TEST')
target = work / (stem + '-' + version + '-win-x64.msi')
wix = root/'artifacts/Peter09'/'compiler/wix.exe'

def copy(src, dest):
    dest.parent.mkdir(parents=True, exist_ok=True)
    if src.is_dir():
        shutil.copytree(src, dest)
    else:
        shutil.copy2(src, dest)

def sha(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

def files(folder):
    return sorted(f for f in folder.rglob('*') if f.is_file())

def verify_rules():
    refs=tools/'redistribution-sources'
    license_file=root/'licenses/EN16931-EUPL-1.2.txt'
    if hashlib.sha256(license_file.read_bytes().replace(b'\r\n',b'\n')).hexdigest()!='fc22ec1dcd8bee4636a395fb332e2308cde870fb3fdc71a2e260b919877cdef5':
        raise ValueError('EUPL license mismatch')
    with ZipFile(tools/'Mustang-CLI-2.26.0.jar') as jar:
        for syntax,digest in [
            ('cii','1cd53cb8a84d38aedc82c0caede217da983a7934dd663f793a092fd66443c561'),
            ('ubl','bafada015efbc5248bf5e05ad2191e1d9833ef96e9dd5f4bce420a747342da85')]:
            source=refs/f'en16931-{syntax}-1.3.16.zip'
            if sha(source)!=digest: raise ValueError('EN16931 source mismatch')
            name=f'EN16931-{syntax.upper()}-validation.xslt'
            with ZipFile(source) as archive:
                entry,=[n for n in archive.namelist() if Path(n).name==name]
                if archive.read(entry).splitlines()!=jar.read('xslt/en16931schematron/'+name).splitlines():
                    raise ValueError('Embedded validation rules differ from supplied source')

def prepare():
    verify_rules()
    if internal:
        from hassfa_internal import publish
        publish(root,work,pub)
    elif args.hassfa or acceptance:
        # Only reachable after explicit review of BOTH build gates. MSBuild must
        # bind the exact approved file digest before accepting a customer seed.
        seed=private/'Abnahme'/'approved.json' if acceptance else private/'Peter'/'approved.json'
        if acceptance or args.hassfa:
            from hassfa_acceptance import validate
            try:
                if not (seed.parent/'freigabe.sha256').is_file(): raise ValueError()
                validate(private,seed)
            except Exception:
                parser.error('Paket gesperrt. Freigabe, Profil oder Briefkopf fehlt oder weicht ab.')
        if work.exists() or not seed.is_file() or seed.resolve()!=seed:
            raise ValueError('Freigabedatei oder freies Ausgabeverzeichnis fehlt.')
        work.mkdir(parents=True)
        subprocess.run(['dotnet','publish',root/'desktop/InvoiceBridge.Desktop.csproj',
            '-c','Release','-r','win-x64','--self-contained','true','-p:IncludeLocalInvoiceConfig=false',
            '-p:DebugType=None','-p:NuGetAudit=false','--source',root/'.packages',
            '--artifacts-path',work/'build','-p:HassfaEdition='+('Acceptance' if acceptance else 'Customer'),'-p:HassfaSeed='+str(seed),
            '-o',pub,'-v:q'],check=True,cwd=root)
    assembly=(pub/'InvoiceBridge.Desktop.dll').read_bytes()
    if (('InvoiceBridge für Haßfa - ABNAHME'.encode('utf-16le') in assembly) != acceptance):
        raise ValueError('Acceptance edition mismatch')
    if customer and (('InvoiceBridge für Haßfa - INTERN TEST'.encode('utf-16le') in assembly) != internal):
        raise ValueError('Customer edition mismatch')
    if (b'PilotTestProfile' in assembly) != pilot or (b'HassfaPackage' in assembly) != customer:
        raise ValueError('Wrong publish variant')
    if acceptance or args.hassfa:
        try:
            validate(private,seed)
            if seed.read_bytes() not in assembly: raise ValueError()
        except Exception:
            parser.error('Eingebettetes Profil stimmt nicht mit der Freigabe überein.')
    stage.mkdir()
    for f in files(pub):
        rel = f.relative_to(pub)
        if rel.parts[0]=='wwwroot' or f.suffix=='.dll' or f.name in (
            'InvoiceBatch.class','InvoiceBridge.Desktop.exe','InvoiceBridge.Desktop.deps.json','InvoiceBridge.Desktop.runtimeconfig.json'):
            copy(f,stage/rel)
    for name in ('InvoiceBridge.Desktop.exe','coreclr.dll','hostfxr.dll','wwwroot/index.html'):
        if not (stage/name).is_file(): raise FileNotFoundError(name)
    if not customer and not pilot:
        html=(stage/'wwwroot/index.html').read_text('utf-8')
        if '<title>InvoiceBridge</title>' not in html or 'hassfa' in html.casefold() or '>'+version+'<' not in html:
            raise ValueError('Neutral branding or version mismatch')
    if customer:
        index=stage/'wwwroot/index.html'
        html=index.read_text(encoding='utf-8')
        html=html.replace('<title>InvoiceBridge</title>','<title>'+title+'</title>').replace('InvoiceBridge<span class="vendor">',title+'<span class="vendor">')
        if acceptance:
            html=html.replace('<main class="shell">','<main class="shell"><p role="alert"><strong>Interne Abnahme · Ausgaben nicht versenden.</strong></p>')
        if internal:
            html=html.replace('<main class="shell">','<main class="shell"><p role="alert"><strong>INTERN TEST · Nur Musterrechnungen. Keine Ausgabe versenden.</strong></p>')
        if html.count(title)!=2 or 'Bis zu 50' not in html:raise ValueError('Missing branding')
        index.write_text(html,encoding='utf-8')
        (stage/'Erste-Schritte.txt').write_text(title+' '+version+' von KIG Software Solutions\n'+
            ('Interne Abnahme. Ausgaben nicht versenden.\n' if acceptance else 'Nur für synthetische Musterrechnungen. Keine Ausgabe versenden.\n' if internal else '')+
            'Im Startmenü „'+title+'“ öffnen. Bis zu 50 PDFs auswählen, prüfen und speichern.',encoding='utf-8-sig')
        if args.hassfa:copy(root/'desktop/Peter.txt',stage/'Erste-Schritte.txt')
    elif pilot:
        (stage/'Erste-Schritte.txt').write_text(title+' '+version+' von KIG Software Solutions\nNur für synthetische Musterrechnungen. Keine Ausgabe versenden.\nIm Startmenü InvoiceBridge - Haßfa TEST öffnen. PDF auswählen, prüfen und speichern.\nStandardziel im Benutzerordner unter InvoiceBridge-TEST\\Ausgabe.',encoding='utf-8-sig')
    else:
        copy(root/'desktop/Erste-Schritte.txt',stage/'Erste-Schritte.txt')
    copy(root/'LICENSE',stage/'LICENSE.txt')
    gs='ghostscript-10.08.0'
    for d in ('lib','Resource','iccprofiles'):
        copy(tools/gs/d,stage/'tools'/gs/d)
    for name in ('gswin64c.exe','gsdll64.dll'):
        copy(tools/gs/'bin'/name,stage/'tools'/gs/'bin'/name)
    java=tools/'temurin-jre21.0.13/jdk-21.0.13+9-jre'
    # Microsoft runtime components are supplied by Windows and the installed x64 Redistributable.
    excluded=('api-ms-*.dll','msvcp*.dll','vcruntime*.dll','ucrtbase.dll','concrt*.dll')
    shutil.copytree(java,stage/'tools/java',ignore=shutil.ignore_patterns(*excluded))
    for pattern in excluded:
        if any(stage.rglob(pattern)):raise ValueError('Unexpected runtime binary')
    for d in ('bin','config'):
        copy(tools/'verapdf'/d,stage/'tools/verapdf'/d)
    jar='Mustang-CLI-2.26.0.jar'
    copy(tools/jar,stage/'tools'/jar)
    frameworks=json.loads((pub/'InvoiceBridge.Desktop.runtimeconfig.json').read_text())['runtimeOptions']['includedFrameworks']
    with ZipFile(stage/'Quellen-und-Lizenzen.zip','x',ZIP_DEFLATED,compresslevel=3) as z:
        def add(src,name):
            if src.is_dir():
                for f in files(src): add(f,Path(name)/f.relative_to(src))
            elif src.suffix.lower() in ('.pdf','.pfx','.log','.key','.pem') or src.name.lower().startswith('appsettings'):
                raise ValueError('Unsafe source file')
            else: z.write(src,str(name))
        for name in ('LICENSE','THIRD-PARTY-NOTICES.md','licenses','global.json','NuGet.config','Kig.InvoiceBridge.csproj',
                     'packages.lock.json','desktop/wwwroot','desktop/InvoiceBatch.java','desktop/InvoiceBridge.Desktop.csproj','desktop/Erste-Schritte.txt','desktop/Peter.txt',
                     'server/PdfInvoiceAttachments.cs','server/wwwroot/site.css','server/wwwroot/uploads.js','scripts/package-desktop.py',
                     'scripts/invoicebridge-icon.py','scripts/test-hassfa-browser.cjs','scripts/test-csv.cjs','scripts/hassfa-negative.cjs'):
            add(root/name,name)
        if acceptance or args.hassfa:
            add(root/'scripts/hassfa_acceptance.py','scripts/hassfa_acceptance.py')
            add(root/'scripts/hassfa_internal.py','scripts/hassfa_internal.py')
        if internal:add(root/'scripts/hassfa_internal.py','scripts/hassfa_internal.py')
        if pilot or internal:add(root/'scripts/test-pilot.cjs','scripts/test-pilot.cjs')
        for f in (root/'desktop/Profiles').rglob('*.cs'):
            if customer or 'Hassfa' not in f.parts:add(f,f.relative_to(root))
        for folder in (root,root/'desktop'):
            for f in folder.glob('*.cs'):
                if (pilot or f.name!='PilotTestProfile.cs') and f.name!='Setup.cs':add(f,f.relative_to(root))
        for pkg in ('pdfpig/0.1.15','zugferd-csharp/18.0.1','zxing.net/0.16.11'):
            f=next((root/'.packages'/pkg).glob('*.nupkg'))
            add(f,'packages/'+f.name)
        for name in ('ghostscript-10.08.0.tar.xz','temurin21-sources.tar.gz'):
            add(tools/name,'sources/'+name)
        for f in (tools/'redistribution-sources').iterdir():
            if f.suffix in ('.jar','.zip','.pom'):add(f,'sources/'+f.name)
        z.writestr('Desktop-Ohne-Profil.txt',
            'Build the desktop application without private input, using the SDK from global.json.\n'
            'dotnet publish desktop/InvoiceBridge.Desktop.csproj -c Release -r win-x64 --self-contained true -p:IncludeLocalInvoiceConfig=false -o publish\n'
            'Copy the installed tools directory to publish/tools. Launch publish/InvoiceBridge.Desktop.exe.\n'
            'The private acceptance profile and approval are not needed for this neutral build.\n')
        for framework in frameworks:
            pkg=framework['name'].lower()+'.runtime.win-x64'
            directory=root/'.packages'/pkg/framework['version']
            for f in directory.iterdir():
                if f.name.lower().startswith(('license','third-party-notices')) or f.suffix=='.nuspec':
                    add(f,'licenses/dotnet/'+pkg+'/'+f.name)
        z.writestr('Desktop-Build.txt','InvoiceBridge Desktop '+version+' Windows x64\n'+
            '\n'.join(item['name']+' '+item['version'] for item in frameworks)+
            '\nDesktop build uses the self-contained Windows x64 runtime packs above instead of the legacy CLI runtime.\n'+
            'Windows x64 and the installed VC++ v14 x64 runtime supply the CRT libraries. Microsoft runtime DLLs omitted from Temurin.\n'+
            'Use .NET SDK per global.json. Restore the referenced NuGet packages. For the MSI, stage the vendor tools in .tools as in the repository.\n'+
            ('python scripts/package-desktop.py --hassfa-acceptance\n' if acceptance else 'python scripts/package-desktop.py --hassfa\n' if args.hassfa else 'python scripts/package-desktop.py --hassfa-internal\n' if internal else
            'dotnet publish desktop/InvoiceBridge.Desktop.csproj -c Release -r win-x64 --self-contained true -p:IncludeLocalInvoiceConfig=false -p:DebugType=None -p:PilotTest='+str(pilot)+' -o artifacts/Windows140/'+variant+'/publish\n'+
            'dotnet tool install wix --version 5.0.2 --tool-path artifacts/Peter09/compiler\npython scripts/package-desktop.py'+(' --pilot-test' if pilot else '')+'\n'))
    for f in files(stage):
        if f.name.lower() in ('appsettings.json','invoicebridge.json','source.json','output.json','approved.json') or f.suffix.lower() in ('.pdf','.csv','.msg','.log','.pdb','.pfx'):
            raise ValueError(f.name)
    (stage/'manifest.json').write_text(json.dumps({f.relative_to(stage).as_posix():sha(f) for f in files(stage)},indent=2))

def require_runtime(pkg):
    el=ET.SubElement
    checks=[]
    for i,name in enumerate(('msvcp140.dll','vcruntime140.dll','vcruntime140_1.dll')):
        key='IBCRT'+str(i)
        checks.append(key)
        prop=el(pkg,'Property',Id=key)
        search=el(prop,'DirectorySearch',Id='Dir'+key,Path='[System64Folder]',Depth='0')
        el(search,'FileSearch',Id='File'+key,Name=name,MinVersion='14.39.65535.65535')
    el(pkg,'Launch',Condition='Installed OR ('+' AND '.join(checks)+')',
       Message='Microsoft Visual C++ v14 (x64) fehlt oder ist zu alt. Bitte die aktuelle x64-Version ab 14.40 von Microsoft installieren und das Setup erneut öffnen. Hilfe: aka.ms/vs/17/release/vc_redist.x64.exe')

def build():
    if target.exists():raise FileExistsError(target)
    upgrade=uuid.UUID('0127BD28-98BD-4D0A-AFE0-8FE99CBEFE1E' if pilot else 'EB682FA5-50E7-417B-A7A6-837C58E6620A')
    if customer:
        upgrade=uuid.UUID('22CC4FF9-CFD7-4ACC-844D-63D5F1492C84' if internal else 'A07F0AA7-70EF-40DC-9A51-BFBF21D18933')
    if acceptance:upgrade=uuid.UUID('585587DA-E298-43D0-B760-8709C46D33DB')
    el=ET.SubElement
    top=ET.Element('Wix',xmlns='http://wixtoolset.org/schemas/v4/wxs')
    pkg=el(top,'Package',Name=title,Manufacturer='KIG Software Solutions',Codepage='1252',Language='1031',Version=version,
           UpgradeCode=str(upgrade),Scope='perUser',Compressed='yes',InstallerVersion='500')
    require_runtime(pkg)
    el(pkg,'MajorUpgrade',DowngradeErrorMessage='Es ist bereits eine neuere Version installiert.')
    el(pkg,'MediaTemplate',EmbedCab='yes',CompressionLevel='mszip',MaximumUncompressedMediaSize='1200')
    el(pkg,'Property',Id='ARPNOMODIFY',Value='1')
    icon=str(root/'desktop/wwwroot/InvoiceBridge.ico')
    el(pkg,'Icon',Id='Bridge.ico',SourceFile=icon)
    el(pkg,'Property',Id='ARPPRODUCTICON',Value='Bridge.ico')
    el(pkg,'Binary',Id='BrandIcon',SourceFile=icon)
    ui=el(pkg,'UI')
    el(ui,'TextStyle',Id='Heading',FaceName='Segoe UI',Size='15',Bold='yes',Red='8',Green='74',Blue='83')
    el(ui,'TextStyle',Id='NormalFont',FaceName='Segoe UI',Size='9')
    el(pkg,'Property',Id='DefaultUIFont',Value='NormalFont')
    dlg=el(ui,'Dialog',Id='WelcomeIB',Width='340',Height='172',Title='[ProductName] Setup')
    def control(id,kind,x,y,w,h,text,**kw):
        return el(dlg,'Control',Id=id,Type=kind,X=str(x),Y=str(y),Width=str(w),Height=str(h),Text=text,**kw)
    control('Logo','Icon',15,12,38,38,'BrandIcon',IconSize='32',FixedSize='yes')
    control('Product','Text',58,10,260,22,r'{\Heading}'+('InvoiceBridge für Haßfa' if customer else 'InvoiceBridge'))
    control('Vendor','Text',59,34,260,17,'von KIG Software Solutions')
    control('Version','Text',17,62,310,16,version+('   |   Interne Abnahme · bis zu 50 PDFs' if acceptance else '   |   INTERN TEST – nur für Musterrechnungen' if internal else '   |   Haßfa TEST – nur für Musterrechnungen' if pilot else '   |   Bis zu 50 PDFs' if customer else '   |   Windows x64'))
    control('Hint','Text',17,84,306,39,'Die App wird für dein Windows-Konto installiert. Öffne anschließend „'+title+'“ im Startmenü.')
    for id,x,label,value,flag in [('Install',157,'Installieren','Return','Default'),('Cancel',244,'Abbrechen','Exit','Cancel')]:
        button=control(id,'PushButton',x,133,78,23,label,**{flag:'yes'})
        el(button,'Publish',Event='EndDialog',Value=value,Condition='1')
    installUI=el(pkg,'InstallUISequence')
    adminUI=el(pkg,'AdminUISequence')
    el(installUI,'Show',Dialog='WelcomeIB',Before='ExecuteAction',Condition='NOT Installed AND UILevel >= 5')
    for id,exitType,message in (
        ('FatalError','error','Setup fehlgeschlagen. Prüfe den freien Speicherplatz und schließe InvoiceBridge vor dem nächsten Versuch.'),
        ('UserExit','cancel','Die Installation wurde abgebrochen.'),
        ('Exit','success','Setup abgeschlossen. Wenn du die App installiert hast, öffne „'+title+'“ im Startmenü.')):
        dlg=el(ui,'Dialog',Id=id,Width='340',Height='150',Title='[ProductName] Setup')
        control('Logo','Icon',15,12,38,38,'BrandIcon',IconSize='32',FixedSize='yes')
        control('Product','Text',58,10,260,22,r'{\Heading}'+('InvoiceBridge für Haßfa' if customer else 'InvoiceBridge'))
        control('Vendor','Text',59,34,260,17,'von KIG Software Solutions')
        control('Message','Text',17,63,306,40,message)
        el(control('Finish','PushButton',244,111,78,23,'Schließen',Default='yes',Cancel='yes'),'Publish',Event='EndDialog',Value='Return',Condition='1')
        for seq in (installUI,adminUI):
            el(seq,'Show',Dialog=id,OnExit=exitType,Condition='UILevel >= 5')
    dlg=el(ui,'Dialog',Id='FilesInUse',Width='340',Height='190',Title='[ProductName] Setup')
    control('Message','Text',17,12,306,32,'Schließe bitte die angezeigten Programme und wähle „Wiederholen“.')
    el(dlg,'Control',Id='List',Type='ListBox',X='17',Y='46',Width='306',Height='92',Property='FileInUseProcess')
    for action,label,x in [('Retry','Wiederholen',57),('Ignore','Ignorieren',147),('Exit','Abbrechen',237)]:
        btn=control(action,'PushButton',x,151,84,23,label,Default='yes' if action=='Retry' else 'no',Cancel='yes' if action=='Exit' else 'no')
        el(btn,'Publish',Event='EndDialog',Value=action,Condition='1')
    el(pkg,'Property',Id='ErrorDialog',Value='ErrorDialog')
    dlg=el(ui,'Dialog',Id='ErrorDialog',Width='350',Height='186',Title='[ProductName] Setup',ErrorDialog='yes')
    control('ErrorText','Text',15,12,320,124,'[ErrorText]',TabSkip='no')
    for action,label in [('N','Nein'),('Y','Ja'),('A','Abbruch'),('C','Abbrechen'),('I','Ignorieren'),('O','OK'),('R','Wiederholen')]:
        btn=control(action,'PushButton',135,148,80,23,label,TabSkip='yes')
        el(btn,'Publish',Event='EndDialog',Value='Error'+dict(N='No',Y='Yes',A='Abort',C='Cancel',I='Ignore',O='Ok',R='Retry')[action],Condition='1')
    feature=el(pkg,'Feature',Id='Application',Title=title,Level='1')
    local=el(pkg,'StandardDirectory',Id='LocalAppDataFolder')
    install=el(local,'Directory',Id='INSTALLFOLDER',Name=folder)
    el(pkg,'StandardDirectory',Id='ProgramMenuFolder')
    def key(name):return hashlib.sha256(name.lower().encode()).hexdigest()[:28]
    def walk(directory,parent):
        for f in sorted(directory.iterdir()):
            rel=f.relative_to(stage).as_posix()
            k=key(rel)
            if f.is_dir():
                walk(f,el(parent,'Directory',Id='D'+k,Name=f.name))
                continue
            c=el(parent,'Component',Id='C'+k,Guid=str(uuid.uuid5(upgrade,rel.lower())))
            el(feature,'ComponentRef',Id='C'+k)
            el(c,'RegistryValue',Root='HKCU',Key=rf'Software\KIG\{folder}\Components',Name=k,Type='integer',Value='1',KeyPath='yes')
            file=el(c,'File',Id='F'+k,Source=str(f),Name=f.name)
            if f.suffix.lower()=='.ttf': file.set('DefaultLanguage','0')
            if rel in ('InvoiceBridge.Desktop.exe','Erste-Schritte.txt'):
                el(file,'Shortcut',Id='S'+k,Directory='ProgramMenuFolder',WorkingDirectory='INSTALLFOLDER',
                   Name=title if rel.endswith('.exe') else title+' - Erste Schritte',**({'Icon':'Bridge.ico'} if rel.endswith('.exe') else {} ))
            if parent.find('Component/RemoveFolder') is None:
                el(c,'RemoveFolder',Id='R'+k,On='uninstall')
    walk(stage,install)
    main=install.find('Component')
    for sub in pkg.iter('Directory'):
        if sub.find('Component/RemoveFolder') is None:
            el(main,'RemoveFolder',Id='R'+sub.get('Id'),Directory=sub.get('Id'),On='uninstall')
    source=work/'desktop.wxs'
    ET.ElementTree(top).write(source,encoding='utf-8',xml_declaration=True)
    subprocess.run([wix,'build','-arch','x64','-pdbtype','none',source,'-o',target],check=True)
    target.with_suffix('.msi.sha256').write_text(sha(target)+'  '+target.name+'\n',encoding='ascii')
    print(target.name,target.stat().st_size,sha(target))

if __name__=='__main__':
    prepare()
    build()
