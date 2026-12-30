// SPDX-License-Identifier: AGPL-3.0-or-later
'use strict';
const assert=require('node:assert/strict');
const {review,totals,displayDate}=require('../desktop/wwwroot/inbox.js');
const invoice={number:'T1',seller:{name:'Beispiel'},type:'380',currency:'EUR',due:'119.00',
  gross:'119',issued:'24.02.2028',dueDate:'31.03.2028',terms:'#SKONTO#TAGE=5#PROZENT=2.00#',accounts:[]};
function entry(fields={},state='ok'){
  return {result:{invoice:{...invoice,...fields},checks:[{state}]}};
}
const offers=fields=>review([entry(fields)])[0].offers;
assert.equal(displayDate(offers({})[0].until),'29.02.2028');
assert.equal(offers({})[0].saving,238n);
assert.equal(offers({terms:invoice.terms+'BASISBETRAG=25.25#'})[0].saving,51n);
assert.deepEqual(offers({terms:invoice.terms+'\n#SKONTO#TAGE=14#PROZENT=1.00#'}).map(x=>x.saving),[238n,119n]);
for(const fields of [{terms:'2 % Skonto nach Eingang'},{paid:'15.00'},{dueDate:'25.02.2028'},
  {terms:invoice.terms+'BASISBETRAG=130.00#'},{terms:invoice.terms+'\n'+invoice.terms},
  {currency:'USD'},{issued:''},{due:'0.00'},{creditNote:true}])assert.equal(offers(fields).length,0);
function blocked(entries,pattern){
  const rows=review(entries);
  assert.deepEqual(totals(rows),[]);
  assert(rows.every(r=>!r.eligible));
  if(pattern)assert(rows.every(r=>pattern.test(r.issues.join(' '))));
}
const account=(iban,holder='TEST')=>[{code:'58',iban,holder}];
blocked([entry({accounts:account('A')}),entry({number:'T2',accounts:account('B')})],/Unterschiedliche Konten/);
blocked([entry({accounts:account('A')}),entry({number:'T2',accounts:account('A','OTHER')})],/Kontoinhaber/);
blocked([entry(),entry({due:'120.00'})],/Dublette.*weichen ab/);
blocked([entry({otherPayee:true}),entry({number:'T2',conflictingReferences:true}),entry({number:'T3',conflictingDates:true})]);
blocked([entry({creditNote:true}),entry({number:'T2',type:'381'}),entry({number:'T3',due:'-1'})]);
blocked([entry({},'unknown')],/unvollständig/);
blocked([entry({accounts:[{code:'58',iban:'TEST',invalid:true}]})],/IBAN/);
assert.deepEqual(totals(review([entry({due:'0.10'}),entry({number:'T2',due:'0.20'})])),['0,30 EUR']);
assert.deepEqual(totals(review([entry(),entry({seller:{name:'Andere Firma'}})])),['238,00 EUR']);
console.log('PASS payment conflicts, credit notes, duplicates, exact totals and discount rules');
