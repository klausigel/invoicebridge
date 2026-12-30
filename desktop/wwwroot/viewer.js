'use strict';
(()=>{
  let file,page=1,count=0,download;
  const format=(value,digits=2)=>{
    if(!value)return '–';
    if(!/^-?\d+(\.\d+)?$/.test(value))return value;
    const [int,fraction='']=value.split('.');
    const dec=fraction.replace(/0+$/,'').padEnd(digits,'0');
    return int.replace(/\B(?=(\d{3})+(?!\d))/g,'.')+(dec?','+dec:'');
  };
  function switchMode(view){
    if(busy)return;
    by('viewer').hidden=!view;
    by('converter').hidden=view;
    by('view-mode').setAttribute('aria-pressed',String(view));
    by('create-mode').setAttribute('aria-pressed',String(!view));
    if(!view)hideCode();
  }
  by('create-mode').onclick=()=>switchMode(false);
  by('view-mode').onclick=()=>switchMode(true);
  function hideCode(){
    by('view-code').hidden=true;
    by('view-qr').setAttribute('aria-expanded','false');
    by('view-qr').textContent='GiroCode anzeigen';
  }
  function reset(){
    file=download=null;
    page=1;count=0;
    by('view-start').hidden=false;
    by('view-reset').hidden=by('view-result').hidden=true;
    by('view-report').open=false;
    for(const id of ['view-image','view-code img','large img'])document.querySelector('#'+id).removeAttribute('src');
    for(const id of ['view-data','view-checks','view-kind','view-number','view-due','view-filename','view-message','page-error'])by(id).replaceChildren();
    by('view-report').querySelector('summary').textContent='';
    hideCode();
  }
  by('view-reset').onclick=()=>{reset();by('view-file').focus();};
  function showReport(checks){
    const report=by('view-report');
    const bad=checks.some(c=>c.state==='bad'),unknown=checks.some(c=>c.state==='unknown');
    const hints=checks.some(c=>c.messages.length);
    report.dataset.state=bad?'bad':unknown?'unknown':'ok';
    report.open=bad||unknown||hints;
    report.querySelector('summary').textContent=bad?'Prüfung mit Fehlern':unknown?'Prüfung unvollständig':
      hints?'Technische Prüfung bestanden · Hinweise beachten':'Technische Prüfung bestanden';
    for(const c of checks){
      const section=node('section','');
      section.dataset.state=c.state;
      section.append(node('b',c.name),node('span',({ok:'Bestanden',bad:'Fehler',unknown:'Nicht geprüft'})[c.state]));
      for(const m of c.messages)section.append(node('p',m));
      by('view-checks').append(section);
    }
    by('view-checks').append(node('small','Die Prüfung bestätigt weder die Echtheit noch die Kontoverbindung. '+(count?'PDF und XML bitte selbst vergleichen.':'Angaben vor der Zahlung selbst prüfen.')));
  }
  function details(v){
    const data=by('view-data');
    const amount=x=>x?format(x)+' '+v.currency:'–';
    function facts(title,pairs){
      const dl=node('dl','');
      for(const [key,value] of pairs)if(value)dl.append(node('dt',key),node('dd',value));
      if(!dl.children.length)return;
      if(title)data.append(node('h3',title));
      data.append(dl);
    }
    const parties=node('div','');parties.className='parties';
    for(const [title,p] of [['Aussteller',v.seller],['Empfänger',v.buyer]]){
      const col=node('div','');
      col.append(node('small',title),node('b',p.name||'Nicht angegeben'),node('div',[p.street,p.city,p.country,p.vat,p.contact].filter(Boolean).join('\n')));
      parties.append(col);
    }
    data.append(parties);
    facts('',[['Rechnungsdatum',v.issued||'–'],['Lieferdatum',v.delivery],['Fällig am',v.dueDate],['Bestellung',v.order],['Käuferreferenz',v.buyerReference]]);
    data.append(node('h3','Positionen ('+v.items.length+')'));
    const units=new Map(Object.entries({H87:'Stück',C62:'Einheiten',HUR:'Std.',DAY:'Tage',MON:'Monate',KGM:'kg',MTR:'m',MTK:'m²',LTR:'l',MIN:'Min.'}));
    for(const item of v.items){
      const line=node('div','');line.className='view-line';
      line.append(node('b',item.name||'Ohne Bezeichnung'),node('b',amount(item.amount)));
      if(item.detail)line.append(node('div',item.detail));
      line.append(node('small',[item.quantity&&format(item.quantity,0)+' '+(units.get(item.unit)||item.unit),item.price&&'Preis '+amount(item.price),item.rate&&format(item.rate,0)+' % USt'].filter(Boolean).join(' · ')));
      data.append(line);
    }
    const nonzero=x=>x&&Number(x)!==0?amount(x):'';
    facts('Beträge',[['Nachlässe',nonzero(v.discount)],['Zuschläge',nonzero(v.charges)],['Netto',amount(v.net)],
      ...v.taxes.map(t=>[t.rate?'USt '+format(t.rate,0)+' % auf '+amount(t.basis):'Steuer',[amount(t.amount),t.reason].filter(Boolean).join(' · ')]),
      ...(v.taxes.length!==1?[['Steuer gesamt',amount(v.tax)]]:[]),['Brutto',amount(v.gross)],['Bereits bezahlt',nonzero(v.paid)],['Zahlbetrag',amount(v.due)]]);
    if(v.notes.length){
      const notes=node('details','');notes.append(node('summary','Rechnungsvermerke ('+v.notes.length+')'));
      for(const note of v.notes)notes.append(node('p',note));
      data.append(notes);
    }
    if(v.accounts.length||v.terms||v.reference)data.append(node('h3','Zahlung'));
    facts('',[['Zahlungsbedingungen',v.terms],['Verwendungszweck',v.reference]]);
    const methods=new Map([['58','SEPA-Überweisung'],['30','Überweisung'],['10','Barzahlung'],['59','SEPA-Lastschrift'],['48','Kartenzahlung']]);
    for(const a of v.accounts){
      const method=methods.get(a.code);
      facts('',[['Zahlungsart',method||(a.code?'Code '+a.code:'')],['Kontoinhaber',a.holder],['IBAN',a.iban],['BIC',a.bic]]);
    }
  }
  async function renderPage(n){
    const img=by('view-image');
    img.hidden=by('view-zoom').hidden=true;
    by('page-error').textContent='Seite wird geladen …';
    by('view-counter').textContent='Seite '+n+' von '+count;
    by('view-prev').hidden=n<=1;by('view-next').hidden=n>=count;
    page=n;
    try{
      const data=await request('view/page?number='+n,file);
      img.src='data:image/png;base64,'+data.image;
      img.hidden=by('view-zoom').hidden=false;
      by('page-error').textContent='';
    }catch{by('page-error').textContent='Seitenansicht nicht verfügbar. Öffne das Original zum Vergleich im PDF-Programm.';}
  }
  async function execute(fn){
    if(busy)return;
    busy=true;update();
    try{await fn();}
    catch(e){
      reset();
      status('view-message',e instanceof TypeError?'Datei konnte nicht geöffnet werden. Bitte erneut versuchen.':e.message,'error');
    }finally{busy=false;update();}
  }
  function open(files){
    if(busy||!files.length)return;
    reset();
    if(files.length!==1||!/\.(pdf|xml)$/i.test(files[0].name))return status('view-message','Bitte genau eine PDF- oder XML-Datei auswählen.','error');
    file=files[0];
    if(!file.size||file.size>(/\.pdf$/i.test(file.name)?10:1)*1048576)return status('view-message','Bitte eine nicht leere PDF bis 10 MiB oder XML bis 1 MiB auswählen.','error');
    execute(async()=>{
      by('view-start').hidden=true;
      status('view-message','Rechnungsdaten werden lokal gelesen und geprüft …','working');
      const result=await request('view',file);
      const v=result.invoice;
      count=result.pages;
      const hybrid=result.checks.find(c=>c.name.startsWith('ZUGFeRD'));
      by('view-kind').textContent=[count?(hybrid?.state==='ok'?'ZUGFeRD':'PDF mit XML'):'XML',v.profile==='XRechnung'?v.profile:'',v.syntax].filter(Boolean).join(' · ');
      by('view-number').textContent=(v.type==='381'?'Gutschrift ':v.type==='380'?'Rechnung ':'Beleg ')+(v.number||'ohne Nummer');
      by('view-filename').textContent=file.name;
      by('view-due').textContent=v.due?format(v.due)+' '+v.currency:'Nicht angegeben';
      showReport(result.checks);
      details(v);
      by('view-original').hidden=!count;
      by('view-columns').classList.toggle('with-pdf',!!count);
      by('view-pages').hidden=count<=1;
      download=result.attachment;
      by('view-xml').hidden=!download;
      by('view-pay').hidden=!result.qr;
      if(result.qr)by('view-code').querySelector('img').src='data:image/png;base64,'+result.qr;
      status('view-message');
      by('view-result').hidden=by('view-reset').hidden=false;
      if(count)await renderPage(1);
    });
  }
  by('view-file').onchange=e=>{open(Array.from(e.target.files));e.target.value='';};
  const drop=by('view-drop');
  drop.ondragover=e=>{e.preventDefault();drop.dataset.dragging='';};
  drop.ondragleave=()=>delete drop.dataset.dragging;
  drop.ondrop=e=>{e.preventDefault();delete drop.dataset.dragging;open(Array.from(e.dataTransfer.files));};
  by('view-prev').onclick=()=>execute(()=>renderPage(page-1));
  by('view-next').onclick=()=>execute(()=>renderPage(page+1));
  by('view-zoom').onclick=by('view-image').onclick=()=>{
    by('large').querySelector('img').src=by('view-image').src;by('large').showModal();
  };
  by('view-qr').onclick=()=>{
    if(!by('view-code').hidden)return hideCode();
    by('view-code').hidden=false;
    by('view-qr').textContent='GiroCode ausblenden';
    by('view-qr').setAttribute('aria-expanded','true');
  };
  by('view-xml').onclick=()=>{
    if(!download)return;
    const link=document.createElement('a');
    link.download=file.name.replace(/\.[^.]+$/,'')+'.xml';
    link.href=URL.createObjectURL(new Blob([Uint8Array.from(atob(download),s=>s.charCodeAt(0))],{type:'application/xml'}));
    link.click();setTimeout(()=>URL.revokeObjectURL(link.href),30000);
  };
})();
