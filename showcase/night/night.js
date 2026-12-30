const chapters=[["Night Watch","Follow Claude and Codex without checking every reply.",0,0],["Test changes","Catch a new failure even when the pass count stays the same.",2,9],["Return briefing","Find the blocked task and open the right conversation.",6,21.25],["Smart Bin","Clear resolved alerts and keep the ones that still matter.",9,40]],benefits=["Let your coding agents work while you sleep.","Routine replies can wait.","Two still pass. A different test failed.","Same report twice? One alert.","Codex is waiting for you.","Wake up to one briefing.","See the blocker first.","Jump to the exact conversation.","You decide what runs.","Approval clears one alert. The bug stays.","Tests pass. Trasto bins the warning.","Two agents. Nothing left to chase."];
'use strict';
const q=s=>document.querySelector(s), $all=s=>[...document.querySelectorAll(s)];
const svg=s=>'<svg aria-hidden="true"><use href="#'+s+'"/></svg>';
const sm=t=>'<small>'+t+'</small>';
const btn=(to,label,primary=false,icon='')=>'<button class="'+(primary?'primary':'secondary')+'" data-to="'+to+'">'+label+(icon?svg(icon):'')+'</button>';
const act=(to,label,secondary='',icon='next')=>'<div class="actions">'+btn(to,label,true,icon)+secondary+'</div>';
const line=(key,name,detail,result,attention=false)=>'<div class="line"><span class="box '+key+'">'+({claude:'Cl',codex:'Co',report:'✓',bell:'!'}[key])+'</span><span><b>'+name+'</b>'+sm(detail)+'</span><span class="tag '+(attention?'pause':'')+'">'+result+'</span></div>';
const title=(t,tight=false)=>'<h1 class="'+(tight?'tight':'')+'">'+t+'</h1>';
const win=(bar,s,paper=false)=>'<div class="window '+(paper?'paper':'')+'"><div class="bar"><span>'+svg('luna')+bar+'</span><span aria-hidden="true" class="chrome">− □ ×</span></div><div class="inside">'+s+'</div></div>';
const desc=s=>'<p>'+s+'</p>';
const lab='./';
const git='https://github.com/Khavel/Trasto-Hackmas/blob/main/';
const anchor=(src,label)=>'<a href="'+src+'" target="_blank" rel="noopener noreferrer">'+label+' ↗</a>';
const moon=svg('luna');
const brand='<div class="brand">'+svg('brand')+'Trasto</div>';
const isCut=document.documentElement.dataset.cut==='on';
const reduced=matchMedia('(prefers-reduced-motion: reduce)');
let challenge=false, choice='',state=0,auto=false,timeout=0,frameId=0,light=-1,stage=0;
const pics=new Map();
const artist=q('#actor'),pet=q('#pet');
const photo=s=>{if(!pics.has(s)){let p=new Image();p.src=frames[s];pics.set(s,p)}return pics.get(s)};
function setPet(k){artist.src=photo(k).src}
function perform(sequence,last){
 cancelAnimationFrame(frameId);
 if(reduced.matches||!sequence.length||isCut){setPet(last);return}
 let t=performance.now(),idx=-1;
 function tick(now){
   let age=now-t,part=sequence.find(s=>age<s[0]);
   if(!part){setPet(last);return}
   const [until,name,from=0,duration=until-from]=part;
   let a=Math.max(0,Math.min(26,Math.floor((age-from)*27/duration)));
   let key=frames[name+a]?name+a:name;
   if(idx!==key){idx=key;setPet(key)}
   frameId=requestAnimationFrame(tick);
 }
 frameId=requestAnimationFrame(tick)
}
const codex=data.title, month='First month',newBug=data.regression,passed=data.repair;
const meta=[
 ['11:58 PM','I left two coding agents running.','looking','Start the night shift'],
 ['12:27 AM','Claude finished. No interruption.','sleep','See the next update'],
 ['2:13 AM','The €5 checkout now charges €6.','changed','See the repeat check'],
 ['2:15 AM','My Fly Sprite checked Box. One alert was enough.','sleep','See the next update'],
 ['2:18 AM','Codex needs permission to continue.','request','Return in the morning'],
 ['8:00 AM','One tap when I get back.','hello','Open the return briefing'],
 ['8:00 AM','Trasto puts the open request first.','looking','Show the flagged conversation'],
 ['8:01 AM','Take me straight to the right thread.','waiting','Open the sample Codex thread'],
 ['8:01 AM','I decide what runs.','waiting','Inspect the return briefing'],
 ['8:02 AM','Permission granted. The test is still red.','rerun','See the test result'],
 ['8:03 AM','Now it passes. There goes the alert.','clear','Open the bin'],
 ['8:04 AM','Two agents. Nothing left to chase.','sleep','Replay the night']
];
function page(i){
 const pending=line('codex','Codex',codex,'Working');
 if(i===2 && challenge && !choice)return win('You’re on watch   /   02:13',title('Would you wake me?',true)+
 desc('The shop just ran its checkout tests again. You get two numbers.')+
 '<div class="duel"><div><small>Before</small><b>2 / 3</b>passed</div><span>→</span><div><small>After</small><b>2 / 3</b>passed</div></div>'+
 act('wake','Wake me',btn('snooze','Let me sleep'))+
 '<p class="muted">Pick one to reveal the tests. This uses a recorded run.</p>');
 switch(i){
 case 0:return win('Trasto  /  Night watch',title('Can I go to bed?')+
 desc('Leave Claude and Codex running. Trasto catches new test failures and shows you which chat needs your approval.')+
 pending+line('claude','Claude','Update the docs','Working')+
 act(1,'Keep watch',btn('quiz','Would you wake me?'),'luna'));
 case 1:return win('Night watch  /  Activity',title('The docs are done.')+
 desc('Claude finished. Codex is still working. There’s nothing you need to do.')+
 pending+line('claude','Claude','Update the docs','Replied')+nightStep(2));
 case 2:return win('Checkout tests  /  Sample shop',title(choice==='wake'?'Good call. New bug.':choice==='snooze'?'One thing changed.':'Same score. New failure.',true)+
 desc('The annual quote is fixed. Now the shop charges <strong>€6 instead of €5</strong> for month one.')+
 '<table class="score"><thead><tr><th>Sample test</th><th>Before</th><th>After</th></tr></thead><tbody><tr><th>First month</th><td>€5 ✓</td><td class="new">€6 ×</td></tr><tr><th>Annual quote</th><td>€240 ×</td><td class="ok">€225 ✓</td></tr><tr><th>Passed</th><td>'+newBug.before+'/3</td><td>'+newBug.after+'/3</td></tr></tbody></table>'+
 '<span class="muted">The renewal test stayed green. The prices illustrate the failure.</span>'+
 (challenge?act(3,'See the rerun',btn('box','Check the proof')):nightStep(3)));
 case 3:return win('Trasto  /  Test history',title('Still the same bug.',true)+
 desc('A Fly Sprite compares test results in Box. An identical retry stays on your PC.')+
 line('report','Changed result','Verified through Box','1 alert')+line('report','Identical retry','No upload','0 new alerts')+
 (challenge?act(4,'Next event',btn('proof','Box receipt')):nightStep(4)));
 case 4:return win('Night watch  /  Activity',title('Waiting on a decision.')+
 desc('Codex asked to rerun the checkout tests. Trasto saves the request for your briefing.')+
 line('codex','Codex',codex,'Waiting',true)+line('claude','Claude','Update the docs','Replied')+nightStep(5));
 case 5:return '<div class="greet">'+title('Good morning.')+desc('Your agents worked while you slept. Tap Trasto to see what’s still open.')+act(6,'Open briefing')+'</div>';
 case 6:return win('Trasto  /  Night watch',title('Return briefing')+
 desc(data.heading+'. '+data.lead)+
 line('codex','Codex',codex,'Needs permission',true)+
 line('report','Box report','2/3 passed · 1 recovered','1 new failure',true)+
 line('claude','Claude','Update the docs','Replied')+
 act(7,data.needs,btn('box','Inspect report'))+
 '<p class="muted summary">Reports and chats are separate. Trasto never approves commands.</p>',true);
 case 7:return win('Trasto  /  Needs you',title(codex)+desc('Codex asked for permission at 2:18 AM.')+
 line('codex','Codex','Last signal','Waiting',true)+
 desc(data.route)+act(8,data.homeButton,btn(6,'Back'))+
 '<p class="summary muted">This opens a fictional thread in the demo.</p>',true);
 case 8:return win('Codex  /  Sample conversation',title(codex)+
 '<div class="quotation"><p><b>Codex</b><br>I corrected the first month from €6 to €5. Can I rerun the checkout tests?</p></div>'+
 desc('Allow this test run once?')+
 act(9,'Simulate approval',btn(6,'Leave pending'))+
 '<span class="summary muted">This replay never runs a command.</span>');
 case 9:return win('Trasto  /  Night watch',title('Waiting for results.',true)+desc('The permission badge is gone. The test warning stays until a fresh report confirms the fix.')+
 line('codex','Codex','Permission answered','Running')+line('report','Last verified report','2/3 passed','Still open',true)+
 act(10,'Show the result',btn('box','Inspect report')),true);
 case 10:return win('Trasto  /  Night watch',title('All '+passed.after+' tests passed.')+
 desc('Checkout is back to €5. The Fly Sprite verified the new result in Box and Trasto withdrew the warning.')+
 line('report','Checkout tests','3/3 passed','Recovered')+line('codex','Permission','Answered','Cleared')+
 act(11,'Finish the shift',btn('bin','Look in the bin')),true);
 case 11:return '<div class="greet final">'+title('Trasto')+desc('I keep watch. You get some sleep.')+
 (isCut?'':'<p class="endnote">'+data.final+'. I kept the cookie.</p>')+
 act(0,'Replay',btn('bin','What’s in the bin?'),'again')+'</div>';
 }}
