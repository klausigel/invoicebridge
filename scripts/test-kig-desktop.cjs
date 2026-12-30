// SPDX-License-Identifier: AGPL-3.0-or-later
// node scripts/test-kig-desktop.cjs <original> [new output directory]
// The neutral test process copies the development profile into a private directory.
const fs=require('fs'),path=require('path'),os=require('os'),assert=require('node:assert/strict');
const {desktopSession,idle}=require('./desktop-session.cjs');
const {create}=require('./hassfa-negative.cjs');
const input=path.resolve(process.argv[2]);
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-kig-'));
process.env.INVOICEBRIDGE_LAUNCH_MODE='Development';
let stage='missing settings';
async function run(){
 await desktopSession(root,'--setup-test',async p=>{
  await p.setInputFiles('#convert-file',input);await idle(p);
  assert((await p.textContent('#status')).includes('KIG-Rechnung erkannt'));
  assert(!await p.isVisible('#preview'));
 });
 assert.equal(fs.readdirSync(root).length,0);
 stage='layout selection';
 await desktopSession(root,'--preset-test',async p=>{
  const unknown=create(10,{});
  unknown.buffer=Buffer.from(unknown.buffer.toString('latin1').replace('Datum:','Xatum:'),'latin1');
  const ambiguous=create(11,{notes:[[60,522,'Rechnungsnr.:'],[60,456,'Anzahl Artikel'],[60,383,'Nettobetrag in EUR']]});
  await p.setInputFiles('#convert-file',[unknown,ambiguous]);await idle(p);
  const errors=await p.locator('.entry[data-state=blocked] .entry-line span').allTextContents();
  assert(errors.some(e=>e.includes('keinem bekannten')));
  stage='ambiguous';
  assert(errors.some(e=>e.includes('Mehrere Rechnungsprofile')));
  assert.equal(fs.readdirSync(root).length,0);
  await p.click('#another');await p.waitForSelector('#drop');
  stage='KIG preview';
  await p.setInputFiles('#convert-file',input);await idle(p);
  const facts=await p.textContent('#facts');
  assert(facts.includes('KIG')&&facts.includes('Referenz')&&!facts.includes('Leistungsdatum')&&!facts.includes('Bestellung'));
  assert.equal(await p.locator('#items .item').count(),1);
  stage='export';
  await p.click('#save');await idle(p);
  assert(await p.isVisible('#feedback[data-state=ok]'));
 });
 const result=path.parse(input).name+'-E.pdf';
 assert(fs.existsSync(path.join(root,result)));
 if(process.argv[3]){
  fs.mkdirSync(process.argv[3]);
  fs.copyFileSync(path.join(root,result),path.join(process.argv[3],result),fs.constants.COPYFILE_EXCL);
 }
 console.log('PASS missing settings, unknown and ambiguous layouts, KIG preview and export');
}
run().catch(e=>{console.error('FAIL',stage,e.name);process.exitCode=1})
 .finally(()=>fs.rmSync(root,{recursive:true,force:true}));
