// SPDX-License-Identifier: AGPL-3.0-or-later
// From checkout root: node scripts/test-hassfa-browser.cjs <folder with original PDFs> [--preset [--batch]]
if(!process.argv[2]) throw Error('Specify the local fixture directory.');
const fixtures=process.argv[2],firstRun=process.argv.includes('--setup'),preset=firstRun||process.argv[3]==='--preset';
const {chromium}=require('playwright'),fs=require('fs'),path=require('path'),os=require('os'),cp=require('child_process');
(async()=>{
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-ui-'));
 const proc=cp.spawn(path.resolve(process.env.INVOICEBRIDGE_TEST_EXE||'desktop/bin/Release/net10.0-windows/InvoiceBridge.Desktop.exe'),[firstRun?'--setup-test':preset?'--preset-test':'--browser-test',dir],{windowsHide:true,cwd:dir,env:{...process.env,...(process.env.INVOICEBRIDGE_TEST_EXE?{DOTNET_ROOT:dir,DOTNET_ROOT_X64:dir}:{}),JAVA_HOME:dir,PATH:path.join(process.env.SystemRoot,'System32')},stdio:['pipe','pipe','pipe']});
 let browser,stage='start',page;
 try{
 const key=require('crypto').randomBytes(32).toString('hex');proc.stdin.end(key+'\n');const url=await Promise.race([new Promise((_,reject)=>setTimeout(()=>reject(Error('Startup timeout')),20000).unref()),new Promise(r=>proc.stdout.once('data',d=>r(d.toString().trim()))),new Promise((_,j)=>proc.once('exit',()=>j(Error())))]);
 browser=await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking']});
 page=await browser.newPage({viewport:{width:1360,height:850}});
 page.on('pageerror',e=>console.log('JS error',e.name));
 await page.route('**/*',route=>route.request().url().startsWith(new URL(url).origin+'/')?route.continue():route.abort());
 page.setDefaultTimeout(7000);
 stage='initial';
 await page.goto(url+'/#'+key);
 const loc=id=>page.locator('#'+id);
 await loc('drop').waitFor();
 await page.waitForFunction(()=>document.querySelector('#format-name').textContent==='Automatisch · BEOSYS oder KIG');
 if(await page.title()!=='InvoiceBridge'||/Haßfa|Hassfa/i.test(await page.locator('body').innerText())||
    !(await loc('csv-format').textContent()).includes('10 Spalten')||
    !(await loc('pdf-format').textContent()).includes('19 %'))throw Error('Neutral branding');
 console.log('PASS neutral branding and format hints');

 if(fixtures==='--negative'){
   stage='synthetic errors';
   await require('./hassfa-negative.cjs')(page);
   await loc('exit').click();
   return;
 }
 if(firstRun){
   stage='empty profile setup';
   await loc('setup').click();
   await loc('m-tax').waitFor();
   const source=path.join(process.env.LOCALAPPDATA,'KIG','InvoiceBridge','config','appsettings.json');
   const config=JSON.parse(fs.readFileSync(source,'utf8').replace(/^\uFEFF/,''));
   const profile=config.Company??config.Hassfa;
   for(const field of ['Name','Street','Zip','City','Iban','Bic'])await (['Iban','Bic'].includes(field)?page.locator('#accounts [data-key='+field.toLowerCase()+']').first():loc('m-'+field.toLowerCase())).fill(profile[field]);
   await loc('m-tax').fill(profile.TaxId);
   await loc('confirmed').check();
   await page.locator('#save-master').click();
   await page.waitForSelector('#settings',{state:'hidden'});
   if(await loc('welcome').isVisible())throw Error();
   console.log('PASS first-use profile creation');
 }
 if(preset){
   stage='settings before first invoice';
   await loc('preferences').click();
   await loc('standard-path').waitFor();
   if(!(await loc('diagnosis').textContent()).includes('1.2.0') || await loc('standard-path').inputValue()!==dir)throw Error();
   await loc('standard-path').fill('relative');
   await page.locator('#standard button').first().click();
   await page.waitForSelector('#setting-status[data-state=error]');
   await loc('standard-path').fill(dir);
   await page.locator('#standard button').first().click();
   await page.waitForSelector('#setting-status[data-state=ok]');
   await page.locator('#master > summary').click();
   const original=await loc('m-city').inputValue();
   const iban=await page.locator('#accounts [data-key=iban]').first().inputValue();
   await page.locator('#accounts [data-key=iban]').first().fill('invalid');
   await page.locator('#save-master').click();
   await page.waitForSelector('#master-status[data-state=error]');
   await page.locator('#accounts [data-key=iban]').first().fill(iban);
   await loc('m-city').fill('Testort');
   await page.locator('#save-master').click();
   await page.waitForSelector('#setting-status[data-state=ok]');
   await loc('dismiss').click();
   await loc('preferences').click();
   await loc('standard-path').waitFor();
   await page.locator('#master > summary').click();
   if(await loc('m-city').inputValue()!=='Testort')throw Error();
   await loc('m-city').fill(original);
   await page.locator('#save-master').click();
   await page.waitForSelector('#setting-status[data-state=ok]');
   await loc('dismiss').click();
   console.log('PASS startup settings, output validation, saved profile, invalid IBAN');
 }

 stage='invalid';
 await loc('convert-file').setInputFiles({name:'invalid.pdf',mimeType:'application/pdf',buffer:Buffer.from('%PDF-1.4')});
 await page.waitForSelector('#status[data-state=error]');
 console.log('PASS invalid');
 if(process.argv.includes('--batch')){
   const files=fs.readdirSync(fixtures).filter(f=>f.endsWith('.pdf')).map(f=>path.join(fixtures,f));
   if(files.length!==4)throw Error();
   const entries=page.locator('.entry');
   const ready=async()=>page.waitForFunction(()=>document.querySelectorAll('.entry').length>0&&!document.body.hasAttribute('data-busy'),null,{timeout:45000});
   stage='conflicting invoice number';
   const pdf=fs.readFileSync(files[0]);
   await loc('convert-file').setInputFiles([
     {name:'original.pdf',mimeType:'application/pdf',buffer:pdf},
     {name:'different.pdf',mimeType:'application/pdf',buffer:Buffer.concat([pdf,Buffer.from('\n')])}
   ]);
   await ready();
   if(await page.locator('.entry[data-state=blocked]').count()!==2||await loc('save').isEnabled())throw Error();
   stage='return to single';
   await loc('another').click();await loc('drop').waitFor();await loc('convert-file').setInputFiles(files[1]);
   await loc('preview').waitFor();
   if(await loc('batch').isVisible()||!await loc('save').isEnabled())throw Error();
   await loc('another').click();await loc('drop').waitFor();
   console.log('PASS conflicting number and switch to single');
   stage='batch selection';
   const before=Date.now();
   await loc('convert-file').setInputFiles(files);
   await ready();
   if(await entries.count()!==4||await page.locator('.entry[data-state=ready]').count()!==4)throw Error();
   const expected=(process.env.INVOICEBRIDGE_TEST_NUMBERS||'').split(',').map(x=>x.trim());
   if(expected.length!==4||new Set(expected).size!==4||expected.some(x=>!/^\d+$/.test(x)))
     throw Error('Set INVOICEBRIDGE_TEST_NUMBERS as described in desktop/README.md');
   for(const number of expected){
     const row=entries.filter({hasText:'Rechnung '+number});
     await row.locator('.entry-line button').click();
     if(!await row.locator('#preview').isVisible()||await row.locator('.item').count()!==(number===expected[0]?1:2))throw Error();
     if(number===expected[3]&&(!(await loc('terms').textContent()).includes('3 % Skonto')||!(await loc('totals').textContent()).includes('Porto')))throw Error();
     await row.locator('.entry-line button').click();
   }
   console.log('PASS four previews, line counts, freight, discount');
   const check=entries.first().locator('input');
   await check.uncheck();
   if(!(await loc('save').textContent()).includes('(3)'))throw Error();
   await check.check();
   stage='batch export';
   const started=Date.now();
   await loc('save').click();
   await page.waitForSelector('.entry[data-state=running] ~ .entry[data-state=running]',{timeout:10000});
   if(await page.locator('.entry[data-state=running]').count()!==2)throw Error();
   await ready();
   if(await page.locator('.entry[data-state=saved]').count()!==4||await loc('feedback').getAttribute('data-state')!=='ok')throw Error();
   const targets=files.map(x=>path.join(dir,path.basename(x,'.pdf')+'-E.pdf'));
   const originals=targets.map(f=>fs.readFileSync(f));
   if(originals.some(b=>b.subarray(0,5).toString()!=='%PDF-'))throw Error();
   console.log('PASS two concurrent jobs, 4 saved, export ms',Date.now()-started,'incl. review ms',Date.now()-before);
   stage='mixed drop';
   await loc('another').click();await loc('drop').waitFor();
   const encoded=files.map(f=>fs.readFileSync(f).toString('base64'));
   await page.evaluate(arr=>{
     const dt=new DataTransfer();
     dt.items.add(new File(['%PDF-1.4'],'invalid.pdf',{type:'application/pdf'}));
     [...arr,arr[0]].forEach((b,i)=>dt.items.add(new File([Uint8Array.from(atob(b),c=>c.charCodeAt(0))],i+'.pdf',{type:'application/pdf'})));
     document.querySelector('#drop').dispatchEvent(new DragEvent('drop',{dataTransfer:dt,bubbles:true,cancelable:true}));
   },encoded);
   await ready();
   if(await entries.count()!==6||await page.locator('.entry[data-state=blocked]').count()!==2)throw Error();
   const second=fs.mkdtempSync(path.join(dir,'mixed-'));
   const marker=path.join(second,'0-E.pdf');
   fs.writeFileSync(marker,'existing',{flag:'wx'});
   await loc('folder').click();await loc('directory').fill(second);await page.locator('#destination button').first().click();
   await loc('destination').waitFor({state:'hidden'});
   stage='mixed export';
   await loc('save').click();
   await ready();
   if(await page.locator('.entry[data-state=error]').count()!==1||await page.locator('.entry[data-state=saved]').count()!==3||
      fs.readFileSync(marker,'utf8')!=='existing'||fs.readdirSync(second).length!==4||targets.some((f,i)=>!fs.readFileSync(f).equals(originals[i])))throw Error();
   console.log('PASS mixed drag/drop, bad PDF, duplicate, collision, 3 saved');
   stage='retry failed only';
   await loc('failures').click();
   if(await page.locator('#report li').count()!==3)throw Error();
   const retryDir=fs.mkdtempSync(path.join(dir,'retry-'));
   await loc('folder').click();await loc('directory').fill(retryDir);await page.locator('#destination button').first().click();
   await loc('destination').waitFor({state:'hidden'});
   await loc('retry').click();
   await ready();
   if(fs.readdirSync(retryDir).length!==1||!fs.existsSync(path.join(retryDir,path.basename(marker)))||await page.locator('.entry[data-state=saved]').count()!==4)throw Error();
   await loc('preferences').click();
   await loc('standard-path').waitFor();
   if(await page.locator('#events li').count()!==3 || await loc('standard-path').inputValue()!==retryDir)throw Error();
   await loc('dismiss').click();
   console.log('PASS error report, retry only, history, saved folder');

   await loc('exit').click();
   return;
 }

 let n=0;
 for(const f of fs.readdirSync(fixtures).filter(f=>f.endsWith('.pdf'))){
 stage='input '+(++n);
 if(n>1){
 await loc('another').click();await loc('drop').waitFor();await loc('convert-file').setInputFiles(path.join(fixtures,f));
 }else{
 const data=fs.readFileSync(path.join(fixtures,f)).toString('base64');
 await page.evaluate(([b,name])=>{const dt=new DataTransfer();dt.items.add(new File([Uint8Array.from(atob(b),c=>c.charCodeAt(0))],name,{type:'application/pdf'}));document.querySelector('#drop').dispatchEvent(new DragEvent('drop',{dataTransfer:dt,bubbles:true,cancelable:true}))},[data,f]);
 }
 await loc('review').waitFor();
 stage='preview';
 await loc('zoom').click();await loc('close').click();
 if(preset){
   stage='automatic profile';
   if(n===1){
     stage='edit isolated profile';
     const city=page.locator('[name=city]');
     await loc('edit').click();
     const saved=await city.inputValue();
     await city.fill('Testort');
     await loc('profile-cancel').click();
     await loc('edit').click();
     if(await city.inputValue()!==saved)throw Error();
     await city.fill('Testort');
     await loc('profile-submit').click();
     await loc('profile').waitFor({state:'hidden'});
     await loc('edit').click();
     if(await city.inputValue()!=='Testort')throw Error();
     await city.fill(saved);
     await loc('profile-submit').click();
     await loc('profile').waitFor({state:'hidden'});
     console.log('PASS profile edit and cancel');
   }
   if(await loc('profile').isVisible()||!await loc('stored').isVisible()||!await loc('save').isEnabled())throw Error();
 }else if(n===1){
 stage='profile';
 for(const [name,value] of Object.entries({name:'Testfirma',street:'Testweg 1',zip:'12345',city:'Teststadt',iban:'DE'+String(98-131400%97).padStart(2,'0')+'0'.repeat(18)}))await page.locator('[name='+name+']').fill(value);
 await page.locator('#profile button').click();
 await loc('profile').waitFor({state:'hidden'});
 }
 if(n===1){
   stage='output path';
   if(await loc('path').textContent()!==dir)throw Error();
   await loc('folder').click();
   await loc('directory').fill('relative-path');
   await page.locator('#destination button').first().click();
   await page.waitForSelector('#feedback[data-state=error]');
   await loc('directory').fill(dir);
   await page.locator('#destination button').first().click();
   await loc('destination').waitFor({state:'hidden'});
   console.log('PASS invalid and valid output paths');
 }
 stage='save '+n;
 const started=Date.now();
 await loc('save').click();
 await page.waitForSelector('#feedback[data-state=ok],#feedback[data-state=error]',{timeout:120000});
 if(await loc('feedback').getAttribute('data-state')!=='ok'||fs.readdirSync(dir).filter(name=>name.endsWith('.pdf')).length!==n)throw Error();
 if(await loc('save').evaluate(el=>getComputedStyle(el).cursor==='wait'))throw Error();
 console.log('PASS browser case '+n, Date.now()-started, await loc('save').evaluate(el=>getComputedStyle(el).cursor));
 }
 if(!n)throw Error();stage='collision';
 await loc('another').click();await loc('drop').waitFor();await loc('convert-file').setInputFiles(path.join(fixtures,fs.readdirSync(fixtures).find(f=>f.endsWith('.pdf'))));
 await loc('save').click();await page.waitForSelector('#feedback[data-state=error]');
 console.log('PASS collision');
 await loc('exit').click();
 }catch(e){console.log('FAIL',stage,e.name, e.stack?.match(/test-hassfa-browser.cjs:(\d+)/)?.[1]);await page?.keyboard.press('Escape').catch(()=>{});await page?.locator('#exit').click({timeout:5000}).catch(()=>{});process.exitCode=1}
 finally{
   await browser?.close();
   if(proc.exitCode===null){
     await Promise.race([new Promise(r=>proc.once('exit',r)),new Promise(r=>setTimeout(r,3000))]);
     if(proc.exitCode===null)proc.kill();
   }
   fs.rmSync(dir,{recursive:true,force:true});
 }
})();
