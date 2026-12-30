// SPDX-License-Identifier: AGPL-3.0-or-later
// node scripts/test-viewer.cjs <ZUGFeRD PDF with unambiguous SEPA details> <another hybrid PDF> [plain PDF]
const fs=require('fs'),os=require('os'),path=require('path'),assert=require('node:assert/strict');
const {desktopSession,idle}=require('./desktop-session.cjs');
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-view-'));
const ubl=require('./sample-invoice.cjs');
let stage='start';
desktopSession(root,'--setup-test',async p=>{
 const errors=[];
 p.on('pageerror',e=>errors.push(e.name));
 const pick=async file=>{await p.setInputFiles('#view-file',file);await idle(p);};
 const xml=async content=>pick({name:'test.xml',mimeType:'application/xml',buffer:Buffer.from(content)});
 const reset=async()=>p.click('#view-reset');
 const check=async state=>assert(await p.isVisible('#view-report[data-state='+state+']'));
 await p.click('#view-mode');
 await p.waitForSelector('#view-file',{state:'attached'});
 stage='unknown';
 for(const content of ['<other/>','<bad>','<!DOCTYPE x [<!ENTITY x "no">]><x>&x;</x>']){
  await xml(content);assert(await p.isVisible('#view-message[data-state=error]'));
 }
 if(process.argv[4]){await pick(process.argv[4]);assert((await p.textContent('#view-message')).includes('keine Rechnungs-XML'));}
 stage='UBL';
 await xml(ubl);await check('ok');
 assert((await p.textContent('#view-data')).includes('2 Stück'));
 assert((await p.textContent('#view-due')).includes('119,00'));
 assert((await p.textContent('#view-data')).includes('Layoutentwurf'));
 assert(!await p.isVisible('#view-qr'));
 await p.setViewportSize({width:390,height:820});
 assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
 await p.setViewportSize({width:1366,height:850});
 await reset();
 stage='schema error';
 await xml(ubl.replace('<c:ID>TEST-103','<c:Oops>invalid</c:Oops><c:ID>TEST-103'));await check('bad');
 assert((await p.textContent('#view-checks')).includes('Rechnungsschema'));
 await reset();
 stage='amount error';
 await xml(ubl.replace('119.00</c:Payable','999.00</c:Payable'));await check('bad');
 assert((await p.textContent('#view-checks')).includes('BR-CO-16'));
 assert(await p.isVisible('#view-status[data-state=bad]'));
 assert(await p.evaluate(()=>by('view-report').open));
 await reset();
 console.log('PASS UBL, mobile, wrong amount, unsupported and malformed input');
 let extracted;
 for(const [i,pdf] of process.argv.slice(2,4).entries()){
  stage='hybrid '+i;
  await pick(pdf);await check('ok');
  assert.equal(await p.locator('#view-checks section').count(),3);
  assert(await p.evaluate(()=>by('view-columns').getBoundingClientRect().bottom<=by('view-report').getBoundingClientRect().top));
  const messages=await p.locator('#view-checks li').allTextContents();
  assert.equal(messages.length,new Set(messages).size);
  assert(!/[ÃÂ�]/.test(messages.join('')));
  await p.evaluate(()=>{by('view-report').open=false;});
  await p.click('#view-status');
  assert(await p.evaluate(()=>by('view-report').open&&by('view-report').getBoundingClientRect().top<innerHeight));
  assert(await p.isVisible('#view-image'));
  assert(await p.evaluate(()=>by('view-image').naturalWidth>0));
  await p.click('#view-zoom');await p.click('#close');
  if(i===0){
   stage='QR';
   await p.click('#view-qr',{timeout:3000});assert(await p.isVisible('#view-code img'));
   stage='extract';
   const wait=p.waitForEvent('download');await p.click('#view-xml');
   const dl=await wait;
   extracted=fs.readFileSync(await dl.path());await dl.delete();
   assert(extracted.includes('CrossIndustryInvoice'));
  }
  await reset();
 }
 stage='standalone CII';
 await pick({name:'test.xml',mimeType:'application/xml',buffer:extracted});await check('ok');
 assert(!await p.isVisible('#view-original'));
 await reset();await p.click('#create-mode');
 assert(await p.isVisible('#welcome'));
 assert(!errors.length);
 assert.equal(fs.readdirSync(root).length,0);
 console.log('PASS hybrid PDFs, preview, zoom, GiroCode, XML download, CII, reset without setup');
}).catch(e=>{console.log('FAIL',stage,e.name,e.stack?.match(/test-viewer.cjs:(\d+)/)?.[1]);process.exitCode=1;})
 .finally(()=>fs.rmSync(root,{recursive:true,force:true,maxRetries:3}));