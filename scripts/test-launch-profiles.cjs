// SPDX-License-Identifier: AGPL-3.0-or-later
// Build Release first. Uses the actual launchSettings.json and no customer records.
const fs=require('node:fs'),path=require('node:path'),os=require('node:os');
const {spawn}=require('node:child_process'), {once}=require('node:events');
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const project=path.resolve(__dirname,'../desktop/InvoiceBridge.Desktop.csproj');
const config=path.join(process.env.LOCALAPPDATA,'KIG','InvoiceBridge-Dev','config');
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-launch-'));
const dev='InvoiceBridge – Entwicklung',first='InvoiceBridge – Erstinstallation';
let stage='start';
async function session(browser,profile,work){
 stage=profile;
 const args=['run','--project',project,'--no-build','-c','Release','--launch-profile',profile,'--','--profile-check'];
 const proc=spawn('dotnet',args,{windowsHide:true,env:{...process.env,TMP:root,TEMP:root}});
 const exit=once(proc,'exit');
 const key=require('node:crypto').randomBytes(32).toString('hex');
 proc.stdin.end(key+'\n');
 const p=await browser.newPage();
 try{
  const url=await Promise.race([new Promise(resolve=>{
   let text='';
   proc.stdout.on('data',d=>{
    text+=d;
    const match=text.match(/http:\/\/127\.0\.0\.1:\d+(?=\s)/);
    if(match)resolve(match[0]);
   });
  }),exit.then(()=>{throw Error('startup')}),new Promise((_,reject)=>setTimeout(()=>reject(Error('timeout')),25000).unref())]);
  await p.route('**/*',r=>r.request().url().startsWith(url+'/')?r.continue():r.abort());
  await p.goto(url+'/#'+key);
  await p.waitForSelector('#launch-mode');
  assert.equal(await p.title(),profile.replace(' – ',' · '));
  await work(p);
  await p.click('#exit');
  assert.equal((await exit)[0],0);
 }finally{
  await p.close();
  if(proc.exitCode===null)proc.kill();
 }
}
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try{
  const saved=fs.existsSync(path.join(config,'appsettings.json'));
  for(const name of [dev,first,first,dev]){
   await session(browser,name,async p=>{
    const temp=name===first;
    assert.equal(await p.isVisible('#welcome'),temp||!saved);
    if(temp)assert((await p.textContent('#source-path')).includes('Einmalig'));
    await p.click('#preferences');
    await p.waitForSelector('#standard-path');
    const info=await p.evaluate(async()=>{
     const {folder,defaultFolder,profile}=await request('settings');
     return {folder,defaultFolder,configured:!!profile};
    });
    assert.equal(info.defaultFolder,path.join(os.homedir(),'InvoiceBridge-Dev',temp?'Erstinstallation':'','Ausgabe'));
    if(temp){
     assert(!info.configured);
     assert.equal(info.folder,info.defaultFolder);
     await p.fill('#standard-path',root);
     await p.click('#standard button.secondary');
     await p.waitForSelector('#setting-status[data-state=ok]');
     await p.click('#dismiss');
     await p.click('#change-source');
     await p.fill('#source-input',root);
     await p.click('#source-submit');
     await p.waitForSelector('#source-form',{state:'hidden'});
     assert.equal(await p.textContent('#source-path'),root);
     const dirs=fs.readdirSync(root).filter(n=>n.startsWith('InvoiceBridge-first-run-'));
     assert.equal(dirs.length,1);
     for(const file of ['output.json','source.json'])assert(fs.existsSync(path.join(root,dirs[0],file)));
     const settingsFile=path.join(root,dirs[0],'appsettings.json');
     fs.writeFileSync(settingsFile,JSON.stringify({Company:{Name:'Testfirma'}}),{flag:'wx'});
     assert(await p.evaluate(async()=>(await request('settings')).profile?.name==='Testfirma'));
    }else{
     assert.equal(info.configured,saved);
     await p.click('#dismiss');
     const expected=f=>JSON.parse(fs.readFileSync(path.join(config,f),'utf8').replace(/^\uFEFF/,'')).Path;
     if(fs.existsSync(path.join(config,'source.json')))assert((await p.textContent('#source-path'))===expected('source.json'));
     assert(info.folder===(fs.existsSync(path.join(config,'output.json'))?expected('output.json'):info.defaultFolder));
    }
   });
   assert(!fs.readdirSync(root).some(n=>n.startsWith('InvoiceBridge-first-run-')));
   console.log('PASS',name);
  }
 }finally{await browser.close();fs.rmSync(root,{recursive:true,force:true});}
})().catch(e=>{console.error('FAIL',stage,e.name,e.stack?.match(/test-launch-profiles\.cjs:\d+/)?.[0]);process.exitCode=1;});
