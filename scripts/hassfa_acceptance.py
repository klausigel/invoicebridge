# SPDX-License-Identifier: AGPL-3.0-or-later
"""Read-only preflight. Never print invoice fields, images, profile values or digests."""
import hashlib, json, re, subprocess, sys
from pathlib import Path

CASES=('102249353','102207252','102702233','103752474')
TOOLS=Path(__file__).resolve().parents[1]/'.tools'
GS=TOOLS/'ghostscript-10.08.0/bin/gswin64c.exe'

def headers(folder):
    expected=None
    for suffix in CASES:
        pdf=folder/('Rechnung_18122026_'+suffix+'.pdf')
        raw=subprocess.check_output([GS,'-q','-dSAFER','-dBATCH','-dNOPAUSE','-sDEVICE=ppmraw',
            '-r150','-dTextAlphaBits=4','-dGraphicsAlphaBits=4','-sOutputFile=-',pdf],
            stderr=subprocess.DEVNULL,timeout=30)
        mode,_,size,depth,rgb=raw.split(b'\n',4)
        w,h=map(int,size.split())
        if mode!=b'P6' or depth!=b'255' or len(rgb)!=w*h*3 or h<6: raise ValueError()
        band=rgb[:w*3*(h//6)]
        if not band.strip(b'\xff'): raise ValueError()
        digest=hashlib.sha256(band).hexdigest().upper()
        if expected and expected!=digest: raise ValueError()
        expected=digest
    return expected

def validate(private,seed):
    # A separate human review binds the immutable input, including holder and header.
    if seed.parent not in (private/'Abnahme', private/'Peter'): raise ValueError()
    approval=seed.parent/'freigabe.sha256'
    if approval.resolve()!=approval or seed.resolve()!=seed: raise ValueError()
    data=seed.read_bytes()
    if approval.read_text('ascii').strip()!=hashlib.sha256(data).hexdigest().upper(): raise ValueError()
    def unique(pairs):
        if len(dict(pairs))!=len(pairs): raise ValueError()
        return dict(pairs)
    obj=json.loads(data,object_pairs_hook=unique)
    if set(obj)!={'Hassfa','AccountHolder','HeaderSha256'}: raise ValueError()
    profile=obj['Hassfa']
    if set(profile)!={'Name','Street','Zip','City','TaxId','Iban','Bic'}: raise ValueError()
    if not all(isinstance(s,str) and s.strip() for s in profile.values()): raise ValueError()
    if profile['Name']!=obj['AccountHolder'] or profile['Name']=='InvoiceBridge TEST': raise ValueError()
    iban=profile['Iban'].replace(' ','').upper()
    if not re.fullmatch(r'DE[0-9]{20}|NL[0-9]{2}[A-Z]{4}[0-9]{10}',iban) or iban[4:12]=='00000000': raise ValueError()
    digits=''.join(c if c.isdigit() else str(ord(c)-55) for c in iban[4:]+iban[:4])
    bic=profile['Bic'].strip().upper()
    if int(digits)%97!=1 or not re.fullmatch(r'[A-Z]{4}(DE|NL)[A-Z0-9]{2}([A-Z0-9]{3})?',bic): raise ValueError()
    if bic[4:6]!=iban[:2] or (iban.startswith('NL') and bic[:4]!=iban[4:8]): raise ValueError()
    if not re.fullmatch(r'\d+/\d+/\d+',profile['TaxId']) or not any(c in '123456789' for c in profile['TaxId']): raise ValueError()
    folder=Path(r'C:\temp\AI\InvoiceBridge')
    if headers(folder)!=obj['HeaderSha256']: raise ValueError()
    for suffix in CASES:
        pdf=folder/('Rechnung_18122026_'+suffix+'.pdf')
        text=subprocess.check_output(['pdftotext','-layout',pdf,'-'],stderr=subprocess.DEVNULL,timeout=30)
        if re.findall(rb'\d+/\d+/\d+',text)!=[profile['TaxId'].encode('ascii')]: raise ValueError()

if __name__=='__main__':
    try:
        from hassfa_internal import payload
        if headers(Path(sys.argv[1]))==json.loads(payload)['HeaderSha256']: raise ValueError()
        print('4/4 identical nonblank headers, separate from synthetic template')
    except Exception:
        sys.exit('Briefkopfvergleich fehlgeschlagen. Keine Freigabe.')
