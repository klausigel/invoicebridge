// SPDX-License-Identifier: AGPL-3.0-or-later
const fs=require('node:fs'),path=require('node:path'),os=require('node:os'),assert=require('node:assert/strict');
const {desktopSession,idle}=require('./desktop-session.cjs');
const ubl=require('./sample-invoice.cjs');
const root=fs.mkdtempSync(path.join(os.tmpdir(),'bridge-inbox-'));
const xml=(id,s=ubl)=>({name:id+'.xml',mimeType:'application/xml',buffer:Buffer.from(s.replace('TEST-103',id))});
let stage='start';
desktopSession(root,'--setup-test',async p=>{
  const errors=[];
  p.on('pageerror',e=>errors.push(e.name));
  await p.click('#view-mode');
  await p.clock.setFixedTime(new Date('2026-03-04T12:00:00Z'));
  const load=async files=>{await p.setInputFiles('#view-file',files);await idle(p);};
  const items=p.locator('.in-row'),total=()=>p.innerText('#in-totals strong');
  await load(Array.from({length:51},(_,i)=>xml('X'+i)));
  assert.match(await p.innerText('#view-message'),/50/);
  stage='cancel';
  await p.setInputFiles('#view-file',[xml('A'),xml('B')]);
  await p.click('#in-stop');await idle(p);
  assert(await p.isVisible('#view-start'));assert.equal(await items.count(),0);
  stage='selection';
  const discount=ubl.replace('</a:PaymentMeans>','</a:PaymentMeans><a:PaymentTerms><c:Note>#SKONTO#TAGE=7#PROZENT=2.00#\n</c:Note></a:PaymentTerms>');
  const second=ubl.replaceAll('EUR','USD').replace('2026-03-15','2026-03-02').replace('Studio Nord','Druckwerk');
  const files=[xml('R-102',discount),xml('R-103',second),xml('R-104'),xml('R-104'),xml('R-105','<broken>'),xml('R-106',ubl.replace('119.00</c:Payable','999.00</c:Payable'))];
  await load(files);
  assert.equal(await items.count(),6);
  assert.equal(await items.filter({hasText:'Dublette'}).count(),2);
  assert.equal(await items.filter({hasText:'Fehlern'}).count(),1);
  assert.equal(await items.filter({hasText:'XML nicht lesbar'}).count(),1);
  assert.match(await items.first().innerText(),/R-103/);
  assert.match(await total(),/119,00 EUR.*119,00 USD/);
  assert.match(await p.innerText('#in-list'),/2,38 EUR sparen bis 08.03.2026/);
  if(process.env.INBOX_PREVIEW)await p.screenshot({path:process.env.INBOX_PREVIEW,fullPage:true});
  await p.setViewportSize({width:390,height:820});
  assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
  await p.setViewportSize({width:1366,height:850});
  await p.selectOption('#in-sort','discount');
  assert.match(await items.first().innerText(),/R-102/);
  await p.click('#in-all');assert.equal(await total(),'Keine Auswahl');
  await items.first().locator('input').check();
  assert.equal(await total(),'119,00 EUR');
  stage='details';
  await p.evaluate(()=>Object.defineProperty(navigator,'clipboard',{value:{writeText:async text=>window.testCopy=text}}));
  await items.first().locator('button').click();await idle(p);
  assert.match(await p.innerText('#in-alert'),/2,38 EUR/);
  await p.click('[aria-label="Zahlbetrag kopieren"]');
  assert.equal(await p.evaluate(()=>window.testCopy),'119,00');
  await p.click('#in-back');
  assert.equal(await total(),'119,00 EUR');
  await items.filter({hasText:'Dublette'}).first().locator('button').click();await idle(p);
  assert.equal(await p.locator('.in-copy').count(),0);
  assert(!await p.isVisible('#view-qr'));
  await p.click('#in-back');await p.click('#view-reset');
  assert.equal(await items.count(),0);
  stage='recovery';
  await load([files[5],files[0]]);
  assert.equal(await items.filter({hasText:'Fehlern'}).count(),1);
  assert.equal(await total(),'119,00 EUR');
  await p.click('#view-reset');
  console.log('PASS mixed currencies, duplicates, discount, sorting, mobile, selection, copy, validation, reset, limit');
  if(process.argv[2]){
    stage='hybrid';
    await load([process.argv[2],process.argv[3]]);
    assert.equal(await items.count(),2);
    assert.equal(await p.locator('.in-row input:checked').count(),2);
    for(const item of await items.all()){
      await item.locator('button').click();await idle(p);
      assert(await p.isVisible('#view-image'));
      assert(await p.isVisible('#view-data'));
      assert(await p.isVisible('[aria-label="IBAN kopieren"]'));
      await p.click('#in-back');
    }
    await p.click('#view-reset');
    console.log('PASS two hybrid invoices, preview, account copy controls and return');
  }
  if(process.env.INBOX_FULL){
    stage='50';
    const start=Date.now();
    await p.setInputFiles('#view-file',Array.from({length:50},(_,i)=>xml('B-'+i)));
    await p.waitForFunction(()=>!document.body.hasAttribute('data-busy'),null,{timeout:600000});
    assert.equal(await items.count(),50);
    assert.equal(await total(),'5.950,00 EUR');
    console.log('PASS 50 invoices',Date.now()-start,'ms');
  }
  assert(!errors.length);
}).catch(e=>{console.log('FAIL',stage,e.name,e.stack?.match(/test-inbox.cjs:(\d+)/)?.[1]);process.exitCode=1;})
 .finally(()=>fs.rmSync(root,{recursive:true,force:true,maxRetries:3}));
