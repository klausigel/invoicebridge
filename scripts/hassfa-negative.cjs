// SPDX-License-Identifier: AGPL-3.0-or-later
// Artificial, text-only PDFs at the template coordinates. No customer fixtures.
const reasons=['Gutschriften','Mehrseitige','Rabatt','19 % Umsatzsteuer','Einheit',
  'Einzelpreis','Nettosumme','Ungültiges Datum','Lieferschein','Mengenangabe'];
function create(index,pilot){
  const kind=pilot?-1:index%reasons.length;
  const rows=[];
  const put=(x,y,text)=>rows.push('BT /F1 8 Tf '+x+' '+y+' Td ('+
    text.replace(/[()\\]/g,'\\$&')+') Tj ET');
  if(pilot?.name)put(62,740,pilot.name);
  put(367,650,kind===0?'Gutschrift':'Rechnung');
  put(453,650,String(10000+index));
  put(367,627,'Datum:');put(453,627,kind===7?'31.02.2026':'02.03.2026');
  put(367,616,'Bestellung:');put(453,616,'ABC');
  put(367,605,'Bestelldatum:');put(453,605,'01.03.2026');
  put(367,594,'Lieferanten-Nr.:');put(453,594,'1');
  put(367,561,'Steuernummer:');put(453,561,pilot?.tax??'000/000/00000');
  put(62,677,'Musterfirma');put(62,665,'Testweg 1');put(62,652,'12345 Musterstadt');
  put(65,480,kind===8?'Ohne Referenz':'Lieferschein-Nr.: 1 vom 01.03.2026 / Lieferung (Leistungsdatum)');
  for(const [x,y,text] of pilot?.notes||[])put(x,y,text);
  const line=pilot?.shift ? 452.475 : 452;
  put(76,line,'10');put(135,line,kind===9?'?':'1');put(150,line,kind===4?'kg':'Stck');
  put(192,pilot?.shift ? 452.692 : line,'TEST');put(440,line,'10,00 \x80');put(515,line,kind===5?'11,00 \x80':'10,00 \x80');
  put(192,441,kind===2?'Rabatt':'Beispielartikel');
  put(291,348,'Rechnungsbetrag netto');put(515,348,'10,00 \x80');
  put(291,335,kind===3?'zzgl. 7% MwSt.':'zzgl. 19% MwSt.');put(515,335,'1,90 \x80');
  put(291,321,'Rechnungsbetrag brutto');put(515,321,kind===6?'11,91 \x80':'11,90 \x80');
  put(65,291,'Zahlungsbedingung:');put(172,291,'Sofort');put(303,42,'1 / 1');
  const data=rows.join('\n')+'\n';
  const page='<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>';
  const objects=['<< /Type /Catalog /Pages 2 0 R >>',
    kind===1?'<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 >>':'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    page,'<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>',
    '<< /Length '+data.length+' >>\nstream\n'+data+'endstream'];
  if(pilot)objects.push('<< /Producer (TEST) >>');
  if(kind===1)objects.push(page);
  let pdf='%PDF-1.4\n',xref='xref\n0 '+(objects.length+1)+'\n0000000000 65535 f \n';
  objects.forEach((value,i)=>{
    xref+=String(pdf.length).padStart(10,'0')+' 00000 n \n';
    pdf+=(i+1)+' 0 obj\n'+value+'\nendobj\n';
  });
  pdf+=xref+'trailer\n<< /Size '+(objects.length+1)+' /Root 1 0 R '+(pilot?'/Info 6 0 R':'')+' >>\nstartxref\n'+pdf.length+'\n%%EOF\n';
  return {name:'synthetic-'+index+'.pdf',mimeType:'application/pdf',buffer:Buffer.from(pdf,'latin1')};
}
module.exports=async page=>{
  await page.locator('#convert-file').setInputFiles(Array.from({length:50},(_,i)=>create(i)));
  await page.waitForFunction(()=>document.querySelectorAll('.entry').length===50&&!document.body.hasAttribute('data-busy'),null,{timeout:45000});
  const messages=await page.locator('.entry-line span').allTextContents();
  for(let i=0;i<50;i++){
    if(!messages[i]?.includes(reasons[i%reasons.length])){
      console.log('Mismatch synthetic',i,messages[i]);throw Error();
    }
  }
  if(await page.locator('.entry[data-state=blocked]').count()!==50||await page.locator('#save').isVisible())throw Error();
  console.log('PASS 50 synthetic rejections in 10 categories');
  await page.click('#another');
  await page.waitForSelector('#drop');
  const label=[65,458,'Alternativ:'];
  const notes=[[label],[label,[65,455,'Alternativ:']],[[65,458,'Unbekannt:']],
    [[65,458,'Alternativ: 5,00']],[ [65,410,'Alternativ:'] ],[label,[65,455,'Hinweis']]];
  await page.locator('#convert-file').setInputFiles(notes.map((n,i)=>create(100+i,{notes:n,shift:i===0})));
  await page.waitForFunction(()=>document.querySelectorAll('.entry').length===6&&!document.body.hasAttribute('data-busy'));
  if(await page.locator('.entry[data-state=blocked]').count()!==5||
     await page.locator('.entry').first().getAttribute('data-state')!=='ready')throw Error();
  await page.locator('.entry button').first().click();
  if(await page.locator('#items .item').count()!==1||
     await page.locator('#items .item strong').textContent()!=='Alternativ:')throw Error();
  console.log('PASS one supported and five invalid item note layouts');
};
module.exports.create=create;
