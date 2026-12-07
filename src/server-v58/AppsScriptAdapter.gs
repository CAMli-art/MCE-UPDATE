/* Apps Script V8 adapter for the isolated V5.8 ledger.
 * This file deliberately does not expose doPost or authenticate a token itself.
 * Integrate only AFTER existing doPost verifies the Google account, authorizes it,
 * and passes a trusted ctx {sub,role,enabled}. Never take ctx from request JSON.
 * Do not enable on the production spreadsheet until all legacy writers are migrated.
 */
function mceV58Enabled_(){
  const p=PropertiesService.getScriptProperties();
  return p.getProperty('MCE_V58_LEDGER_ENABLED')==='true' &&
    p.getProperty('MCE_V58_MIGRATION_VERIFIED')==='true';
}
function mceV58LedgerSheet_(){
  if(!mceV58Enabled_())throw new Error('LEDGER_NOT_ENABLED');
  const id=PropertiesService.getScriptProperties().getProperty('MCE_V58_LEDGER_SPREADSHEET_ID');
  if(!id)throw new Error('LEDGER_NOT_CONFIGURED');
  const sheet=SpreadsheetApp.openById(id).getSheetByName('MCE_V58_LEDGER');
  if(!sheet)throw new Error('LEDGER_NOT_INITIALIZED');
  const expected=['id','actor','action','code','from','to','units','note','fingerprint','utc'];
  const actual=sheet.getRange(1,1,1,expected.length).getDisplayValues()[0];
  if(JSON.stringify(actual)!==JSON.stringify(expected))throw new Error('LEDGER_HEADER_MISMATCH');
  return sheet;
}
function mceV58Read_(sheet){
  const state=MceLedger.state(), last=sheet.getLastRow();
  if(last<2)throw new Error('OPENING_BALANCE_REQUIRED');
  const values=sheet.getRange(2,1,last-1,10).getValues();
  for(const row of values){
    const n=Number(row[6]), e={id:String(row[0]),who:String(row[1]),type:String(row[2]),c:String(row[3]),from:String(row[4]),to:String(row[5]),n,note:String(row[7]),fingerprint:String(row[8])};
    if(!Number.isSafeInteger(n)||n<=0||!e.id||!e.fingerprint||(!e.from&&!e.to))throw new Error('INVALID_LEDGER_ROW');
    if(MceLedger.code(e.c)!==e.c||(e.from&&MceLedger.location(e.from)!==e.from)||(e.to&&MceLedger.location(e.to)!==e.to))throw new Error('INVALID_LEDGER_ROW');
    if(JSON.stringify([e.who,e.type,e.c,e.from,e.to,e.n,e.note])!==e.fingerprint)throw new Error('LEDGER_FINGERPRINT_MISMATCH');
    MceLedger.replay(state,e);
  }
  return state;
}
function mceV58LedgerHandle(ctx, req){
  if(!ctx||ctx.enabled!==true||!['admin','kho','kythuat','xem'].includes(ctx.role))throw new Error('FORBIDDEN');
  const lock=LockService.getScriptLock();lock.waitLock(30000);
  try{
    const sheet=mceV58LedgerSheet_(),state=mceV58Read_(sheet);
    if(req.action==='locationBalances')return MceLedger.rows(state);
    const event=MceLedger.prepare(state,ctx,req);
    if(event.duplicate)return {id:event.event.id,duplicate:true};
    const e=event.event;
    // One append-only durable row contains both the ID and stock movement.
    // Never separately decrement two cells. All writers must take this lock.
    // Store text as text: prevent note/formula injection and preserve exact identifiers.
    const range=sheet.getRange(sheet.getLastRow()+1,1,1,10);
    range.setNumberFormats([['@','@','@','@','@','@','0','@','@','@']]);
    const note=e.note;
    if(/^[=+\-@]/.test(note))throw new Error('INVALID_NOTE_PREFIX');
    range.setValues([[e.id,e.who,e.type,e.c,e.from,e.to,e.n,note,e.fingerprint,new Date().toISOString()]]);
    SpreadsheetApp.flush();
    return {id:e.id,duplicate:false};
  } finally {lock.releaseLock();}
}
function mceV58DailyBackup(){
  // Install a daily time-driven trigger only after Admin has verified the restricted folder.
  const p=PropertiesService.getScriptProperties(), src=p.getProperty('MCE_V58_BACKUP_SOURCE_ID'), dest=p.getProperty('MCE_V58_PRIVATE_BACKUP_FOLDER_ID');
  if(!src||!dest||p.getProperty('MCE_V58_BACKUP_ENABLED')!=='true')throw new Error('BACKUP_NOT_CONFIGURED');
  const lock=LockService.getScriptLock();lock.waitLock(30000);
  try{
    const folder=DriveApp.getFolderById(dest), name='MCE-backup-'+Utilities.formatDate(new Date(),'Asia/Ho_Chi_Minh','yyyy-MM-dd');
    if(folder.getFilesByName(name).hasNext())return;
    DriveApp.getFileById(src).makeCopy(name,folder);
  }finally{lock.releaseLock();}
}
function mceV58PhotoGet(ctx,req){
  if(!ctx||ctx.enabled!==true||!['admin','kho','kythuat','xem'].includes(ctx.role))throw new Error('FORBIDDEN');
  const p=PropertiesService.getScriptProperties();
  if(p.getProperty('MCE_V58_PHOTO_ENABLED')!=='true')throw new Error('PHOTO_DISABLED');
  const folderId=p.getProperty('MCE_V58_PRIVATE_PHOTO_FOLDER_ID');
  if(!folderId)throw new Error('PHOTO_NOT_CONFIGURED');
  const code=MceLedger.code(req.data&&req.data.code);
  // Admin validates the code against the live master before routing here.
  // The legacy filename hash uses SHA256 of trimmed uppercase code, encoded uppercase hex.
  const sha=Utilities.computeDigest(Utilities.DigestAlgorithm.SHA_256,code,Utilities.Charset.UTF_8).map(b=>(b&255).toString(16).padStart(2,'0')).join('');
  const files=DriveApp.getFolderById(folderId).getFilesByName(sha.toUpperCase()+'.jpg');
  if(!files.hasNext())return {found:false};
  const f=files.next();if(files.hasNext())throw new Error('PHOTO_DUPLICATE');
  if(f.getSize()>4*1024*1024||f.getMimeType()!=='image/jpeg')throw new Error('PHOTO_INVALID');
  return {found:true,base64:Utilities.base64Encode(f.getBlob().getBytes()),modified:f.getLastUpdated().toISOString()};
}
