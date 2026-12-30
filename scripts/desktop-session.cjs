// SPDX-License-Identifier: AGPL-3.0-or-later
const {chromium}=require('playwright'),path=require('path'),cp=require('child_process');
async function desktopSession(root,mode,work){
 const exe=path.resolve(process.env.INVOICEBRIDGE_TEST_EXE||'desktop/bin/Release/net10.0-windows/InvoiceBridge.Desktop.exe');
 const proc=cp.spawn(exe,[mode,root],{windowsHide:true,cwd:root});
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
  if(proc.exitCode===null){
   const closed=new Promise(resolve=>proc.once('close',resolve));
   proc.kill();
   await closed;
  }
 }
}
const idle=p=>p.waitForFunction(()=>!document.body.hasAttribute('data-busy'),null,{timeout:150000});
module.exports={desktopSession,idle};
