// SPDX-License-Identifier: AGPL-3.0-or-later
// node scripts/test-kig-batch.cjs <two-page collection> <single with second account> <more single PDFs...>
// Requires the local Development profile. Changes affect only the temporary test copy.
const {desktopSession,idle}=require('./desktop-session.cjs');
const assert=require('node:assert/strict'),fs=require('fs'),os=require('os'),path=require('path');
const files=process.argv.slice(2).map(f=>path.resolve(f));
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-kig-batch-'));
process.env.INVOICEBRIDGE_LAUNCH_MODE='Development';
let stage='collection';
desktopSession(root,'--preset-test',async p=>{
 const pick=async input=>{await p.setInputFiles('#convert-file',input);await idle(p);};
 const reset=async()=>{await p.click('#another');await idle(p);};
 const count=state=>p.locator('.entry[data-state="'+state+'"]').count();
 await pick(files[0]);
 assert.equal(await count('ready'),2);
 assert((await p.textContent('#entries')).includes('Seite 2'));
 await reset();
 stage='mixed batch';
 const expected=files.length+1;
 await pick([...files.slice(1,2),files[0],...files.slice(2)]);
 assert.equal(await count('ready'),expected);
 assert.equal(await count('blocked'),0);
 const removeIban=await p.evaluate(()=>batch[0].data.payment.iban);
 const accounts=new Set();
 for(const button of await p.locator('.entry-line button').all()){
  await button.click();
  const field=p.locator('#facts').getByText('Konto laut Rechnung',{exact:true});
  accounts.add(await field.evaluate(e=>e.nextElementSibling.textContent));
 }
 assert.equal(accounts.size,2);
 stage='export';
 const start=Date.now();
 await p.click('#save');
 await p.waitForFunction(()=>!document.body.hasAttribute('data-busy'),null,{timeout:360000});
 assert.equal(await count('saved'),expected);
 assert.equal(fs.readdirSync(root).filter(n=>n.endsWith('-E.pdf')).length,expected);
 console.log('PASS collection and mixed batch',files.length,'files',expected,'saved',Date.now()-start,'ms');
 await reset();
 stage='unapproved account';
 await p.click('#preferences');
 await p.locator('#master > summary').click();
 const rows=p.locator('#accounts tr');
 const index=await p.evaluate(iban=>accountValues().findIndex(a=>a.iban.replace(/\s/g,'')===iban),removeIban);
 assert(index>=0);
 await rows.nth(index).locator('button').click();
 await p.locator('#accounts [data-key=isDefault]').first().check();
 await p.click('#save-master');
 await p.waitForSelector('#setting-status[data-state=ok]');
 await p.click('#dismiss');
 await pick(files[1]);
 assert((await p.textContent('#status')).includes('widerspricht'));
 assert(!await p.isVisible('#preview'));
 console.log('PASS missing account approval blocks preview');
}).catch(e=>{console.error('FAIL',stage,e.name,e.stack?.match(/test-kig-batch.cjs:(\d+)/)?.[1]);process.exitCode=1;})
 .finally(()=>fs.rmSync(root,{recursive:true,force:true,maxRetries:3}));
