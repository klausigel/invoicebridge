'use strict';
const by=id=>document.getElementById(id);
const maxFileSize=1024*1024;
const token=location.hash.slice(1)||sessionStorage.getItem('access');
if(token) sessionStorage.setItem('access',token);
history.replaceState(null,'','/');
const currency=new Intl.NumberFormat('de-DE',{style:'currency',currency:'EUR'});
const money=n=>currency.format(n);
let invoice,busy=false;
function status(id,message='',state=''){
  by(id).textContent=message;
  by(id).dataset.state=state;
}
async function request(action,data,stream=false){
  const pdf=data instanceof File;
  const response=await fetch('/local/'+action,{method:'POST',
    headers:{'X-InvoiceBridge':token,...(pdf?{'X-Original-Name':encodeURIComponent(data.name)}:{}),'Content-Type':pdf?'application/pdf':'application/json'},
    body:pdf?data:JSON.stringify(data??{})});
  if(response.status===204)return;
  if(stream&&response.ok)return response.body;
  const result=await response.json().catch(()=>({}));
  if(!response.ok)throw Error(result.error||'Sitzung nicht verfügbar. Bitte InvoiceBridge neu starten.');
  return result;
}
function update(){
  document.body.toggleAttribute('data-busy',busy);
  for(const node of document.querySelectorAll('button,input:not([data-independent])'))node.disabled=busy;
  if(batch)updateBatch();
  if(!invoice)return;
  by('company').textContent=invoice.profile||'Stammdaten einmalig einrichten';
  by('edit').hidden=!!invoice.payment||!invoice.profile||!by('profile').hidden;
  by('path').textContent=invoice.folder||'Noch kein Ordner gewählt';
  by('folder').hidden=!by('destination').hidden;
  if(batch)return;
  by('save').disabled=busy||!invoice.profile||!by('profile').hidden||!by('destination').hidden||invoice.saved;
  by('save').textContent=invoice.saved?'Gespeichert ✓':'ZUGFeRD-PDF speichern';
}
async function run(action,work){
  if(busy)return;
  busy=true;update();
  const target=invoice?'feedback':'status';
  status(target,action);
  try{await work();}
  catch(e){status(target,e instanceof TypeError?'Lokale Verbindung unterbrochen. Bitte neu starten.':e.message,'error');}
  finally{busy=false;update();}
}
function node(tag,text){
  const n=document.createElement(tag);n.textContent=text;return n;
}
function list(id,pairs){
  by(id).replaceChildren(...pairs.flatMap(([k,v])=>[node('dt',k),node('dd',v)]));
}
function profileView(s){
  by('stored').open=false;
  const p=s.payment?{...s.preset,...s.payment}:s.preset;
  by('stored').hidden=!!(batch&&s.payment)||!p;
  list('bank',p?[['Anschrift',p.street+', '+p.zip+' '+p.city],['Steuernummer',s.taxId],['IBAN',p.iban],['BIC',p.bic]]:[]);
  by('profile').hidden=!!s.profile;
  if(!s.profile)by('profile').reset();
  by('bic-field').hidden=!p;
  by('profile').elements.bic.required=!!p;
  by('profile-cancel').hidden=!s.profile;
  by('profile-hint').textContent=p&&document.body.dataset.launchMode!=='FirstRun'?'Änderungen gelten für diese und künftige Rechnungen. Die Steuernummer bleibt an das Profil gebunden.':'Die Angaben gelten für diese Sitzung.';
  by('profile-submit').textContent=p?'Stammdaten speichern':'Für Sitzung übernehmen';
}
function renderDetails(s){
  by('preview').src='data:image/png;base64,'+s.preview;
  by('buyer').textContent=[s.buyer,s.street,s.zip+' '+s.city].join('\n');
  list('facts',[['Rechnungsprofil',s.format],['Rechnungsdatum',s.date],
    ...(s.payment?[['Konto laut Rechnung',s.payment.iban+' · '+s.payment.bic]]:[]),
    ...(s.delivery?[['Leistungsdatum',s.delivery]]:[]),
    ...(s.order?[['Bestellung',s.order+' vom '+s.ordered]]:[['Referenz',s.reference.replace(/^Referenz: /,'')]])]);
  by('refs').textContent=[s.order?s.reference:'',s.supplier?'Lieferanten-Nr. '+s.supplier:s.order?'Verkäuferkennung: geprüfte Steuernummer':'','Steuernummer '+s.taxId,...s.otherReferences].filter(Boolean).join('\n');
  by('items').replaceChildren(...s.items.map(i=>{
    const row=node('div','');row.className='item';
    const heading=node('div','');heading.className='row';
    heading.append(node('b',i.article||i.details[0]),node('span',money(i.amount)));
    row.append(heading,node('small',i.quantity+' '+i.unit+' × '+money(i.price)+(i.billingUnit?' · als eine Abrechnungseinheit':'')));
    if(i.positionNote)row.prepend(node('strong',i.positionNote));
    if(i.dispatchText)row.append(node('small',i.dispatchText));
    if(i.details.length>2){
      const details=node('details','');details.append(node('summary',i.details[0]),node('p',i.details.slice(1).join('\n')));row.append(details);
    }else row.append(node('div',i.details.slice(i.article?0:1).join(' · ')));
    return row;
  }));
  list('totals',[...(s.freight?[['Positionen',money(s.net-s.freight)],['Porto und Verpackung',money(s.freight)]]:[]),
    ['Netto',money(s.net)],[s.taxPercent+' % USt',money(s.tax)],['Gesamt',money(s.gross)]]);
  by('terms').textContent=s.terms;
}
function show(s){
  by('destination').hidden=true;
  by('title').textContent='Rechnung '+s.number;
  renderDetails(s);
  profileView(s);
  by('drop').hidden=by('hint').hidden=true;
  by('review').hidden=by('another').hidden=false;
  status('feedback',s.folderError||'Daten mit dem Original vergleichen.',s.folderError?'error':'');
  status('status');
}
enableUploads(['convert-file'],input=>{
  if(busy)return;
  if(input.files.length){
    pendingCsv=null;
    by('source-form').hidden=true;
  }
  if(input.files.length>1){
    const files=Array.from(input.files);
    input.value='';
    startBatch(files);
    return;
  }
  const file=input.files[0];
  if(!file)return;
  input.value='';
  invoice=null;
  by('review').hidden=true;
  status('convert-file-message');
  run('Rechnung wird ausgelesen …',async()=>{
    const result=await request('read',file);
    if(result.pages){showCollection(file,result.pages);return;}
    invoice=result;
    show(invoice);
  });
});
by('another').onclick=()=>run('',async()=>{
  await request('reset');
  clearBatch();
  pendingCsv=null;
  by('source-form').hidden=true;
  by('convert-file').value='';
  by('profile').reset();
  by('destination').hidden=true;
  by('preview').removeAttribute('src');
  by('large').querySelector('img').removeAttribute('src');
  for(const id of ['buyer','facts','refs','items','totals','terms','bank','company','report','path','convert-file-message'])by(id).replaceChildren();
  invoice=null;
  status('status');status('feedback');
  by('review').hidden=by('another').hidden=true;
  by('drop').hidden=by('hint').hidden=false;
  by('title').textContent='Rechnung umwandeln';
});
by('edit').onclick=()=>{
  const form=by('profile');
  if(invoice.preset){
    for(const [key,value] of Object.entries({...invoice.preset,name:invoice.profile}))form.elements.namedItem(key).value=value;
  }
  by('stored').hidden=true;
  form.hidden=false;
  update();
  form.elements.namedItem('name').focus();
};
by('profile-cancel').onclick=()=>{
  profileView(invoice);
  status('feedback');
  update();
};
by('profile').onsubmit=e=>{
  e.preventDefault();
  const values=Object.fromEntries(new FormData(e.target));
  run('Angaben werden geprüft …',async()=>{
    const result=await request('profile',{id:invoice.id,...values});
    invoice.profile=result.name;
    invoice.preset=result.preset;
    profileView(invoice);
    status('feedback',result.preset?'Stammdaten gespeichert.'+(invoice.saved?' Die bereits gespeicherte PDF bleibt unverändert.':''):'Stammdaten für diese Sitzung übernommen.','ok');
  });
};
by('open').onclick=()=>run('',()=>request('open',{id:invoice.id}));
by('folder').onclick=()=>{
  by('directory').value=invoice.folder;
  by('destination').hidden=false;
  update();
  by('directory').select();
};
by('cancel').onclick=()=>{
  by('destination').hidden=true;
  status('feedback');
  update();
};
by('destination').onsubmit=e=>{
  e.preventDefault();
  run('Ordner wird geprüft …',async()=>{
    const result=await request('folder',{id:invoice.id,path:by('directory').value});
    if(invoice.folder!==result.folder)invoice.saved=false;
    invoice.folder=result.folder;
    by('destination').hidden=true;
    status('feedback','Speicherort übernommen.','ok');
  });
};
by('save').onclick=()=>batch?exportBatch():run('XML, PDF/A und Seitenbild werden geprüft …',async()=>{
  let result;
  try{result=await request('save',{id:invoice.id});}
  finally{recordRun(1,result?1:0,result?0:1);}
  invoice.saved=true;
  status('feedback','Geprüft und gespeichert · '+result.name,'ok');
});
by('zoom').onclick=by('preview').onclick=()=>{
  by('large').querySelector('img').src=by('preview').src;by('large').showModal();
};
by('close').onclick=()=>by('large').close();
const ping=setInterval(()=>request('ping').catch(()=>status('status','Sitzung beendet. Bitte InvoiceBridge neu starten.','error')),30000);
by('exit').onclick=async()=>{
  clearInterval(ping);
  sessionStorage.removeItem('access');
  document.body.replaceChildren(node('p','InvoiceBridge beendet. Du kannst diesen Tab schließen.'));
  await request('exit').catch(()=>{});
};
