'use strict';
const settings=by('settings');
let setup;
const fields=['name','street','zip','city','iban','bic'];
function recordRun(total,saved,failed){
  const time=new Date().toLocaleTimeString('de-DE');
  const log=by('events');
  log.prepend(node('li',time+' · '+saved+' von '+total+' gespeichert · '+failed+' fehlgeschlagen'));
  if(log.children.length>20)log.lastElementChild.remove();
}
async function configure(work){
  if(busy)return;
  busy=true;
  update();
  status('setting-status');
  try{await work();}
  catch(e){status('setting-status',e instanceof TypeError?'Verbindung unterbrochen. Bitte neu starten.':e.message,'error');}
  finally{busy=false;update();}
}
by('preferences').onclick=()=>{
  by('master').hidden=by('standard').hidden=true;
  by('master').open=by('activity').open=false;
  by('diagnosis').textContent='Einstellungen werden geladen …';
  settings.showModal();
  configure(async()=>{
    setup=await request('settings');
    by('diagnosis').textContent='Version '+setup.version+' · '+(setup.missing.length?'Fehlende Komponenten: '+setup.missing.join(', '):'Alle lokalen Prüfwerkzeuge vorhanden');
    by('standard').hidden=false;
    by('standard-path').value=setup.folder;
    if(setup.folderError)status('setting-status',setup.folderError,'error');
    by('tax-entry').hidden=!!setup.profile;
    by('m-tax').required=!setup.profile;
    by('m-tax').value=invoice?.taxId||'';
    if(setup.profile){
      by('master').hidden=false;
      by('tax-label').textContent='Steuernummer '+setup.profile.taxId+' · fest zugeordnet';
      for(const field of fields)by('m-'+field).value=setup.profile[field];
    }else{
      by('master').hidden=false;
      by('master').open=true;
      by('tax-label').textContent='Bitte Firma und Kontoverbindung mit bestätigten Stammdaten abgleichen. Die Daten bleiben auf diesem PC.';
    }
    if(!by('events').children.length)by('activity').querySelector('summary').textContent='Noch keine Exporte in dieser Sitzung';
    else by('activity').querySelector('summary').textContent='Letzte Exporte dieser Sitzung';
  });
};
by('dismiss').onclick=()=>settings.close();
settings.oncancel=e=>{if(busy)e.preventDefault();};
settings.onclose=()=>{setup=null;by('master-form').reset();by('tax-label').textContent='';};
by('default-path').onclick=()=>{by('standard-path').value=setup.defaultFolder;};
by('standard').onsubmit=e=>{
  e.preventDefault();
  configure(async()=>{
    const result=await request('settings/output',{path:by('standard-path').value});
    by('standard-path').value=result.folder;
    if(invoice){
      if(invoice.folder!==result.folder)invoice.saved=false;
      invoice.folder=result.folder;
      by('destination').hidden=true;
      status('feedback');
    }
    status('setting-status','Standardordner dauerhaft gespeichert.','ok');
  });
};
by('master-form').onsubmit=e=>{
  e.preventDefault();
  configure(async()=>{
    const values=Object.fromEntries(fields.map(field=>[field,by('m-'+field).value]));
    const result=await request('settings/profile',{id:setup.revision,taxId:by('m-tax').value,...values});
    by('welcome').hidden=true;
    by('tax-entry').hidden=true;
    by('m-tax').required=false;
    by('tax-label').textContent='Steuernummer '+result.taxId+' · fest zugeordnet';
    if(invoice?.taxId===result.taxId){
      invoice.profile=result.name;
      invoice.preset=result.preset;
      profileView(invoice);
    }
    by('master').open=false;
    status('setting-status','Stammdaten gespeichert. Bereits exportierte PDFs bleiben unverändert.','ok');
  });
};
by('setup').onclick=()=>by('preferences').click();
request('first-run').then(result=>{
  by('welcome').hidden=!result.setup;
  if(result.customer){
    document.body.classList.add('pilot');
    if(result.conflict){
      by('pilot').hidden=false;
      by('pilot').textContent=result.conflict;
      by('drop').hidden=by('preferences').hidden=true;
      by('convert-file').disabled=true;
    }
    return;
  }
  if(!result.pilot)return;
  document.title+=' · TEST';
  document.body.classList.add('pilot');
  by('pilot').hidden=false;
  by('pilot').textContent='TEST · '+(result.conflict||'Nur für Musterrechnungen mit Testdaten. Keine Ausgabe versenden.');
  if(result.conflict){
    by('drop').hidden=by('preferences').hidden=true;
    by('convert-file').disabled=true;
  }
}).catch(()=>{by('pilot').hidden=false;by('pilot').textContent='Start fehlgeschlagen. Bitte InvoiceBridge neu öffnen.';});
