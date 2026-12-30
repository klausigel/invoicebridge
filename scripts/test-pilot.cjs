// SPDX-License-Identifier: AGPL-3.0-or-later
// Run only with the installed synthetic pilot and a disposable pilot profile.
const {chromium}=require('playwright'),fs=require('fs'),path=require('path'),os=require('os'),cp=require('child_process');
const assert=require('node:assert/strict'),{create}=require('./hassfa-negative.cjs');
(async()=>{
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-pilot-'));
 const exe=process.env.INVOICEBRIDGE_TEST_EXE;
 const internal=process.argv.includes('--internal');
 if(!process.argv.includes('--staging')&&path.basename(path.dirname(exe))!==(internal?'InvoiceBridge-Hassfa-Intern':'InvoiceBridge-Hassfa-Test'))throw Error();
 const proc=cp.spawn(exe,['--pilot-check',dir],{windowsHide:true,cwd:dir,env:{...process.env,DOTNET_ROOT:dir,DOTNET_ROOT_X64:dir,JAVA_HOME:dir,PATH:path.join(process.env.SystemRoot,'System32')},stdio:['pipe','pipe','pipe']});
 let browser,stage='startup',page;
 try{
 const key=require('crypto').randomBytes(32).toString('hex');proc.stdin.end(key+'\n');
 const url=await Promise.race([new Promise(r=>proc.stdout.once('data',d=>r(d.toString().trim()))),new Promise((_,j)=>proc.once('exit',()=>j(Error())))]);
 browser=await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking']});
 page=await browser.newPage({viewport:{width:1360,height:850}});
 await page.route('**/*',r=>r.request().url().startsWith(url+'/')?r.continue():r.abort());
 page.setDefaultTimeout(10000);
 await page.goto(url+'/#'+key);
 const loc=id=>page.locator('#'+id);
 if(internal){
   await page.waitForSelector('body.pilot');
   assert.equal(await loc('format-name').textContent(),'Haßfa');
   assert.equal(await page.title(),'InvoiceBridge für Haßfa - INTERN TEST');
   assert((await page.locator('.brand').textContent()).includes('InvoiceBridge für Haßfa'));
   assert((await loc('drop').textContent()).includes('Bis zu 50'));
 }else await loc('pilot').waitFor();
 assert.equal(await page.locator('.vendor').textContent(),'von KIG Software Solutions');
 assert.equal(await page.locator('.version').textContent(),'1.4.0');
 assert(!await loc('welcome').isVisible());
 if(process.argv.includes('--conflict')){
   assert((await loc('pilot').textContent()).includes('Export gesperrt'));
   assert(!await loc('drop').isVisible());
   console.log('PASS profile conflict');
   return;
 }
 await loc('drop').waitFor();
 await loc('preferences').click();
 await loc('standard-path').waitFor();
 assert(!await loc('master').isVisible());
 assert((await loc('diagnosis').textContent()).includes('1.4.0'));
 await loc('dismiss').click();
 const sample={name:'InvoiceBridge TEST'};
 stage='foreign issuers';
 await loc('convert-file').setInputFiles([create(6,{name:'Andere Firma'}),create(7,{...sample,tax:'111/111/11111'}),create(8,{})]);
 await page.waitForFunction(()=>document.querySelectorAll('.entry[data-state=blocked]').length===3&&!document.body.hasAttribute('data-busy'));
 const errors=await page.locator('.entry-line span').allTextContents();
 assert(errors[0].includes('Aussteller')&&errors[1].includes('Steuernummer')&&errors[2].includes('Aussteller'));
 assert(!fs.readdirSync(dir).length);
 console.log('PASS branding, no entry form, blocked foreign/missing name and wrong tax ID');
 async function choose(files){
   let opened=false;
   const detect=()=>{opened=true;};
   page.on('filechooser',detect);
   await loc('another').click();
   await loc('drop').waitFor();
   assert(!opened && !await loc('review').isVisible());
   page.off('filechooser',detect);
   await loc('convert-file').setInputFiles(files);
 }
 if(process.argv.includes('--measure50')){
   stage='50 inputs';
   const inputs=Array.from({length:50},(_,i)=>create(100+i,sample));
   const start=performance.now();
   await choose(inputs);
   await page.waitForFunction(()=>document.querySelectorAll('.entry').length===50&&!document.body.hasAttribute('data-busy'),null,{timeout:180000});
   const read=performance.now();
   console.log('Read ms',Math.round(read-start),'blocked',await page.locator('.entry[data-state=blocked]').count());
   assert((await loc('save').textContent()).includes('(50)'));
   stage='50 exports';
   const exporting=performance.now();
   await loc('save').click();
   let done=0;
   while(done<50 && performance.now()-exporting<1800000){
     await page.waitForTimeout(1000);
     const current=await page.locator('.entry[data-state=saved],.entry[data-state=error]').count();
     if(Math.floor(current/10)>Math.floor(done/10))console.log('Complete',current,Math.round((performance.now()-exporting)/1000),'s');
     done=current;
     if(!await page.locator('body[data-busy]').count())break;
   }
   const end=performance.now();
   const files=fs.readdirSync(dir);
   const saved=await page.locator('.entry[data-state=saved]').count();
   const errors=await page.locator('.entry[data-state=error]').count();
   console.log({saved,errors,files:files.length,exportMs:Math.round(end-exporting),totalMs:Math.round(end-start)});
   assert.equal(saved,50);assert.equal(files.length,50);
   assert(inputs.every((_,i)=>files.includes('TEST-synthetic-'+(100+i)+'-E.pdf')));
   assert.equal(await loc('feedback').getAttribute('data-state'),'ok');
   return;
 }
 for(const count of [1,4]){
   stage='read '+count;
   await choose(Array.from({length:count},(_,i)=>create(count+i,sample)));
   await page.waitForSelector('#save:enabled');
   if(count===4)await page.waitForFunction(()=>document.querySelector('#save').textContent.includes('(4)'));
   stage='export '+count;
   await loc('save').click();
   await page.waitForSelector('body:not([data-busy]) #feedback[data-state=ok]',{timeout:160000});
   if(count===4)assert.equal(await page.locator('.entry[data-state=saved]').count(),4);
   const files=fs.readdirSync(dir);
   assert.equal(files.length,count===1?1:5);
   assert(files.every(n=>/^TEST-synthetic-\d+-E\.pdf$/.test(n)));
   console.log('PASS checked export',count);
 }
 }catch(e){
   console.log('FAIL',stage,e.name);
   if(page)for(const id of ['status','feedback','pilot'])console.log((await page.locator('#'+id).textContent().catch(()=>''))?.split('·')[0].slice(0,90));
   process.exitCode=1;
 }finally{
   if(page)await page.locator('#exit').click({timeout:2000}).catch(()=>{});
   await browser?.close();
   if(proc.exitCode===null&&proc.signalCode===null){
     const closed=new Promise(resolve=>proc.once('close',resolve));
     const timer=setTimeout(()=>proc.kill(),2500);
     await closed;
     clearTimeout(timer);
   }
   fs.rmSync(dir,{recursive:true,force:true,maxRetries:10,retryDelay:150});
 }
})().catch(e=>{console.error('Pilot test unavailable',e.code||e.name);process.exitCode=1;});
