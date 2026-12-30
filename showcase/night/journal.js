// Offline controls live in Proof. No visitor choices affect the companion's artwork.
const tests=['First month','Renewal','Annual bill'];
const total=m=>3-[1,2,4].filter(bit=>bit&m).length;
let failures=4;
function editExample(action){
 const previous=failures;
 if(action==='test-reset'){failures=4;resetSpool()}
 else{
  if(action==='test-pass')failures=0;
  if(action==='test-swap')failures=1;
  if(/^test-[012]$/.test(action))failures^=1<<Number(action.at(-1));
  addRow(previous,failures);
 }
 visitorLog();
 (q('#readout [data-to="'+action+'"]')||q('#readout .primary'))?.focus({preventScroll:true});
}
let spool=[],step=0,writes=0,skips=0;
function resetSpool(){
 spool=[];step=0;writes=0;skips=0;
 addRow(4,4,true);
}
function addRow(a,b,base=false){
 const action=base?'baseline':data.checkout.grid[a*8+b],duplicate=action==='local';
 const picked=mask=>tests.filter((_,i)=>mask&1<<i).join(', ');
 const marks=[];
 if(base)marks.push(picked(b)+' already failing');
 if(!base&&(a&~b))marks.push(picked(a&~b)+' fixed');
 if(!base&&(b&~a))marks.push(picked(b&~a)+' broke');
 if(duplicate)marks.push('Identical result kept on the PC');
 if(duplicate)skips++;else writes++;
 const event={baseline:'Watch started',show:'Alert',withdraw:'Alert cleared',local:'Repeat skipped'}[action];
 spool.unshift({n:++step,score:total(b),event,detail:marks.join(' · '),
   upload:duplicate?'No upload':'Box write '+writes});
 if(spool.length>12)spool.pop();
}
function visitorLog(){
 if(!step)resetSpool();
 const controls=tests.map((t,i)=>btn('test-'+i,t+((failures&1<<i)?' ×':' ✓'))).join('');
 const swap=step===1?btn('test-swap','Swap the failure',true):btn('test-pass','Pass all',true);
 q('#dialog-title').textContent='Box · Your replay';
 const records=spool.map(({n,score,event,detail,upload})=>
   '<li><b>'+n+'. '+event+' · '+score+'/3</b><span>'+upload+'</span><small>'+detail+'</small></li>').join('');
 const stand=failures===0?'All clear':writes===1?'Watching':'Alert active';
 q('#readout').innerHTML='<h2>'+stand+' · '+total(failures)+'/3 passed</h2>'+
 '<p>Toggle a test to see how Trasto would respond.</p><div class="actions">'+controls+'</div>'+
 '<div class="actions">'+swap+btn('test-repeat','Repeat')+btn('test-reset','Reset')+'</div>'+
 '<p>Your offline replay would write <b>'+writes+' '+(writes===1?'file':'files')+'</b> to Box and skip <b>'+skips+' '+(skips===1?'repeat':'repeats')+'</b>. This replay never uploads results.</p>'+
 '<div class="actions">'+btn('example','Inspect a sample file',true)+btn('proof','Actual run')+'</div>'+
 '<ol class="threadlog">'+records+'</ol><p class="note">'+(step>12?'Last 12 results. ':'')+
 'Your PC knows the test names. A real Sprite sees shuffled results and watch metadata. It reads the previous file and checks the new one through the Box connector.</p>';
 if(!q('#details').open)q('#details').showModal();q('#details').scrollTop=0;
}
function book(mode='clean'){
 const body=q('#readout'), conflict=mode==='changed',fixed=mode==='restored';
 q('#dialog-title').textContent='Box · Example shift log';
 const headline=conflict?'I kept the warning.':fixed?'Verified. All clear.':'What survived the night?';
 const detail=conflict?'The saved file changed. The Sprite refused to trust the comparison. Two verified writes, no third upload and no all-clear.':
 fixed?'With the original file restored, the Sprite checked Box again and verified the clean run. It withdrew the alert.':
 'This example follows the overnight story. The C# writer saves the whole timeline in the last Box file so it survives Sprite deletion.';
 const rows=data.checkout.history.trim().split('\n\n');
 const lines=conflict?rows.slice(0,2):rows;
 body.innerHTML='<h2>'+headline+'</h2><p>'+detail+'</p>'+
 '<div class="journal"><b>Shift-0'+lines.length+'.txt</b> <small> · example · UTC</small><pre id="record"></pre></div>'+
 '<div class="actions">'+btn(conflict?'restore':'alter',conflict?'Restore the file':'Simulate a changed file',true)+btn('proof','Actual run')+'</div>'+
 '<p class="note">Offline test with fictional file numbers. No changes to Box. The Sprite compares anonymous results. Test names and chats stay on the PC.</p>';
 q('#record').textContent=lines.join('\n\n');
 const dialog=q('#details');if(!dialog.open)dialog.showModal();
 dialog.scrollTop=0;body.querySelector('.primary').focus({preventScroll:true});
}
