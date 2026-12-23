# SPDX-License-Identifier: AGPL-3.0-or-later
"""Build a uniquely labelled rehearsal. Never accept a profile from the caller."""
import subprocess, tempfile
from pathlib import Path
import json
seed=dict(Name='InvoiceBridge TEST', Street='Testweg 1', Zip='12345', City='Teststadt',TaxId='000/000/00000', Iban='DE'+str(98-131400%97).zfill(2)+'0'*18, Bic='TESTDE00XXX')
payload=json.dumps(dict(Hassfa=seed,AccountHolder=seed['Name'],HeaderSha256='F5DC41209D404F1FE379B6C9292CCEC9E41A3466D5639FF9CB6696785DDAFB3C'),sort_keys=True).encode('ascii')

def publish(root,work,pub):
    if work.exists():raise FileExistsError('Use a clean internal build directory.')
    work.mkdir(parents=True)
    with tempfile.TemporaryDirectory(prefix='InvoiceBridge-internal-') as tmp:
        seed_path=Path(tmp)/'synthetic.json'
        seed_path.write_bytes(payload)
        subprocess.run(['dotnet','publish',root/'desktop/InvoiceBridge.Desktop.csproj',
            '-c','Release','-r','win-x64','--self-contained','true','-p:IncludeLocalInvoiceConfig=false',
            '-p:DebugType=None','-p:NuGetAudit=false','--source',root/'.packages',
            '--artifacts-path',Path(tmp)/'build','-p:HassfaEdition=Internal','-p:HassfaSeed='+str(seed_path),
            '-o',pub,'-v:q'],check=True,cwd=root)
