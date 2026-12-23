'use strict';
let pendingCsv=null, sourcePath='';
function showSource(path){
  sourcePath=path||'';
  by('source-path').textContent=sourcePath||'Einmalig für die automatische Suche auswählen. Für PDFs nicht erforderlich.';
  by('change-source').textContent=sourcePath?'Ordner ändern':'Ordner festlegen';
}
function editSource(){
  by('source-form').hidden=false;
  by('source-input').value=sourcePath;
  by('source-submit').textContent=pendingCsv?'Speichern und PDFs suchen':'Ordner speichern';
  by('source-input').focus();
}
const startup=request('first-run');
const sourceLoaded=startup.then(r=>showSource(r.source)).catch(()=>showSource(''));
by('change-source').onclick=async()=>{await sourceLoaded;editSource();};
by('source-cancel').onclick=()=>{
  pendingCsv=null;
  by('source-form').hidden=true;
  status('status');
};
by('browse-source').onclick=()=>run('Im Windows-Dialog den Rechnungsordner auswählen …',async()=>{
  const result=await request('source/browse');
  if(result.path)by('source-input').value=result.path;
  status('status');
});
by('source-form').onsubmit=async e=>{
  e.preventDefault();
  await run('Ordner wird geprüft …',async()=>{
    showSource((await request('source/save',{path:by('source-input').value})).path);
    by('source-form').hidden=true;
    status('status','PDF-Ordner gespeichert.','ok');
  });
  if(by('source-form').hidden&&pendingCsv)await importCsv(pendingCsv);
};
async function importCsv(file){
  if(busy)return;
  by('review').hidden=true;
  status('convert-file-message');
  if(!file.size||file.size>maxFileSize){
    pendingCsv=null;
    status('status','Bitte eine CSV zwischen 1 Byte und 1 MiB auswählen.','error');
    return;
  }
  pendingCsv=file;
  await sourceLoaded;
  if(!sourcePath||!by('source-form').hidden){
    editSource();
    status('status','CSV ausgewählt. Bitte den Ordner mit den Original-PDFs festlegen.');
    return;
  }
  let scan;
  await run('Originale im PDF-Ordner und seinen Unterordnern werden gesucht …',async()=>{
    scan=await request('csv',file);
    pendingCsv=null;
    status('status');
  });
  if(!scan)pendingCsv=null;
  if(scan){
    await startBatch(scan.entries.map(x=>({...x,name:'Rechnung '+x.number})),true);
    if(scan.skipped)status('status',scan.skipped+' weitere PDF-Datei(en) im Ordner waren nicht lesbar.');
  }
}
function selectCsv(files){
  if(files.length!==1||!files[0].name.toLowerCase().endsWith('.csv')){
    pendingCsv=null;
    status('status','Bitte eine CSV oder bis zu 50 PDFs getrennt auswählen.','error');
    return;
  }
  importCsv(files[0]);
}
by('csv-file').onchange=e=>{
  selectCsv(e.target.files);
  e.target.value='';
};
const csvDrop=by('csv-drop');
csvDrop.ondragover=e=>{e.preventDefault();csvDrop.setAttribute('data-dragging','');};
csvDrop.ondragleave=()=>csvDrop.removeAttribute('data-dragging');
by('choices').addEventListener('drop',e=>{
  csvDrop.removeAttribute('data-dragging');
  by('drop').removeAttribute('data-dragging');
  const files=e.dataTransfer.files;
  if(busy){e.preventDefault();e.stopPropagation();return;}
  if(Array.from(files).some(f=>f.name.toLowerCase().endsWith('.csv'))){
    e.preventDefault();e.stopPropagation();selectCsv(files);
  }else if(csvDrop.contains(e.target)){
    e.preventDefault();e.stopPropagation();
    by('convert-file').files=files;
    by('convert-file').dispatchEvent(new Event('change'));
  }
},true);
