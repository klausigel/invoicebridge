// SPDX-License-Identifier: AGPL-3.0-or-later
'use strict';
const Inbox=(()=>{
  // Calendar days, independent of DST. Use the user's local date for "today".
  const day=86400000;
  function today(){
    const d=new Date();
    return Date.UTC(d.getFullYear(),d.getMonth(),d.getDate());
  }
  function date(value){
    const m=/^(\d\d)\.(\d\d)\.(\d{4})$/.exec(value);
    if(!m)return null;
    const t=Date.UTC(+m[3],+m[2]-1,+m[1]);
    return displayDate(t)===value?t:null;
  }
  const displayDate=t=>new Date(t).toLocaleDateString('de-DE',{timeZone:'UTC',day:'2-digit',month:'2-digit',year:'numeric'});
  function cents(value){
    const m=/^(\d{1,20})(?:\.(\d{1,2})0*)?$/.exec(value);
    return m?BigInt(m[1])*100n+BigInt((m[2]||'').padEnd(2,'0')):null;
  }
  const money=(n,currency)=>(n/100n).toLocaleString('de-DE')+','+String(n%100n).padStart(2,'0')+' '+currency;
  function discounts(v,amount){
    const issued=date(v.issued),due=date(v.dueDate);
    if(issued===null||!amount||v.currency!=='EUR'||v.type!=='380'||v.creditNote||
       v.conflictingDates||v.dueDate&&due===null||v.paid&&cents(v.paid)!==0n||cents(v.gross)!==amount)return [];
    const offers=[];
    let lastDay=0,lastRate=10000n;
    for(const line of v.terms.trim().split(/\r?\n/)){
      const m=/^#SKONTO#TAGE=(\d{1,4})#PROZENT=(\d{1,2}\.\d{2})#(?:BASISBETRAG=(\d{1,20}\.\d{2})#)?$/.exec(line.trim());
      if(!m)return [];
      const days=Number(m[1]),rate=cents(m[2]),base=m[3]?cents(m[3]):amount;
      const until=issued+days*day;
      if(days<=lastDay||rate>=lastRate||!base||base>amount||due!==null&&until>due)return [];
      lastDay=days;lastRate=rate;
      const saving=(base*rate+5000n)/10000n;
      if(saving)offers.push({until,saving,percent:m[2].replace('.',',')});
    }
    return offers;
  }
  const norm=s=>(s||'').normalize('NFKC').toUpperCase().trim().replace(/\s+/g,' ');
  const account=s=>norm(s).replaceAll(' ','');
  const sameSeller=(a,b)=>a.seller===b.seller||!!a.vat&&a.vat===b.vat;
  function review(entries){
    const rows=entries.map(({file,result,error},index)=>{
      const v=result?.invoice;
      if(!v)return {file,index,issues:[error],eligible:false};
      const verified=result.checks.length>0&&result.checks.every(c=>c.state==='ok');
      const amount=cents(v.due),seller=norm(v.seller.name),vat=account(v.seller.vat);
      const issues=[];
      const accounts=v.accounts.filter(a=>a.iban).map(a=>account(a.iban));
      if(!verified)issues.push(result.checks.some(c=>c.state==='bad')?'Prüfung mit Fehlern':'Prüfung unvollständig');
      if(v.accounts.some(a=>a.invalid))issues.push('IBAN oder BIC prüfen');
      if(v.otherPayee)issues.push('Gesonderten Zahlungsempfänger prüfen');
      if(v.conflictingDates)issues.push('Abweichende Fälligkeiten');
      if(v.conflictingReferences)issues.push('Abweichende Verwendungszwecke');
      if(v.accounts.length>1)issues.push('Mehrere Zahlungswege oder Konten');
      if(v.accounts.some(a=>['30','58'].includes(a.code)&&!a.iban))issues.push('Überweisung ohne Konto');
      if(v.accounts.some(a=>a.iban&&!['30','58'].includes(a.code)))issues.push('Konto und Zahlungsart prüfen');
      if(date(v.dueDate)!==null&&date(v.issued)!==null&&date(v.dueDate)<date(v.issued))issues.push('Fälligkeit vor Rechnungsdatum');
      const info=v.creditNote?'Gutschrift':v.type!=='380'?'Anderer Belegtyp':!amount?'Kein positiver Zahlbetrag':'';
      return {file,result,index,v,verified,amount,seller,vat,accounts,issues,info,
        offers:verified?discounts(v,amount):[],due:date(v.dueDate)};
    });
    for(const row of rows.filter(r=>r.v)){
      const others=rows.filter(o=>o.v&&o!==row&&sameSeller(row,o));
      const matches=others.filter(o=>norm(o.v.number)===norm(row.v.number));
      if(matches.length){
        row.issues.push('Mögliche Dublette');
        if(matches.some(o=>o.amount!==row.amount||o.v.currency!==row.v.currency||
          norm(o.v.reference)!==norm(row.v.reference)||o.v.dueDate!==row.v.dueDate||
          o.accounts.join()!==row.accounts.join()))row.issues.push('Zahlungsdaten weichen ab');
      }
      if(row.accounts.length&&others.some(o=>o.accounts.length&&o.accounts.join()!==row.accounts.join()))
        row.issues.push('Unterschiedliche Konten beim selben Lieferanten');
      const payment=row.v.accounts[0];
      if(payment?.iban&&others.some(o=>o.v.accounts.some(a=>account(a.iban)===account(payment.iban)&&
        (a.holder&&payment.holder&&norm(a.holder)!==norm(payment.holder)||
         a.bic&&payment.bic&&account(a.bic)!==account(payment.bic)))))
        row.issues.push('Abweichender Kontoinhaber oder BIC zur selben IBAN');
      row.eligible=!!(row.seller&&row.v.number&&/^[A-Z]{3}$/.test(row.v.currency)&&!row.info&&!row.issues.length);
      row.selected=row.eligible;
    }
    return rows;
  }
  function totals(rows){
    const sums=new Map();
    for(const r of rows)if(r.eligible&&r.selected)sums.set(r.v.currency,(sums.get(r.v.currency)||0n)+r.amount);
    return [...sums].map(([key,value])=>money(value,key));
  }
  return {review,totals,money,today,displayDate};
})();
if(typeof module!=='undefined')module.exports=Inbox;
