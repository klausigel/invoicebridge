'use strict';
let batch=null;

function clearBatch(){
  batch=null;
  by('review').prepend(by('columns'));
  by('columns').hidden=false;
  by('entries').replaceChildren();
  by('batch').hidden=true;
}

function entry(file){
  const root=node('div','');
  root.className='entry';
  const check=document.createElement('input');
  check.type='checkbox';
  check.disabled=true;
  check.setAttribute('aria-label',file.name+' konvertieren');
  check.onchange=()=>{updateBatch();status('feedback');};
  const label=node('div',file.name);
  const amount=node('b','');
  const state=node('span','Wartet');
  const line=node('div','');
  line.className='entry-line';
  line.append(check,label,amount,state);
  root.append(line);
  by('entries').append(root);
  return {root,check,label,amount,state,fileName:file.name};
}

function mark(row,state,message){
  row.root.dataset.state=state;
  row.state.textContent=message;
  if(state==='saved'||state==='blocked'){
    row.check.checked=false;
    row.check.disabled=true;
  }
}

function describe(row,s){
  row.data=s;
  row.check.checked=true;
  row.amount.textContent=money(s.gross);
  const button=node('button','Rechnung '+s.number+' · '+s.date);
  button.className='link';
  button.setAttribute('aria-expanded','false');
  button.setAttribute('aria-controls','columns');
  button.onclick=()=>{
    const opened=button.getAttribute('aria-expanded')==='true';
    for(const other of by('entries').querySelectorAll('button[aria-expanded]'))other.setAttribute('aria-expanded','false');
    by('columns').hidden=opened;
    if(!opened){
      renderDetails(s);
      row.root.append(by('columns'));
      button.setAttribute('aria-expanded','true');
    }
  };
  row.label.replaceChildren(button,node('small',s.format+' · '+s.buyer));
  mark(row,'ready','Bereit');
}

function pendingRows(){
  return batch.filter(r=>r.check.checked&&r.data&&!['saved','blocked'].includes(r.root.dataset.state));
}

function updateBatch(){
  for(const row of batch)row.check.disabled=busy||!row.data||['saved','blocked'].includes(row.root.dataset.state);
  const count=pendingRows().length;
  by('save').disabled=busy||!count||!invoice?.profile||!by('profile').hidden||!by('destination').hidden;
  by('save').textContent=count?'Auswahl konvertieren ('+count+')':'Keine Auswahl';
  if(!busy){
    reportIssues();
    const saved=batch.filter(r=>r.root.dataset.state==='saved').length;
    const blocked=batch.filter(r=>r.root.dataset.state==='blocked').length;
    by('batch-count').textContent=[count+' ausgewählt',saved&&saved+' gespeichert',blocked&&blocked+' zurückgestellt'].filter(Boolean).join(' · ');
    by('progress').hidden=true;
    by('batch-note').textContent=invoice?'Rechnungsnummer anklicken zum Prüfen. Häkchen entfernen, um einzelne Belege auszulassen.':'Keine Rechnung freigegeben. Hinweise in der Liste prüfen und über „Neuer Vorgang“ erneut starten.';
  }
}

function progress(done,total,action){
  by('progress').hidden=false;
  by('progress').max=total;
  by('progress').value=done;
  by('batch-count').textContent=done+' von '+total+' '+action;
}

function issues(){
  return batch.filter(row=>['blocked','error'].includes(row.root.dataset.state));
}
function reportIssues(){
  const errors=issues();
  by('failures').hidden=errors.length===0;
  by('report').hidden=true;
  by('failures').textContent='Fehlerbericht anzeigen ('+errors.length+')';
  by('report').replaceChildren(...errors.map(row=>node('li',row.fileName+' · '+row.state.textContent)));
  by('retry').hidden=!errors.some(row=>row.root.dataset.state==='error');
  by('retry').disabled=busy||!by('profile').hidden||!by('destination').hidden;
}
by('failures').onclick=()=>{
  by('report').hidden=!by('report').hidden;
  by('failures').textContent=by('report').hidden?'Fehlerbericht anzeigen ('+issues().length+')':'Fehlerbericht schließen';
};
by('retry').onclick=()=>{
  const failed=batch.filter(row=>row.root.dataset.state==='error');
  for(const row of batch)row.check.checked=failed.includes(row);
  exportBatch();
};

