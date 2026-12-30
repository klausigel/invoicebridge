// SPDX-License-Identifier: AGPL-3.0-or-later
// node scripts/test-xrechnung-suite.cjs <KoSIT testsuite/instances/standard> [--batch]
const {desktopSession,idle}=require('./desktop-session.cjs');
const path=require('node:path'),fs=require('node:fs'),os=require('node:os');
const fixtures=path.resolve(process.argv[2]);
const files=fs.readdirSync(fixtures).filter(f=>f.endsWith('.xml'));
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-xr-'));
let passed=0;
desktopSession(root,'--setup-test',async p=>{
 await p.click('#view-mode');
 const grouped=process.argv.includes('--batch');
 for(let i=0;i<files.length;i+=grouped?50:1){
  const selection=files.slice(i,i+(grouped?50:1));
  await p.setInputFiles('#view-file',selection.map(name=>path.join(fixtures,name)));
  await idle(p);
  if(selection.length>1)await p.selectOption('#in-sort','input');
  for(const [index,name] of selection.entries()){
   if(selection.length>1)await p.locator('.in-item').nth(index).click();
   const check=await p.evaluate(()=>({
    valid:by('view-report').dataset.state==='ok'&&!by('view-result').hidden,
    complete:!!document.querySelector('.view-line')&&!!by('view-number').textContent&&!by('view-due').textContent.includes('angegeben'),
    codes:by('view-checks').textContent.match(/\b(?:BR|PEPPOL|UBL|CII|XR|SCH)-[A-Z0-9-]+/g)||[]
   }));
   if(check.valid&&check.complete)passed++;
   else console.log('FAIL',name,check);
   if(selection.length>1)await p.click('#in-back');
  }
  if(await p.isVisible('#view-reset'))await p.click('#view-reset');
 }
 console.log('XRechnung standard:',passed,'/',files.length);
 if(!files.length||passed!==files.length)process.exitCode=1;
}).catch(e=>{console.error('FAIL',e.name,passed);process.exitCode=1;})
 .finally(()=>fs.rmSync(root,{recursive:true,force:true,maxRetries:3}));