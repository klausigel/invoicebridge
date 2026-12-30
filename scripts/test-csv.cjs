// SPDX-License-Identifier: AGPL-3.0-or-later
// node scripts/test-csv.cjs <original folder> [--customer]
const {chromium}=require('playwright'),fs=require('fs'),path=require('path'),os=require('os'),cp=require('child_process');
const assert=require('node:assert/strict');
const folder=path.resolve(process.argv[2]);
const files=fs.readdirSync(folder);
const csv=fs.readFileSync(process.env.INVOICEBRIDGE_TEST_CSV||path.join(folder,files.find(f=>/\.csv$/i.test(f))));
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-csv-'));
const customer=process.argv.includes('--customer');
let stage='start';
async function session(work){
 const exe=path.resolve(process.env.INVOICEBRIDGE_TEST_EXE||'desktop/bin/Release/net10.0-windows/InvoiceBridge.Desktop.exe');
 const proc=cp.spawn(exe,[customer?'--local-session':'--preset-test',root],{windowsHide:true,cwd:root});
 let browser;
 try{
  const key=require('crypto').randomBytes(32).toString('hex');
  proc.stdin.end(key+'\n');
  const url=await Promise.race([new Promise(r=>proc.stdout.once('data',d=>r(d.toString().trim()))),new Promise((_,j)=>proc.once('exit',()=>j(Error()))),new Promise((_,j)=>setTimeout(()=>j(Error()),20000).unref())]);
  browser=await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking']});
  const page=await browser.newPage({viewport:{width:1366,height:768}});
  await page.route('**/*',route=>route.request().url().startsWith(url+'/')?route.continue():route.abort());
  page.setDefaultTimeout(12000);
  await page.goto(url+'/#'+key);
  await page.waitForSelector('#source-path:not(:empty)');
  await work(page);
  await page.click('#exit');
 }finally{
  await browser?.close();
  if(proc.exitCode===null)await Promise.race([new Promise(r=>proc.once('exit',r)),new Promise(r=>setTimeout(r,2000))]);
  if(proc.exitCode===null)proc.kill();
 }
}
const idle=p=>p.waitForFunction(()=>!document.body.hasAttribute('data-busy'),null,{timeout:150000});
const pick=(p,b)=>p.setInputFiles('#csv-file',{name:'export.csv',mimeType:'text/csv',buffer:b});
const count=(p,s)=>p.locator('.entry[data-state="'+s+'"]').count();
async function reset(p){await p.click('#another');await p.waitForSelector('#drop');}
async function ready(p){
 await p.waitForSelector('#entries .entry',{timeout:90000});await idle(p);
 const errors=await p.locator('.entry[data-state=blocked] .entry-line span').allTextContents();
 console.log(stage,await count(p,'ready'),'ready',errors.length,'blocked',errors.map(x=>x.split('.')[0].replace(/[0-9]/g,'#')));
 assert.equal(await count(p,'ready'),6);
 assert.equal(errors.length,1);assert(errors[0].includes('Steuerbefreit'));
}
async function save(p){
 const start=Date.now();
 await p.click('#save');await idle(p);
 const errors=await p.locator('.entry[data-state=error] .entry-line span').allTextContents();
 console.log(stage,await count(p,'saved'),'saved',Date.now()-start,'ms',errors.map(x=>x.split('.')[0].replace(/[0-9]/g,'#')));
 assert.equal(await count(p,'saved'),6);
}
// Opt-in Windows SMB test. All output stays on this PC in a new private temp folder.
async function network(){
 assert(customer && process.env.INVOICEBRIDGE_TEST_ALTERNATIVE);
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-smb-'));
 const pdf=process.env.INVOICEBRIDGE_TEST_ALTERNATIVE;
 try{
  assert(/^[a-z]:\\/i.test(dir));
  const unc='\\\\localhost\\'+dir[0]+'$'+dir.slice(2);
  const target=path.join(unc,'Mit Leerzeichen');
  const local=path.join(dir,'Mit Leerzeichen');
  fs.mkdirSync(local);
  stage='read-only SMB fixtures';
  const source=path.join(dir,'Original PDFs'), nested=path.join(source,'Monat');
  const share=path.join(unc,'Original PDFs'), csvPath=path.join(share,'Export.csv');
  fs.mkdirSync(nested,{recursive:true});
  const originals=files.filter(n=>/\.pdf$/i.test(n)&&!/(102249353|102207252|102702233|103752474)\.pdf$/i.test(n));
  assert.equal(originals.length,7);
  const copies=originals.map((n,i)=>{
   const copy=path.join(i%2?nested:source,n);
   fs.copyFileSync(path.join(folder,n),copy,fs.constants.COPYFILE_EXCL);
   return copy;
  });
  fs.writeFileSync(path.join(source,'Export.csv'),csv,{flag:'wx'});
  // Only deny writes inside this test's new disposable source tree.
  cp.execFileSync('icacls.exe',[source,'/deny','*S-1-1-0:(OI)(CI)(WD,AD)'],{stdio:'ignore'});
  for(const d of [share,path.join(share,'Monat')])
   assert.throws(()=>fs.writeFileSync(path.join(d,'probe.tmp'),'x',{flag:'wx'}),err=>['EACCES','EPERM'].includes(err.code));
  assert(fs.readFileSync(csvPath).equals(csv));
  console.log('PASS read-only SMB source, seven PDFs in two directories and CSV');
  const drive=process.env.INVOICEBRIDGE_LOOPBACK_DRIVE;
  stage='network settings';
  await session(async p=>{
   await p.click('#preferences');
   for(const input of ['\\\\localhost','\\\\?\\C:\\','\\\\.\\C:\\',path.join(unc,'missing')]){
    await p.fill('#standard-path',input);
    await p.click('#standard button.secondary');
    await idle(p);
    assert(await p.isVisible('#setting-status[data-state=error]'));
    assert(!fs.existsSync(path.join(root,'output.json')));
   }
   await p.fill('#standard-path',unc);
   await p.click('#standard button.secondary');await idle(p);
   await p.waitForSelector('#setting-status[data-state=ok]');
   await p.click('#dismiss');
   await p.setInputFiles('#convert-file',pdf);await idle(p);
   assert.equal(await p.textContent('#path'),unc);
   await p.click('#folder');
   await p.fill('#directory',drive?drive+local.slice(2):target);
   await p.click('#destination button.secondary');await idle(p);
   assert.equal((await p.textContent('#path')).toLowerCase(),target.toLowerCase());
   stage='network single';
   await p.click('#save');await idle(p);
   assert(await p.isVisible('#feedback[data-state=ok]'));
   assert.equal(fs.readdirSync(local).length,1);
  });
  const held=local+'-held';
  fs.renameSync(local,held);
  stage='network restart';
  await session(async p=>{
   await p.setInputFiles('#convert-file',pdf);await idle(p);
   assert.equal((await p.textContent('#path')).toLowerCase(),target.toLowerCase());
   await p.click('#save');await idle(p);
   assert((await p.textContent('#feedback')).includes('nicht erreichbar'));
   assert(!fs.existsSync(local)&&!fs.readdirSync(root).some(n=>/\.pdf$/i.test(n)));
   fs.renameSync(held,local);
   await p.click('#save');await idle(p);
   assert((await p.textContent('#feedback')).includes('bereits'));
   await reset(p);
   stage='network CSV';
   await p.setInputFiles('#csv-file',csvPath);
   await p.fill('#source-input',share);await p.click('#source-submit');
   await ready(p);await save(p);
   assert.equal(fs.readdirSync(local).length,7);
   await reset(p);
   if(drive){
    stage='mapped source';
    await p.click('#change-source');
    await p.fill('#source-input',drive+source.slice(2));await p.click('#source-submit');await idle(p);
    await p.waitForSelector('#source-form',{state:'hidden'});
   }
   assert.equal((await p.textContent('#source-path')).toLowerCase(),share.toLowerCase());
   console.log('PASS SMB single, restart, collision and CSV batch');
  });
  stage='unavailable source on restart';
  fs.renameSync(source,source+'-offline');
  await session(async p=>{
   assert.equal((await p.textContent('#source-path')).toLowerCase(),share.toLowerCase());
   await pick(p,csv);await idle(p);
   await p.waitForSelector('#status[data-state=error]');
   assert((await p.textContent('#status')).includes('nicht erreichbar'));
   assert(!await p.isVisible('#save'));
   fs.renameSync(source+'-offline',source);
   stage='source restored';
   await p.setInputFiles('#csv-file',csvPath);await ready(p);
   for(const [i,n] of originals.entries())assert(fs.readFileSync(copies[i]).equals(fs.readFileSync(path.join(folder,n))));
   assert.equal(fs.readdirSync(local).length,7);
   console.log('PASS persisted UNC source, unavailable, retry, unchanged originals');
  });
 }finally{fs.rmSync(dir,{recursive:true,force:true});}
}
(async()=>{
 try{
 if(process.argv.includes('--network'))return await network();
 await session(async p=>{
  if(process.env.INVOICEBRIDGE_TEST_ALTERNATIVE){
   stage='alternative item';
   const pdf=process.env.INVOICEBRIDGE_TEST_ALTERNATIVE;
   await p.setInputFiles('#convert-file',pdf);
   await idle(p);
   if(await p.isVisible('#status[data-state=error]'))throw Error('Rejected');
   await p.waitForSelector('#preview');
   assert.equal(await p.locator('#items .item').count(),1);
   assert.equal(await p.locator('#items .item strong').textContent(),'Alternativ:');
   await p.click('#save');await idle(p);
   assert(await p.isVisible('#feedback[data-state=ok]'));
   const target=path.join(root,path.basename(pdf).replace(/\.pdf$/i,'-E.pdf'));
   assert(fs.statSync(target).size>0);
   console.log('PASS alternative item, single preview and validated PDF export');
   await reset(p);
  }
  stage='setup';
  assert(await p.isVisible('#drop')&&await p.isVisible('#csv-drop'));
  await p.dispatchEvent('#csv-drop','drop',{dataTransfer:await p.evaluateHandle(data=>{
   const transfer=new DataTransfer();
   transfer.items.add(new File([Uint8Array.from(atob(data),c=>c.charCodeAt(0))],'selection.csv',{type:'text/csv'}));
   return transfer;
  },csv.toString('base64'))});
  await p.fill('#source-input',folder);
  await p.click('#source-submit');
  stage='CSV';
  await ready(p);
  assert.equal(await p.locator('.entry[data-state=ready] small:last-child').count(),6);
  const names=await p.locator('.entry[data-state=ready] small:last-child').allTextContents();
  stage='CSV export';
  await save(p);
  for(const name of names)assert(fs.existsSync(path.join(root,name.replace(/\.pdf$/i,'-E.pdf'))));
  assert.equal(fs.readdirSync(root).filter(x=>x.endsWith('.pdf')).length,process.env.INVOICEBRIDGE_TEST_ALTERNATIVE?7:6);
  await reset(p);
  stage='manual';
  const exempt=files.find(f=>f.endsWith(process.env.INVOICEBRIDGE_EXEMPT_SUFFIX+'.pdf'));
  assert(exempt);
  const originals=[...names,exempt].map(f=>path.join(folder,f));
  await p.setInputFiles('#convert-file',originals);
  await ready(p);
  const dest=fs.mkdtempSync(path.join(root,'manual-'));
  await p.click('#folder');await p.fill('#directory',dest);await p.click('#destination button.secondary');
  await idle(p);
  stage='manual export';await save(p);
  await reset(p);
  stage='manual single';
  await p.setInputFiles('#convert-file',originals[0]);
  await p.waitForSelector('#preview');await idle(p);
  assert(!await p.isVisible('#batch'));
  const single=fs.mkdtempSync(path.join(root,'single-'));
  await p.click('#folder');await p.fill('#directory',single);await p.click('#destination button.secondary');
  await idle(p);await p.click('#save');await idle(p);
  assert.equal(fs.readdirSync(single).filter(f=>f.endsWith('.pdf')).length,1);
  await reset(p);
  stage='invalid csv';
  await pick(p,Buffer.from('bad'));await p.waitForSelector('#status[data-state=error]');
  assert(!await p.isVisible('#save'));
  const lines=csv.toString('utf8').trim().split(/\r?\n/);
  const first=lines.slice(0,3);
  assert(first[2].startsWith('"C"'));
  for(const [name,rows,expected] of [
   ['duplicate',[...first,...first],2],
   ['amount',[...first.slice(0,2),first[2].replace(/\d+/,'999999')],1],
   ['missing',[first[0].replace(/\d{5}/,'00000'),...first.slice(1)],1],
   ['single',first,0]]){
   stage=name;
   await pick(p,Buffer.from(rows.join('\r\n')));
   await p.waitForSelector('#entries .entry');await idle(p);
   assert.equal(await count(p,'blocked'),expected);
   assert.equal(await count(p,'ready'),expected?0:1);
   await reset(p);
  }
  stage='limit';
  await pick(p,Buffer.from(Array(51).fill(first.join('\n')).join('\n')));
  await p.waitForSelector('#status[data-state=error]');
  assert((await p.textContent('#status')).includes('50'));
  assert(!await p.isVisible('#save'));
  console.log('PASS single, malformed, duplicate, mismatch, missing, limit');
 });
 if(customer){
  stage='restart';
  const keep=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-outputs-'));
  try{
   for(const name of fs.readdirSync(root))if(!['output.json','source.json'].includes(name))
    fs.renameSync(path.join(root,name),path.join(keep,name));
   await session(async p=>{
    assert.equal(path.resolve(await p.textContent('#source-path')),folder);
    await pick(p,csv);
    await ready(p);
    console.log('PASS restored source after restart');
   });
  }finally{fs.rmSync(keep,{recursive:true,force:true});}
 }
 }finally{fs.rmSync(root,{recursive:true,force:true});}
})().catch(e=>{console.error('FAIL',stage,e.name,e.code,e.actual?.code,e.stack?.match(/test-csv[.]cjs:\d+/)?.[0]);process.exitCode=1;});