function nightStep(n){return act(n,n===5?'Next morning':'Next event',btn(auto?'pause':'auto',auto?'Pause':'Resume'))}
function display(n,cut=false){
 clearTimeout(timeout);cancelAnimationFrame(frameId);
 if(n>=5||n===0)auto=false;
 if(n===0){choice='';challenge=false}
 state=n;stage++;
 let [clock,caption,pose,aria]=meta[n];
 if(light!==(n>=5)){light=n>=5;landscape(light)}
 const ix=chapters.findLastIndex(c=>n>=c[2]);
const section=chapters[ix];
const dots=chapters.map((c,k)=>'<i class="'+(k<=ix?'lit':'')+'"></i>').join('');
q('#filmTitle').innerHTML='<div class="chapter"><div class="eyebrow"><span class="markers">'+dots+'</span>'+(n===11?'Shift complete':'0'+(ix+1)+' &nbsp; '+section[0])+'</div><div class="benefit">'+benefits[n]+'</div></div>'+brand;
q('#chapters').setAttribute('aria-label','Browse features. Current section '+section[0]);
 if(n===2 && challenge && !choice){
   q('.benefit').textContent='Same score twice. Interrupt or stay quiet?';
   pose='looking';aria='Reveal the test results';
 }
 q('time').textContent=clock;
 q('#label').textContent=isCut?'Desktop replay  ·  Sample data':'Replay  ·  '+section[0];
 let panel=q('#panel');panel.innerHTML=page(n);
 panel.closest('main').classList.toggle('guessing',n===2&&challenge&&!choice);
 if(!isCut&&!cut){panel.classList.remove('pop');void panel.offsetWidth;panel.classList.add('pop')}
 pet.setAttribute('aria-label',aria);pet.classList.toggle('plain',![2,4,5,9,10].includes(n));
 q('#hint').textContent=n===5?'Tap me':n===10?'Look in the bin':'';
 const a={0:[[520,'wake',0,1125]],1:[[1100,'start']],4:[[1080,'request']],5:[[690,'hello',0,1125]],6:[[540,'wake',0,1125]],10:[[1070,'tidy',0,1125],[2260,'reward',1070,1125]],11:[[1150,'reward'],[2350,'biscuit'],[3500,'start',2350,1125]]};
 if(n===2 && !isCut && (!challenge||choice))q('#label').textContent='Replay · Dec 30';
 if(n===10 && !isCut)q('#label').textContent='Replay · Dec 30';
 perform(a[n]||[],pose);
 if(auto&&n>=1&&n<5)timeout=setTimeout(()=>display(n+1),[0,3200,6200,4600,3400][n]);
 if(!isCut&&!cut&&matchMedia('(max-width:850px)').matches)window.scrollTo(0,0);
}
function visit(to){
 if(['example','book','alter','restore'].includes(to)){book(to==='alter'?'changed':to==='restore'?'restored':'clean');return}
 if(to==='compare'){visitorLog();return}
 if(String(to).startsWith('test-')){editExample(to);return}
 if(to==='proof'){details('evidence');return}
 if(to==='quiz'){auto=false;challenge=true;choice='';display(2);q('#panel .primary')?.focus({preventScroll:true});return}
 if(to==='wake'||to==='snooze'){choice=to;display(2);q('#panel .primary')?.focus({preventScroll:true});return}
 if(to==='pause'||to==='auto'){auto=to==='auto';display(state,true);q('.actions .secondary')?.focus({preventScroll:true});return}
 if(to==='bin'||to==='box'){details(to);return}
 let n=Number(to);if(n===1&&state===0)auto=!reduced.matches;
 display(n);if(!isCut&&!auto)q('#panel .primary')?.focus({preventScroll:true})
}
function details(mode){
 if(auto){auto=false;display(state,true)}
 q('#dialog-title').textContent='Trasto · Night watch';
 const doc=q('#readout');
 const path=anchor(git+'evidence/overnight-0191/trace.txt','Read the December 30 log');
 const other='<div class="actions more">'+anchor(lab+'try.html#catch','Try the test puzzle')+anchor(lab+'lens.html','Fine Print')+anchor(lab+'stories.html','More stories')+anchor(lab+'es.html','En español')+'</div>';
 doc.innerHTML=mode==='bin'?'<h2>What’s in the bin?</h2><p>Here’s what left your desk. The duplicate test run stayed local and didn’t earn another alert.</p><pre>'+data.bin+'</pre><p>The bin records events, so the two recoveries are different tests.</p>'+btn('againBin','Dive in!',true):
 mode==='box'?'<h2>Same score. Different failure.</h2><p>Two tests passed before the fix and two passed after it. Trasto matched their identities and found one recovery and one new failure.</p><table class="score"><thead><tr><th>Example checkout</th><th>Before</th><th>After</th></tr></thead><tbody><tr><th>Month one</th><td>€5 ✓</td><td>€6 ×</td></tr><tr><th>Renewal</th><td>€20 ✓</td><td>€20 ✓</td></tr><tr><th>Annual quote</th><td>€240 ×</td><td>€225 ✓</td></tr></tbody></table><p>These prices illustrate the shop fixture. The Sprite received only the test outcomes and watch metadata. At '+data.decision.slice(11)+' UTC the real Sprite returned a new failure.</p>'+path+'<div class="actions">'+btn('book','Open the sample Box log',true)+'</div>':
 '<h2>What did Trasto actually do?</h2><p><a href="run-proof.mp4" target="_blank" rel="noopener">Watch the 35-second evidence reel ↗</a><br>Recorded Fly and test results, classic desktop renders and sample chat events.</p><p>One private Fly Sprite ran the C# agent with the Box connector on December 30. Four fictional reports went through the 0.19.1 watcher. These are the recorded decisions.</p>'+
 '<ol class="receipt"><li><time>'+data.decision.slice(11,19)+' UTC</time>One new failure · '+newBug.before+'/3 → '+newBug.after+'/3</li><li><time>Same retry</time>Kept on the PC · no upload</li><li><time>'+data.recovery.slice(11,19)+' UTC</time>Warning cleared · '+passed.after+'/3 passed</li></ol>'+
 '<p>3 files verified in Box · Sprite deleted in under a minute. The latest file keeps a readable timeline after cleanup.</p>'+'<div class="actions">'+btn('book','Sample Box log',true)+btn('compare','Try different results')+'</div>'+path+
 '<div class="proofpair"><img src="'+frames.changed+'" alt="Trasto reports a different failure"><img src="'+frames.clear+'" alt="Trasto clears the warning"></div>'+
 '<h3>Can you fool him?</h3><p><a href="try.html#catch">Change the results yourself</a>. Reveal the second run, then tap a price. The C# comparison runs in this tab without calling Box.</p>'+
 '<p>The desktop story uses Windows app renders, adapted windows and fictional Claude and Codex signals. The decision times above are from the live check. It never approves a command.</p>'+
 '<p>The PC matched test IDs locally. Only shuffled results and watch metadata went to the Sprite. Test names, chat text and prices stayed out. The €5 and €6 example comes from the '+anchor(git+'fixtures/coffee/shop.mjs','sample shop')+'.</p>'+
 '<details><summary>Read the app’s actual return briefing</summary><pre>'+data.lead+'\n'+data.heading+'\n\n'+data.brief+'</pre></details>'+
 '<p>'+anchor('https://github.com/Khavel/Trasto-Hackmas','Desktop source')+'</p>'+other;
 if(!q('#details').open)q('#details').showModal();q('#details').scrollTop=0
}
document.addEventListener('click',ev=>{
 let b=ev.target.closest('button');
 if(!b)return;
 if(b.hasAttribute('data-close')){if(b.closest('dialog')===q('#cinema'))q('#film').pause();b.closest('dialog').close();return}
 if(b.dataset.to==='againBin'){q('#details').close();perform([[1100,'tidy'],[2225,'reward',1100]],state===10?'clear':'sleep');return}
 if(b.dataset.jump!==undefined){q('#details').close();auto=false;display(Number(b.dataset.jump));q('#panel .primary')?.focus({preventScroll:true});return} if(b.dataset.to!==undefined)visit(b.dataset.to)
});
q('#sandbox').addEventListener('click',ev=>{
 if(ev.metaKey||ev.ctrlKey||ev.altKey||ev.shiftKey)return;
 ev.preventDefault();visit('quiz');
});
pet.onclick=()=>visit(challenge&&state===2&&!choice?'wake':[ 1,2,3,4,5,6,7,8,6,10,'bin',0][state]);
q('#restart').onclick=()=>display(0);
q('#chapters').onclick=()=>{
 if(auto){auto=false;display(state,true)}
 q('#dialog-title').textContent='Trasto · Night watch';
 q('#readout').innerHTML='<h2>Try a feature</h2>'+chapters.map(([name,reason,to],i)=>'<button class="jump" data-jump="'+to+'"><span>0'+(i+1)+'</span><span><b>'+name+'</b><small>'+reason+'</small></span></button>').join('');
 q('#details').showModal();q('#details').scrollTop=0
};
q('#evidence').onclick=()=>details('evidence');
q('#download').onclick=()=>{
 if(auto){auto=false;display(state,true)}
 q('#welcome').src=frames.looking;
 q('#portable').showModal();q('#portable').scrollTop=0
};
if(location.hash==='#download')q('#download').click();
if(location.hash==='#proof')details('evidence');
q('#movie').onclick=()=>{if(auto){auto=false;display(state,true)}q('#cinema').showModal();q('#film').play().catch(()=>{})};
if(location.hash==='#film') q('#movie').click();
q('#cinema').addEventListener('close',()=>q('#film').pause());
document.addEventListener('visibilitychange',()=>{if(document.hidden&&auto){auto=false;display(state,true)}});
if(isCut){document.body.classList.add('cut');window.renderScene=i=>display(i,true);}
display(0,true);
if(location.hash==='#challenge')visit('quiz');
if(location.hash==='#night')visit(1);
if(location.hash==='#box')book();
if(!isCut)for(let k of Object.keys(frames))photo(k);
