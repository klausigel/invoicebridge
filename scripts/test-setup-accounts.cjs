// SPDX-License-Identifier: AGPL-3.0-or-later
// node scripts/test-setup-accounts.cjs <KIG single> <BEOSYS single>
// Uses temporary profiles. BEOSYS is completed from the locally confirmed profile.
const {desktopSession,idle}=require('./desktop-session.cjs');
const assert=require('node:assert/strict'),fs=require('fs'),os=require('os'),path=require('path');
let stage='start';
async function test(file,kig){
 const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-setup-'));
 try{
  await desktopSession(root,'--setup-test',async p=>{
   const click=async selector=>{await p.click(selector);await idle(p);};
   const field=(i,key)=>p.locator('#accounts [data-key='+key+']').nth(i);
   const get=key=>p.inputValue('#m-'+key);
   stage='sample';
   await p.setInputFiles('#sample-file',file);await idle(p);
   assert(await p.isVisible('#sample-note'));
   assert(!!await get('tax'));
   assert((await p.evaluate(async()=>!!(await request('settings')).profile))===false);
   await click('#dismiss');
   assert(await p.isVisible('#welcome'));
   await p.setInputFiles('#sample-file',file);await idle(p);
   if(kig){
    for(const key of ['name','street','zip','city','vatId'])assert(!!await get(key));
    assert(!!await field(0,'iban').inputValue());
    stage='duplicate';
    await click('#add-account');
    for(const key of ['iban','bic'])await field(1,key).fill(await field(0,key).inputValue());
    await p.check('#confirmed');await click('#save-master');
    assert((await p.textContent('#master-status')).includes('mehrfach'));
    stage='three accounts';
    for(let i=1;i<=2;i++){
     if(i===2)await click('#add-account');
     const part='12345678'+String(i).padStart(10,'0');
     const digits=String(98n-BigInt(part+'131400')%97n).padStart(2,'0');
     await field(i,'iban').fill('DE'+digits+part);
     await field(i,'bic').fill('TESTDEFF');
     await field(i,'label').fill('Test '+i);
    }
    await field(2,'isDefault').check();
    await p.setViewportSize({width:390,height:844});
    assert(await p.evaluate(()=>by('settings').scrollWidth<=by('settings').clientWidth));
    await p.setViewportSize({width:1366,height:768});
   }else{
    stage='graphic issuer';
    const cfg=JSON.parse(fs.readFileSync(path.join(process.env.LOCALAPPDATA,'KIG','InvoiceBridge','config','appsettings.json'),'utf8').replace(/^\uFEFF/,''));
    const profile=cfg.Company||cfg.Hassfa;
    assert(await get('tax')===profile.TaxId);
    assert(!await get('vatId'));
    for(const key of ['Name','Street','Zip','City']){
     assert(!await get(key.toLowerCase()));
     await p.fill('#m-'+key.toLowerCase(),profile[key]);
    }
    for(const key of ['Iban','Bic']){
     const input=field(0,key.toLowerCase());
     assert(!await input.inputValue());
     await input.fill((profile.Accounts?.find(a=>a.IsDefault)||profile)[key]);
    }
   }
   stage='confirmation';
   await click('#save-master');assert(await p.isVisible('#confirmed'));
   await p.check('#confirmed');await click('#save-master');
   assert(!await p.isVisible('#settings'));
   assert(!await p.isVisible('#welcome'));
   if(kig){
    stage='reload';
    await click('#preferences');await click('#master > summary');
    assert.equal(await p.locator('#accounts tr').count(),3);
    assert(await field(2,'isDefault').isChecked());
    assert(await field(2,'label').inputValue()==='Test 2');
    await p.locator('#accounts tr').nth(1).locator('button').click();
    await click('#save-master');
    assert(await p.isVisible('#setting-status[data-state=ok]'));
    await click('#dismiss');
   }
   stage='export';
   await p.setInputFiles('#convert-file',file);await idle(p);
   assert(await p.isVisible('#preview'));
   await click('#save');
   assert(await p.isVisible('#feedback[data-state=ok]'));
   console.log('PASS',kig?'KIG sample, duplicate, 3 accounts, default, reload, removal':'BEOSYS sample, manual completion','and validated export');
  });
 }finally{fs.rmSync(root,{recursive:true,force:true,maxRetries:3});}
}
test(process.argv[2],true).then(()=>test(process.argv[3],false)).catch(e=>{
 console.error('FAIL',stage,e.name,e.stack?.match(/test-setup-accounts.cjs:(\d+)/)?.[1]);process.exitCode=1;
});
