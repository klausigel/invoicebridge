// SPDX-License-Identifier: AGPL-3.0-or-later
// node scripts/test-kig-layouts.cjs <standard with service date> <standard> <compact> <standard>
// Requires Python with pypdf. Use a temporary copy of the development settings,
// or of the neutral profile when INVOICEBRIDGE_NEUTRAL_CHECK=1.
const {desktopSession,idle}=require('./desktop-session.cjs');
const fs=require('node:fs'),path=require('node:path'),os=require('node:os'),assert=require('node:assert/strict');
const cp=require('node:child_process'),crypto=require('node:crypto');
const files=process.argv.slice(2).map(f=>path.resolve(f));
assert.equal(files.length,4);
const digest=()=>files.map(f=>crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex'));
const before=digest();
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-layouts-'));
const neutral=process.env.INVOICEBRIDGE_NEUTRAL_CHECK==='1';
if(neutral)delete process.env.INVOICEBRIDGE_LAUNCH_MODE;
else process.env.INVOICEBRIDGE_LAUNCH_MODE='Development';
let stage='read';
desktopSession(root,'--preset-test',async p=>{
 const pick=async input=>{await p.setInputFiles('#convert-file',input);await idle(p);};
 if(neutral){
   assert.equal(await p.textContent('.version'),'1.4.1');
   assert(!await p.isVisible('#launch-mode'));
 }
 await pick(files);
 const states=await p.evaluate(()=>batch.map(r=>r.root.dataset.state));
 console.log('Import',states);
 assert(states.every(s=>s==='ready')&&states.length===4);
 assert(await p.evaluate(()=>batch.every(({data:d},i)=>d.items.length===1&&!!d.delivery===(i===0))));
 stage='save';
 await p.click('#save');await p.waitForFunction(()=>!document.body.hasAttribute('data-busy'),null,{timeout:240000});
 assert.equal(await p.locator('.entry[data-state=saved]').count(),4);
 const exports=fs.readdirSync(root).filter(n=>n.endsWith('-E.pdf')).sort().map(f=>path.join(root,f));
 assert.equal(exports.length,4);
 await p.click('#another');await idle(p);
 stage='viewer';
 await p.click('#view-mode');await p.setInputFiles('#view-file',exports);await idle(p);
 await p.selectOption('#in-sort','input');
 for(let i=0;i<4;i++){
   await p.locator('.in-item').nth(i).click();await idle(p);
   assert.equal(await p.locator('#view-checks section[data-state=ok]').count(),3);
   console.log('PASS hybrid',i+1,'messages',await p.locator('#view-checks li').count());
   await p.click('#in-back');
 }
 await p.click('#create-mode');
 stage='xml comparison';
 const result=cp.spawnSync(process.env.PYTHON||'python',['-B',path.join(__dirname,'check-kig-layouts.py'),root,...files],{maxBuffer:2**20});
 if(result.status!==0){stage+=' '+result.status;throw Error('XML mismatch')};
 const invalid=path.join(root,'invalid');
 stage='negative';
 assert.equal(fs.readdirSync(invalid).length,4);
 for(const name of fs.readdirSync(invalid)){
  await pick(path.join(invalid,name));
  assert(!await p.isVisible('#preview')&&await p.isVisible('#status[data-state=error]'));
 }
 assert.equal(fs.readdirSync(root).filter(n=>n.endsWith('-E.pdf')).length,4);
 assert.deepEqual(before,digest());
 console.log('PASS XML totals, date, parties, negative cases and original hashes');
}).catch(e=>{console.error('FAIL',stage,e.name,e.stack?.match(/test-kig-layouts.cjs:(\d+)/)?.[1]);process.exitCode=1;})
 .finally(()=>fs.rmSync(root,{recursive:true,force:true,maxRetries:3}));