function accept(row,s,csv){
  if(s.duplicate){
    const message=s.conflict?'Gleiche Nummer, abweichender Inhalt. Separat prüfen.':'Identische Kopie · übersprungen';
    if(s.conflict)mark(batch.find(r=>r.data?.id===s.duplicate),'blocked',message);
    mark(row,'blocked',message);
  }else{
    describe(row,s);
    if(csv){row.label.append(node('small',s.original));mark(row,'ready','Abgeglichen');}
    invoice??=s;
  }
  if(s.page)row.label.append(node('small',row.fileName+' · Seite '+s.page));
}

function showCollection(file,pages){
  beginBatch([file],false);
  by('batch-heading').textContent=pages.length+' Rechnungen aus einer PDF';
  pages.forEach((s,i)=>{
    if(i)batch.push(entry(file));
    accept(batch[i],s,false);
  });
  by('review').hidden=false;
  by('destination').hidden=true;
  profileView(invoice);
  status('status');
  status('feedback',invoice.folderError||'',invoice.folderError?'error':'');
}

function beginBatch(files,csv){
  invoice=null;
  by('title').textContent=csv?'CSV-Abgleich':'Stapelverarbeitung';
  by('drop').hidden=by('hint').hidden=by('columns').hidden=by('review').hidden=true;
  by('another').hidden=by('batch').hidden=false;
  by('batch-heading').textContent=files.length+(csv?' Rechnungen aus der CSV':' Dateien');
  by('batch-note').textContent='Rechnungsdaten und Beträge werden geprüft …';
  by('retry').hidden=by('failures').hidden=by('report').hidden=true;
  batch=files.map(entry);
}

function startBatch(files,csv=false){
  if(files.length>50){status('status','Bitte höchstens 50 PDFs auf einmal auswählen.','error');return;}
  beginBatch(files,csv);
  const initial=batch.slice();
  progress(0,files.length,'gelesen');
  return run('',async()=>{
    if(!csv)await request('reset');
    for(const [index,file] of files.entries()){
      const row=initial[index];
      mark(row,'running','Wird gelesen …');
      try{
        if(csv&&file.error)throw Error(file.error);
        if(!csv&&(!fileMedia(by('convert-file'),file)||!file.size||file.size>maxFileSize))
          throw Error('Bitte eine PDF bis 1 MiB wählen.');
        const s=csv?await request('match',{id:file.id}):await request('append',file);
        if(s.pages){
          const extra=s.pages.slice(1).map(()=>entry(file));
          const at=batch.indexOf(row);
          batch.splice(at+1,0,...extra);
          row.root.after(...extra.map(r=>r.root));
          s.pages.forEach((part,i)=>accept(batch[at+i],part,false));
          by('batch-heading').textContent=batch.length+' Einträge aus '+files.length+' Dateien';
        }else accept(row,s,csv);
      }catch(e){mark(row,'blocked',e.message);}
      progress(index+1,files.length,'gelesen');
    }
    if(invoice){
      by('review').hidden=false;
      by('destination').hidden=true;
      profileView(invoice);
      status('feedback',invoice.folderError||'',invoice.folderError?'error':'');
    }
  });
}

function exportBatch(){
  const rows=pendingRows();
  if(!rows.length)return;
  run('Konvertierung läuft …',async()=>{
    const indexed=new Map(rows.map(r=>[r.data.id,r]));
    rows.forEach(r=>mark(r,'queued','Wartet'));
    progress(0,rows.length,'bearbeitet');
    let done=0,ok=0;
    try{
      const body=await request('batch',[...indexed.keys()],true);
      const reader=body.pipeThrough(new TextDecoderStream()).getReader();
      let pending='';
      for(;;){
        const part=await reader.read();
        if(part.done)break;
        const lines=(pending+part.value).split('\n');
        pending=lines.pop();
        for(const line of lines){
          const {id,state,message}=JSON.parse(line);
          const row=indexed.get(id);
          mark(row,state,state==='saved'?'Gespeichert ✓':message);
          if(state==='saved'){ok++;row.state.title=message;}
          if(state!=='running')progress(++done,rows.length,'bearbeitet');
        }
      }
      if(done!==rows.length)throw Error('Verbindung unterbrochen. Bitte Ausgabeordner prüfen.');
      status('feedback',ok+' von '+done+' gespeichert'+(ok===done?'.':' · Fehler siehe Liste.'),ok===done?'ok':'error');
    }finally{
      recordRun(rows.length,ok,rows.length-ok);
      for(const row of rows)if(['queued','running'].includes(row.root.dataset.state))
        mark(row,'error','Status unklar · Ausgabeordner prüfen');
    }
  });
}
