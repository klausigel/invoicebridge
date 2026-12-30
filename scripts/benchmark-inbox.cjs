// SPDX-License-Identifier: AGPL-3.0-or-later
// Run from the checkout with INVOICEBRIDGE_TEST_EXE pointing at a release build.
const fs=require('node:fs'),path=require('node:path'),os=require('node:os'),assert=require('node:assert/strict');
const {desktopSession}=require('./desktop-session.cjs');
const ubl=require('./sample-invoice.cjs');
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-perf-'));
desktopSession(root,'--setup-test',async p=>{
  await p.click('#view-mode');
  const files=Array.from({length:50},(_,i)=>({name:'B-'+i+'.xml',mimeType:'application/xml',buffer:Buffer.from(ubl.replace('TEST-103','B-'+i))}));
  const start=Date.now();
  await p.setInputFiles('#view-file',files);
  await p.waitForFunction(()=>!document.body.hasAttribute('data-busy')&&document.querySelectorAll('.in-row').length===50,null,{timeout:600000});
  const ms=Date.now()-start;
  assert.equal(await p.innerText('#in-totals strong'),'5.950,00 EUR');
  assert.equal(await p.locator('.in-row input:checked').count(),50);
  await p.selectOption('#in-sort','input');
  const reports=[];
  for(let i=0;i<50;i++){
    await p.locator('.in-item').nth(i).click();
    assert.equal(await p.innerText('#view-number'),'Rechnung B-'+i);
    assert.equal(await p.getAttribute('#view-report','data-state'),'ok');
    reports.push(await p.textContent('#view-checks'));
    await p.click('#in-back');
  }
  console.log('PASS 50/50, EUR 5950.00, ms',ms,'distinct reports',new Set(reports).size,'report digest',require('node:crypto').createHash('sha256').update(JSON.stringify(reports)).digest('hex'));
}).catch(e=>{console.log('FAIL',e.name,e.stack?.match(/benchmark-inbox.cjs:(\d+)/)?.[1]);process.exitCode=1;})
 .finally(()=>fs.rmSync(root,{recursive:true,force:true,maxRetries:3}));
