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
    rows=[];lastButton=null;stopping=false;
    by('in-stop').hidden=true;
    by('in-sort').value='due';
    by('inbox').hidden=by('in-progress').hidden=true;
    by('in-list').replaceChildren();by('in-totals').replaceChildren();
    by('view-start').hidden=false;by('view-reset').hidden=true;
    clearDetail();
  }
  function clearDetail(){
    file=download=null;
    page=1;count=0;
    by('view-result').hidden=true;
    by('in-alert').replaceChildren();
    by('view-report').open=false;
    for(const id of ['view-image','view-code img','large img'])document.querySelector('#'+id).removeAttribute('src');
    for(const id of ['view-data','view-checks','view-kind','view-number','view-due','view-filename','view-message','page-error'])by(id).replaceChildren();
    by('view-status').firstElementChild.textContent='';
    hideCode();
  }
  by('view-reset').onclick=()=>{reset();by('view-file').focus();};
  by('view-status').onclick=()=>{
    const report=by('view-report');
    report.open=true;
    report.querySelector('summary').focus({preventScroll:true});
    report.scrollIntoView({block:'start'});
  };
  function showReport(checks){
    const report=by('view-report'),statusBar=by('view-status'),body=by('view-checks');
    const bad=checks.some(c=>c.state==='bad'),unknown=checks.some(c=>c.state==='unknown');
    const findings=new Map();
    for(const c of checks){
      const section=node('section','');
      section.dataset.state=c.state;
      section.append(node('b',c.name),node('span',({ok:'Bestanden',bad:'Fehler',unknown:'Nicht geprüft'})[c.state]));
      body.append(section);
      for(const message of c.messages){
        if(!findings.has(message))findings.set(message,[]);
        findings.get(message).push(c.name);
      }
    }
    const n=findings.size;
    report.dataset.state=statusBar.dataset.state=bad?'bad':unknown?'unknown':'ok';
    report.open=bad||unknown||n>0;
    statusBar.firstElementChild.textContent=bad?'Prüfung mit Fehlern':unknown?'Prüfung unvollständig':
      'Technische Prüfung bestanden'+(n?' · '+n+(n===1?' Hinweis':' Hinweise'):'');
    const groups=new Map();
    for(const [text,sources] of findings){
      const title=sources.map(s=>s.split(' · ')[0]).join(' und ');
      if(!groups.has(title))groups.set(title,[]);
      groups.get(title).push(text);
    }
    for(const [title,messages] of groups){
      body.append(node('h3',(bad||unknown?'Meldungen':'Hinweise')+' für '+title));
      const list=node('ul','');
      for(const text of messages){
        const li=node('li','');
        const parts=/^([A-Z0-9-]+) · (.+)$/.exec(text);
        if(parts)li.append(node('span',parts[2]),node('code',parts[1]));
        else li.textContent=text;
        list.append(li);
      }
      body.append(list);
    }
    body.append(node('small','Die Prüfung bestätigt weder die Echtheit noch die Kontoverbindung. '+(count?'PDF und XML bitte selbst vergleichen.':'Angaben vor der Zahlung selbst prüfen.')));
  }
  function details(v,canCopy){
    const data=by('view-data');
    const amount=x=>x?format(x)+' '+v.currency:'–';
    function facts(title,pairs){
      const dl=node('dl','');
      for(const [key,value] of pairs)if(value){
        const dd=node('dd',value);
        if(canCopy&&['Zahlbetrag','Verwendungszweck','Kontoinhaber','IBAN','BIC'].includes(key))
          dd.append(copyButton(key,key==='Zahlbetrag'?v.due.replace('.',','):value));
        dl.append(node('dt',key),dd);
      }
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
  let rows=[],lastButton,stopping=false;
  by('in-stop').onclick=()=>{
    stopping=true;
    by('in-stop').hidden=true;
    status('view-message','Abbruch nach der laufenden Datei …','working');
  };
  const activeOffer=r=>r.offers?.find(x=>x.until>=Inbox.today());
  function savings(row){
    const offer=activeOffer(row);
    if(!row.eligible)return /skonto/i.test(row.v.terms)?'Skonto prüfen':'';
    if(offer)return Inbox.money(offer.saving,row.v.currency)+' sparen bis '+Inbox.displayDate(offer.until);
    if(row.offers.length)return 'Skontofrist abgelaufen';
    return /skonto/i.test(row.v.terms)?'Skonto im Text prüfen':'';
  }
  function totals(){
    const choices=rows.filter(r=>r.eligible),n=choices.filter(r=>r.selected).length;
    const all=by('in-all');
    all.checked=n>0&&n===choices.length;all.indeterminate=n>0&&n<choices.length;all.disabled=!choices.length;
    const summary=node('div',''),picked=node('div','');
    const warnings=rows.filter(r=>r.issues.length).length;
    summary.append(node('small','Zahlungsübersicht'),node('h2',rows.length+' Dateien'),
      node('span',warnings?warnings+' mit Klärungsbedarf':'Keine Konflikte erkannt'));
    picked.append(node('small',n+' ausgewählt · vor Skonto'),node('strong',Inbox.totals(rows).join('   ·   ')||'Keine Auswahl'));
    by('in-totals').replaceChildren(summary,picked);
  }
  by('in-all').onchange=e=>{
    for(const r of rows)if(r.eligible)r.selected=r.box.checked=e.target.checked;
    totals();
  };
  by('in-sort').onchange=draw;
  function draw(){
    const list=by('in-list'),sort=by('in-sort').value;
    list.replaceChildren();
    const key=r=>sort==='discount'?activeOffer(r)?.until:sort==='due'?r.due:r.index;
    const order=[...rows].sort((a,b)=>sort==='seller'?(a.seller||'~').localeCompare(b.seller||'~','de'):
      (key(a)??Infinity)-(key(b)??Infinity));
    for(const r of order){
      const v=r.v,line=node('div',''),box=node('input',''),name=node('span','');
      line.className='in-row';box.type='checkbox';box.dataset.independent='';
      box.disabled=!r.eligible;box.checked=!!r.selected;r.box=box;
      box.setAttribute('aria-label',(v?.number||r.file.name)+' zur Summe hinzufügen');
      box.onchange=()=>{r.selected=box.checked;totals();};
      const item=node(v?'button':'div','');
      item.className='in-item';
      name.append(node('b',v?.seller.name||r.file.name));
      if(v){
        name.append(node('small',[v.number,v.issued,r.file.name].filter(Boolean).join(' · ')));
        const date=node('span',''),amount=node('span','');
        const late=r.due!==null&&r.due<Inbox.today()&&r.eligible;
        date.append(node('small',late?'Frist verstrichen':'Fällig am'),node('b',v.dueDate||'Nicht angegeben'));
        if(late)date.className='in-late';
        amount.append(node('b',v.due?format(v.due)+' '+v.currency:'–'));
        const hint=savings(r);
        if(hint)amount.append(node('small',hint));
        item.append(name,date,amount,node('span','›'));
        item.onclick=()=>execute(async()=>{
          lastButton=item;
          by('inbox').hidden=true;
          await show(r);
          by('in-back').focus();
        });
      }else item.append(name);
      const note=r.issues.join(' · ')||r.info;
      if(note){
        const flag=node('small',note);
        flag.className=r.issues.length?'in-issue':'in-info';name.append(flag);
      }
      line.append(box,item);list.append(line);
    }
    totals();
  }
  by('in-back').onclick=()=>{
    clearDetail();by('inbox').hidden=false;
    lastButton?.focus();
  };
  function offerDetails(row){
    const lines=[...row.issues];
    if(row.info)lines.push(row.info);
    if(row.eligible&&row.offers.length){
      for(const o of row.offers)lines.push(o.percent+' % Skonto bis '+Inbox.displayDate(o.until)+
        (o.until<Inbox.today()?' · abgelaufen':' · mögliche Ersparnis '+Inbox.money(o.saving,row.v.currency)));
      lines.push('Ab Rechnungsdatum gerechnet. Frist vor der Zahlung prüfen.');
    }else if(/skonto/i.test(row.v.terms))lines.push('Skonto bitte in den Zahlungsbedingungen prüfen.');
    const alert=by('in-alert');
    alert.hidden=!lines.length;alert.classList.toggle('warn',!!row.issues.length);
    alert.replaceChildren(...lines.map(s=>node('div',s)));
  }
  function copyButton(key,value){
    const button=node('button','Kopieren');
    button.className='link in-copy';
    button.setAttribute('aria-label',key+' kopieren');
    button.onclick=async()=>{
      try{await navigator.clipboard.writeText(value);button.textContent='Kopiert ✓';}
      catch{button.textContent='Bitte manuell kopieren';}
      setTimeout(()=>button.textContent='Kopieren',2400);
    };
    return button;
  }
  async function show(row){
    const {result,v}=row;
    file=row.file;count=result.pages;
    by('in-back').hidden=rows.length<2;
    offerDetails(row);
    const hybrid=result.checks.find(c=>c.name.startsWith('ZUGFeRD'));
    by('view-kind').textContent=[count?(hybrid?.state==='ok'?'ZUGFeRD':'PDF mit XML'):'XML',v.profile==='XRechnung'?v.profile:'',v.syntax].filter(Boolean).join(' · ');
    by('view-number').textContent=(v.creditNote?'Gutschrift ':v.type==='380'?'Rechnung ':'Beleg ')+(v.number||'ohne Nummer');
    by('view-filename').textContent=file.name;
    by('view-due').textContent=v.due?format(v.due)+' '+v.currency:'Nicht angegeben';
    showReport(result.checks);
    details(v,row.eligible);
    by('view-original').hidden=!count;
    by('view-columns').classList.toggle('with-pdf',!!count);
    by('view-pages').hidden=count<=1;
    download=result.attachment;
    by('view-xml').hidden=!download;
    by('view-pay').hidden=!result.qr||!row.eligible;
    if(!by('view-pay').hidden)by('view-code').querySelector('img').src='data:image/png;base64,'+result.qr;
    by('view-result').hidden=false;
    if(count)await renderPage(1);
  }
  function open(files){
    if(busy||!files.length)return;
    reset();
    if(files.length>50)return status('view-message','Bitte höchstens 50 Dateien gleichzeitig auswählen.','error');
    execute(async()=>{
      by('view-start').hidden=true;
      const progress=by('in-progress'),entries=[];
      progress.value=0;progress.max=files.length;progress.hidden=files.length===1;
      by('in-stop').hidden=files.length===1;
      by('in-stop').disabled=false;
      const action=files.length===1?'view':'view?batch='+crypto.randomUUID();
      try{
        for(const input of files){
          status('view-message','Lokale Prüfung · '+(entries.length+1)+' von '+files.length,'working');
          try{
            if(!/\.(pdf|xml)$/i.test(input.name))throw Error('Bitte eine PDF- oder XML-Datei auswählen.');
            if(!input.size||input.size>(/\.pdf$/i.test(input.name)?10:1)*1048576)throw Error('Bitte eine nicht leere PDF bis 10 MiB oder XML bis 1 MiB auswählen.');
            entries.push({file:input,result:await request(action,input)});
          }catch(e){
            const error=e instanceof TypeError?'Lokale Verbindung unterbrochen. Bitte neu starten.':e.message;
            if(files.length===1)throw Error(error);
            entries.push({file:input,error});
          }
          if(stopping){
            reset();
            status('view-message','Prüfung abgebrochen. Du kannst neue Dateien auswählen.');
            return;
          }
          progress.value=entries.length;
        }
      }finally{
        if(files.length>1)await request('view/end');
      }
      by('in-stop').hidden=progress.hidden=true;status('view-message');
      rows=Inbox.review(entries);
      by('view-reset').hidden=false;
      if(rows.length===1)await show(rows[0]);
      else{draw();by('inbox').hidden=false;}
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
