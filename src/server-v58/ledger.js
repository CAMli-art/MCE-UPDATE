/* V5.8 candidate ledger. Pure logic shared by Apps Script V8 and Node tests.
 * No deployment, credentials, spreadsheet IDs or real warehouse data.
 * All production writers must use one ledger after verified migration. */
var MceLedger = (function(){
  'use strict';
  const scale=1000000;
  function fail(msg){throw new Error(msg);}
  function code(v){const x=String(v||'').trim().toUpperCase();if(!/^[A-Z0-9][A-Z0-9_-]{0,63}$/.test(x))fail('INVALID_CODE');return x;}
  function location(v){const x=String(v||'').trim().toUpperCase();if(!/^(KHO|XUONG|CT:[A-Z0-9][A-Z0-9_-]{0,39})$/.test(x))fail('INVALID_LOCATION');return x;}
  function units(v){
    const s=String(v).trim();if(!/^\d{1,9}(\.\d{1,6})?$/.test(s))fail('INVALID_QUANTITY');
    const p=s.split('.'), n=Number(p[0])*scale+Number((p[1]||'').padEnd(6,'0'));
    if(!Number.isSafeInteger(n)||n<=0)fail('INVALID_QUANTITY');return n;
  }
  function add(a,b){const n=a+b;if(!Number.isSafeInteger(n)||n<0)fail('INSUFFICIENT_OR_OVERFLOW');return n;}
  function actor(v){const x=String(v||'');if(!/^[A-Za-z0-9_-]{1,128}$/.test(x))fail('INVALID_ACTOR');return x;}
  function requestId(v){const x=String(v||'').toLowerCase();if(!/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/.test(x))fail('INVALID_REQUEST_ID');return x;}
  function state(){return {balances:new Map(),seen:new Map()};}
  function key(c,l){return c+'|'+l;}
  function get(s,c,l){return s.balances.get(key(c,l))||0;}
  function set(s,c,l,n){s.balances.set(key(c,l),n);}
  function normalize(ctx,req){
    if(!ctx||!['admin','kho'].includes(ctx.role)||ctx.enabled!==true)fail('FORBIDDEN');
    const who=actor(ctx.sub), id=requestId(req.id), d=req.data||{}, type=String(req.action);
    const c=code(d.code), n=units(d.qty), note=String(d.note||'').trim();
    if(note.length>500||/[\u0000-\u001f]/.test(note))fail('INVALID_NOTE');
    let from='',to='';
    if(type==='transfer'){from=location(d.from);to=location(d.to);if(from===to)fail('SAME_LOCATION');}
    else if(type==='receive'){to=location(d.to);}
    else if(type==='consume'){from=location(d.from);}
    else if(type==='adjustIn'){if(ctx.role!=='admin'||!note)fail('FORBIDDEN_OR_REASON_REQUIRED');to=location(d.to);}
    else if(type==='adjustOut'){if(ctx.role!=='admin'||!note)fail('FORBIDDEN_OR_REASON_REQUIRED');from=location(d.from);}
    else fail('INVALID_ACTION');
    return {id,who,type,c,from,to,n,note,fingerprint:JSON.stringify([who,type,c,from,to,n,note])};
  }
  function replay(s,e){
    if(s.seen.has(e.id))fail('DUPLICATE_LEDGER_ID');
    if(e.from){const a=add(get(s,e.c,e.from),-e.n);set(s,e.c,e.from,a);}
    if(e.to){const b=add(get(s,e.c,e.to),e.n);set(s,e.c,e.to,b);}
    s.seen.set(e.id,e);return s;
  }
  function prepare(s,ctx,req){
    const e=normalize(ctx,req), prior=s.seen.get(e.id);
    if(prior){if(prior.fingerprint!==e.fingerprint)fail('ID_CONFLICT');return {duplicate:true,event:prior};}
    // Check both ends before making any mutation.
    if(e.from)add(get(s,e.c,e.from),-e.n);
    if(e.to)add(get(s,e.c,e.to),e.n);
    return {duplicate:false,event:e};
  }
  function opening(s,c,l,q,id){
    const e={id:requestId(id),who:'migration',type:'open',c:code(c),from:'',to:location(l),n:units(q),note:'verified opening balance'};
    if(get(s,e.c,e.to)!==0)fail('DUPLICATE_OPENING');
    e.fingerprint=JSON.stringify([e.who,e.type,e.c,e.from,e.to,e.n,e.note]);return replay(s,e);
  }
  function rows(s){return Array.from(s.balances.entries()).filter(p=>p[1]!==0).map(p=>{const k=p[0].split('|');return {code:k[0],location:k[1],qty:p[1]/scale};}).sort((a,b)=>(a.code+'|'+a.location).localeCompare(b.code+'|'+b.location));}
  return {state,opening,prepare,replay,rows,code,location,units};
}());
if(typeof module!=='undefined'&&module.exports)module.exports=MceLedger;
