'use strict';
const settings=by('settings');
let setup;
const fields=['name','street','zip','city','vatId'];
function recordRun(total,saved,failed){
  const time=new Date().toLocaleTimeString('de-DE');
  const log=by('events');
  log.prepend(node('li',time+' · '+saved+' von '+total+' gespeichert · '+failed+' fehlgeschlagen'));
  if(log.children.length>20)log.lastElementChild.remove();
}
async function configure(work,master=false){
  if(busy)return;
  busy=true;
  update();
  status('setting-status');
  status('master-status');
  try{await work();}
  catch(e){status(master?'master-status':'setting-status',e instanceof TypeError?'Verbindung unterbrochen. Bitte neu starten.':e.message,'error');}
  finally{busy=false;update();}
}
function accountRow(account={}){
  const row=by('accounts').insertRow();
  function field(key,title){
    const input=document.createElement('input');
    input.setAttribute('aria-label',title);
    input.dataset.key=key;
    input.spellcheck=false;
    const cell=row.insertCell();
    cell.dataset.title=title;
    cell.append(input);
    return input;
  }
  const main=field('isDefault','Standard');
  main.type='radio';main.name='default-account';main.required=true;
  main.checked=account.isDefault===true;
  const label=field('label','Bezeichnung');
  label.placeholder='Optional';label.value=account.label||'';
  for(const key of ['iban','bic']){
    const input=field(key,key.toUpperCase());
    input.required=true;input.value=account[key]||'';
  }
  const remove=node('button','Entfernen');
  remove.className='link';remove.type='button';
  remove.onclick=()=>{
    if(by('accounts').rows.length===1){status('master-status','Mindestens ein Konto ist erforderlich.','error');return;}
    const wasDefault=main.checked;
    row.remove();
    if(wasDefault)status('master-status','Bitte ein neues Standardkonto wählen.','error');
    by('confirmed').checked=false;
  };
  row.insertCell().append(remove);
  return label;
}
function accountValues(){
  return Array.from(by('accounts').rows,row=>Object.fromEntries(Array.from(row.querySelectorAll('input'),
    input=>[input.dataset.key,input.type==='radio'?input.checked:input.value.trim()])));
}
by('add-account').onclick=()=>{by('confirmed').checked=false;accountRow().focus();};
by('master-form').oninput=e=>{
  if(e.target!==by('confirmed'))by('confirmed').checked=false;
  status('master-status');
};
by('preferences').onclick=()=>openSettings();
enableUploads(['sample-file'],input=>{
  const file=input.files[0];input.value='';
  if(!file||busy)return;
  status('sample-file-message');
  openSettings(file);
});
function openSettings(sample){
  status('master-status');
  by('sample-note').hidden=true;
  by('setting-title').textContent='Einstellungen';
  by('master').hidden=by('standard').hidden=true;
  by('master').open=by('activity').open=false;
  by('diagnosis').textContent='Einstellungen werden geladen …';
  settings.showModal();
  settings.scrollTop=0;
  configure(async()=>{
    setup=await request('settings');
    by('diagnosis').textContent='Version '+setup.version+' · '+(setup.missing.length?'Fehlende Komponenten: '+setup.missing.join(', '):'Alle lokalen Prüfwerkzeuge vorhanden');
    by('standard').hidden=false;
    by('standard-path').value=setup.folder;
    if(setup.folderError)status('setting-status',setup.folderError,'error');
    by('tax-entry').hidden=!!setup.profile;
    by('m-tax').required=!setup.profile;
    by('m-tax').value=invoice?.taxId||'';
    const fresh=!setup.profile;
    by('setting-title').textContent=fresh?'Firma einrichten':'Einstellungen';
    by('master').hidden=false;
    by('master').open=fresh;
    by('confirmation').hidden=!fresh;
    by('confirmed').required=fresh;
    by('confirmed').checked=false;
    by('save-master').textContent=fresh?'Bestätigen und einrichten':'Stammdaten speichern';
    by('master').querySelector('summary').textContent=fresh?'Firmendaten prüfen':'Firmendaten bearbeiten';
    by('tax-label').textContent=fresh?'Ergänze fehlende Angaben und prüfe sie anhand deiner Unterlagen.':'Steuernummer '+setup.profile.taxId+' · fest zugeordnet';
    for(const field of fields)by('m-'+field).value=setup.profile?.[field]||'';
    by('accounts').replaceChildren();
    for(const account of setup.accounts?.length?setup.accounts:[{isDefault:true}])accountRow(account);
    if(sample&&fresh){
      const draft=await request('settings/sample',sample);
      for(const field of fields)by('m-'+field).value=draft[field]||'';
      by('m-tax').value=draft.taxId;
      if(draft.account){by('accounts').replaceChildren();accountRow(draft.account);}
      by('sample-note').hidden=false;
      by('tax-label').textContent='';
      by('sample-note').textContent=draft.format+' · '+(draft.account
        ?'Vorschlag aus der Musterrechnung. Bitte alle Angaben vor dem Speichern prüfen.'
        :'Die Steuernummer wurde erkannt. Bitte Firma, Anschrift und Konto ergänzen. Die USt-IdNr. des Empfängers bleibt unberücksichtigt.');
    }
    if(!by('events').children.length)by('activity').querySelector('summary').textContent='Noch keine Exporte in dieser Sitzung';
    else by('activity').querySelector('summary').textContent='Letzte Exporte dieser Sitzung';
  });
};
by('dismiss').onclick=()=>settings.close();
settings.oncancel=e=>{if(busy)e.preventDefault();};
settings.onclose=()=>{setup=null;by('accounts').replaceChildren();by('master-form').reset();by('tax-label').textContent='';};
by('default-path').onclick=()=>{by('standard-path').value=setup.defaultFolder;};
by('standard').onsubmit=e=>{
  e.preventDefault();
  configure(async()=>{
    const result=await request('settings/output',{path:by('standard-path').value});
    setup.folder=by('standard-path').value=result.folder;
    if(invoice){
      if(invoice.folder!==result.folder)invoice.saved=false;
      invoice.folder=result.folder;
      by('destination').hidden=true;
      status('feedback');
    }
    status('setting-status',document.body.dataset.launchMode==='FirstRun'?'Ausgabeordner für diese Sitzung gespeichert.':'Standardordner dauerhaft gespeichert.','ok');
  });
};
by('master-form').onsubmit=e=>{
  e.preventDefault();
  configure(async()=>{
    const values=Object.fromEntries(fields.map(field=>[field,by('m-'+field).value]));
    const accounts=accountValues();
    const fresh=!setup.profile;
    if(fresh&&by('standard-path').value!==setup.folder){
      const saved=await request('settings/output',{path:by('standard-path').value});
      setup.folder=by('standard-path').value=saved.folder;
      if(invoice)invoice.folder=saved.folder;
    }
    const result=await request('settings/profile',{id:setup.revision,taxId:by('m-tax').value,...values,
      accounts,confirmed:by('confirmed').checked});
    setup.revision=result.revision;
    setup.profile={...values,taxId:result.taxId};
    by('confirmation').hidden=true;
    by('confirmed').required=false;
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
    if(fresh){settings.close();status('status','Firma eingerichtet. Du kannst jetzt Rechnungen auswählen.','ok');return;}
    status('setting-status','Stammdaten gespeichert. Bereits exportierte PDFs bleiben unverändert.','ok');
  },true);
};
by('setup').onclick=()=>by('preferences').click();
startup.then(result=>{
  if(result.launchMode){
    const first=result.launchMode==='FirstRun';
    const label=first?'Erstinstallation':'Entwicklung';
    document.title+=' · '+label;
    document.body.dataset.launchMode=result.launchMode;
    const notice=by('launch-mode');
    notice.hidden=false;
    notice.textContent=first
      ? 'Erstinstallation · Einstellungen gelten nur für diesen Start. Exportierte PDFs bleiben erhalten.'
      : 'Entwicklung · Eigene Einstellungen für dieses Windows-Konto';
    if(first){
      by('source-persistence').textContent='Die Auswahl gilt nur für diesen Start.';
      document.querySelector('label[for="directory"]').textContent='Ausgabeordner für diese Sitzung';
    }
  }
  by('format-name').textContent=result.format;
  by('pdf-format').textContent=result.pdfFormat;
  by('csv-format').textContent=result.csvFormat;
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
