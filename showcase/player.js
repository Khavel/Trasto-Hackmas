// The only inputs to this player are the bundled record, the selected language and explicit interactions.
const $ = selector => document.querySelector(selector);
const site = document.body.hasAttribute('data-site');
const room = $('.room'), pet = $('#pet'), panel = $('#evidence');
const one = (tag, text, className) => {
  const part = document.createElement(tag);
  if (text !== undefined) part.textContent = text;
  if (className) part.className = className;
  return part;
};
const set = (selector, value) => { $(selector).textContent = value; };
const label = (item, value) => {
  item.setAttribute('aria-label', value);
  item.title = value;
};
const symbol = (selector, kind) => $(selector+' use').setAttribute('href','#'+kind);
const icon = kind => {
  const glyph = $('#next svg').cloneNode(true);
  glyph.querySelector('use').setAttribute('href','#'+kind);
  return glyph;
};
let story = startStory();
const query = new URLSearchParams(location.search);
const selected = query.get('lang');
let lang = ['es','en'].includes(selected) ? selected : document.documentElement.lang;
let text = copy[lang];
const media = matchMedia('(prefers-reduced-motion: reduce)');
let still = media.matches;
let timers = [], busy = false, autoTimer=0, playback="idle";
let proof, puzzle;
const price = cents => (lang === 'es' ? cents/100+'\u00a0€' : '€'+cents/100);
const fill = (line, values = {}) => {
  const vars = {fixed:puzzle.fixed,total:proof.end.total, run:proof.end.byName.cart.current.runNumber,
    first:price(proof.price.firstCents), next:price(proof.price.renewalCents),
    annual:price(proof.price.yearCents), extra:price(proof.extra), ...values};
  return line.replace(/\{(\w+)\}/g, (_, key) => vars[key]);
};

function setLanguage() {
  text = copy[lang];
  document.documentElement.lang = lang;
  document.title = text.title;
  label($('#restart'), text.restart);
  set('#skip',text.skip);
  set('#language',text.tab);
  label($('#language'), text.locale);
  $('#switcher').setAttribute('aria-label',text.nav);
  set('[data-action=guard] span',text.guard);
  set('[data-action=price] span',text.price);
  set('#played',text.badge);
  set('#synthetic',text.sample);
  set('#open span',text.proof);
  if (site) {
    set('#try span',text.lab);
    $('#try').href=(lang==='es'?'prueba.html':'try.html')+'#catch';
    $('#try').hidden=false;
    set('#own',text.own);
    $('#own').href=lang==='es'?'lupa.html':'lens.html';
  }
  label($('#close'),text.close);
  setMotion();
  labelTour();
}
function setMotion() {
  room.dataset.still = String(still);
  label($('#motion'), still ? text.motionOff : text.motionOn);
  set('#motion span',text.motion);
  $('#motion').setAttribute('aria-pressed',String(!still));
}
function table(titles, description) {
  const markup = one('table');
  markup.setAttribute('aria-label', description);
  const labels = markup.createTHead().insertRow();
  titles.forEach(t => { const th = one('th',t); th.scope = 'col'; labels.append(th); });
  markup.createTBody();
  return markup;
}
function suiteTable() {
  const grid = table([text.suite,text.first,text.latest],text.tests);
  const runs = story.page === 'clear' ? proof.end.byName : proof.start.byName;
  for (const name of ['cart','login','docs']) {
    const {first,current,repeated} = runs[name];
    const row = grid.tBodies[0].insertRow();
    const nameCell = one('th',text[name]);
    nameCell.scope = 'row';
    row.append(nameCell);
    row.insertCell().textContent = first.passed+'/'+first.total;
    const final = row.insertCell();
    final.textContent = repeated ? current.passed+'/'+current.total : '—';
    const ok = current.passed === current.total;
    row.dataset.state = ok ? 'ok' : 'attention';
    if (repeated) final.append(icon(ok ? 'check' : 'star'));
  }
  return grid;
}
function disclosure(title, content) {
  const group = one('details');
  group.append(one('summary', title), content);
  return group;
}
function quoteBlock(data) {
  const citation = one('blockquote',data.clause);
  citation.lang = 'es';
  const details = disclosure(text.clause,citation);
  if (lang === 'en') details.append(one('p',fill(text.clauseNote,{next:price(data.renewalCents)}),'translated'));
  return details;
}
function insert() {
  const slot = $('#insert');
  slot.replaceChildren();
  switch (story.page) {
    case 'bet': {
      const strip=one('div',undefined,'scores');
      for (const [label,score] of [[text.firstRun,puzzle.before],[text.secondRun,puzzle.after]]) {
        const run=one('div');
        run.append(one('span',label),one('strong',score));
        strip.append(run);
      }
      slot.append(strip);
      break;
    }
    case 'swap': case 'settled': {
      const fixed=story.page==='settled';
      const rows=fixed ? [[text.repeatSlip,'✓'],[text.clearSlip,'✓']] :
        [[text.oldTest,text.passedNow],[text.newTest,text.needsYou]];
      const slips=one('dl',undefined,'slips');
      for (const [label,value] of rows) slips.append(one('dt',label),one('dd',value));
      slot.append(slips);
      break;
    }
    case 'pending': slot.append(suiteTable()); break;
    case 'plan': slot.append(one('aside',text.plan.aside)); break;
    case 'raise': case 'flat': {
      const data = story.page === 'flat' ? proof.steady : proof.price;
      const line = one('div',undefined,'price-line');
      line.append(one('span',text.total),one('strong',price(data.yearCents)));
      slot.append(line,quoteBlock(data));
      break;
    }
  }
}

function showProof() {
  cancelTour(playback==='idle'?'idle':'paused');
  pet.dataset.pose=scenes[story.page].pose;
  const index = scenes[story.page].frame;
  const content = $('#receipt');
  set('#proof-title',text.flow);
  const grid = table([text.event,text.reads,text.time],text.allSteps);
  record.receipts.forEach(({observation,durationMs},i) => {
    const row=grid.tBodies[0].insertRow();
    if (!scenes[story.page].puzzle && index === i) row.setAttribute('aria-current','step');
    const name=one('th',text.captions[i]);
    name.scope='row';
    row.append(name);
    row.insertCell().textContent = observation.reads.length;
    row.insertCell().textContent = durationMs+' ms';
  });
  const raw = one('pre',JSON.stringify(record,null,2));
  raw.tabIndex=0;
  const ofl = one('pre',credits);
  ofl.tabIndex=0;
  ofl.lang='en';
  content.replaceChildren(one('p',text.how),one('h3',text.allSteps),grid,
    one('p',text.memory),one('p',text.source),one('p',text.safety),
    one('p',fill(text.closed,{elapsed:(record.elapsedMs/1000).toLocaleString(lang,{maximumFractionDigits:3})})),
    disclosure(text.raw,raw),disclosure(text.fnts,ofl));
  const extra=one('section');
  const log=table([text.event,text.reads],text.replayTitle);
  puzzle.events.forEach((event,i)=>{
    const row=log.tBodies[0].insertRow();
    if (scenes[story.page].puzzle && index===i) row.setAttribute('aria-current','step');
    const name=one('th',text.replaySteps[i]);
    name.scope='row';
    row.append(name);
    row.insertCell().textContent=event.reads.length;
  });
  const trx=one('pre',JSON.stringify(overnight,null,2));
  trx.tabIndex=0;
  extra.append(one('h3',text.replayTitle),one('p',text.replayNote),log,disclosure(text.replayRaw,trx));
  content.prepend(one('h3',text.fullTitle));
  if (scenes[story.page].puzzle) content.prepend(extra); else content.append(extra);
  const current=one('section');
  const es=lang==='es';
  const compact=one('pre',JSON.stringify(nightTrace,null,2));
  compact.tabIndex=0;
  current.append(one('h3',es?'Guardia automática · 0.18':'Automatic night watch · 0.18'),
    one('p',es?'En una prueba independiente, Trasto creó un Sprite privado y comparó cuatro resultados ficticios. Verificó tres archivos en Box. El duplicado se quedó en el PC. Al pasar las tres pruebas, retiró el aviso y eliminó el Sprite.':
      'In a separate desktop run, Trasto set up a private Fly Sprite. Four sample runs produced three verified Box files. The duplicate stayed on the PC. When all three tests passed, Trasto cleared the alert and deleted the Sprite.'),
    disclosure(es?'Ver el registro depurado':'Inspect the redacted run',compact));
  content.prepend(current);
  panel.showModal();
  panel.scrollTop=0;
}

function repaint(announce) {
  const page = story.page;
  const scene = scenes[page];
  const info = text[page];
  const deal = page === 'flat' ? proof.steady : proof.price;
  const title = fill(info.headline);
  const body = fill(info.body,{annual:price(deal.yearCents),next:price(deal.renewalCents)});
  room.dataset.page = page;
  for (const button of document.querySelectorAll('#switcher button'))
    button.setAttribute('aria-pressed',String(button.dataset.action === scene.chapter));
  set('#headline',title);
  set('#subtitle',body);
  set('#stamp',page==='swap' && story.vote ? info[story.vote] : info.stamp);
  set('#next span',info.action);
  symbol('#next',({pending:'check',flat:'repeat',clear:'cup',plan:'magnify'})[page] ?? 'arrow');
  const alt = $('#alt');
  const own=site&&page==='flat';
  alt.hidden = !info.alt || page === 'plan' || own;
  $('#own').hidden=!own;
  alt.textContent = info.alt ?? '';
  $('#caption').hidden = page !== 'plan';
  set('#caption',page === 'plan' ? info.alt : '');
  insert();
  pet.dataset.pose = scene.pose;
  label(pet,text.pet[scene.pose]+' '+text.actionHint);
  if (announce) $('#status').textContent = title+' '+body;
}

function stop() {
  timers.forEach(handle => clearTimeout(handle));
  timers = [];
  busy=false;
  delete pet.dataset.effect;
  $('#next').removeAttribute('aria-disabled');
  $('.paper').removeAttribute('aria-busy');
}
function dance(kind, finish) {
  stop();
  if (still) { finish(); return; }
  const sequences = {
    search:[[0,'peek'],[130,'dive'],[750,'found'],[955]],
    nap:[[0,'waking'],[240,'asleep'],[415]],
    wake:[[0,'waking'],[285,'inspect'],[595]],
    check:[[0,'waking'],[270,'inspect'],[850,'warning'],[1020]],
    verify:[[0,'inspect'],[400,'dive'],[860]],
    peek:[[0,'dive'],[415]]
  };
  busy=true;
  $('#next').setAttribute('aria-disabled','true');
  $('.paper').setAttribute('aria-busy','true');
  const parts=sequences[kind];
  if (kind==='search') pet.dataset.effect='bin';
  for (const [time,pose] of parts) {
    timers.push(setTimeout(() => {
      if (pose) pet.dataset.pose=pose;
      else { stop(); finish(); }
    },time));
  }
}
function labelTour() {
  set('#tour span',playback==='playing'?text.pause:playback==='paused'?text.resume:text.play);
  symbol('#tour',playback==='playing'?'pause':'play');
}
function cancelTour(after='idle') {
  clearTimeout(autoTimer);
  stop();
  playback=after;
  labelTour();
}
function scheduleTour() {
  if (playback!=='playing') return;
  const delay=dwellMs[story.page];
  if (!delay) { cancelTour(); return; }
  // The explicitly started slide show preserves the bin gag without motion.
  if (still && (story.page==='entry' || story.page==='bet'))
    timers.push(setTimeout(()=>{pet.dataset.pose='dive';},delay-1400));
  autoTimer=setTimeout(()=>go('next',true),delay);
}
function toggleTour() {
  if (playback==='playing') {
    cancelTour('paused');
    pet.dataset.pose=scenes[story.page].pose;
    return;
  }
  if (playback==='idle') {
    story=startStory();
    repaint(true);
  }
  playback='playing';
  labelTour();
  scheduleTour();
}
function go(action, guided=false) {
  if (busy && ['next','wake','sleep'].includes(action)) return;
  if (guided) stop(); else cancelTour();
  const next = step(story, action);
  const switchPage = () => {
    const fromAlt = document.activeElement === $('#alt');
    story=next;
    repaint(true);
    if (fromAlt && $('#alt').hidden) $('#next').focus({preventScroll:true});
    const top=$('.paper').getBoundingClientRect().top;
    const bottom=$('#next').getBoundingClientRect().bottom;
    if (!guided && (top<0 || bottom>window.innerHeight)) {
      // Scroll just enough to expose the next action. Keep Trasto in view.
      window.scrollBy({top:Math.min(top-12,bottom+16-window.innerHeight),behavior:'instant'});
    }
    if (guided) scheduleTour();
  };
  if (['next','wake','sleep'].includes(action)) dance(scenes[story.page].animation,switchPage);
  else switchPage();
}
function init() {
  proof=facts(record);
  puzzle=puzzleFacts(overnight);
  document.querySelectorAll('svg').forEach(svg => svg.setAttribute('aria-hidden','true'));
  setLanguage();
  repaint(false);
  $('#tour').onclick=toggleTour;
  $('#language').onclick=() => {
    cancelTour();
    lang=lang==='es'?'en':'es';
    setLanguage();
    repaint(true);
  };
  for (const button of document.querySelectorAll('#switcher button'))
    button.onclick=() => go(button.dataset.action);
  $('#next').onclick=()=>go(story.page==='bet'?'wake':'next');
  $('#restart').onclick=()=>go('restart');
  $('#alt').onclick=()=>{
    if (busy) return;
    cancelTour();
    if (story.page==='bet') go('sleep');
    else if (scenes[story.page].puzzle) go('restart');
    else if (story.page === 'pending') {
      dance('wake',()=>{story=step(story,'fixed');repaint(true);});
    } else go('again');
  };
  $('#insert').addEventListener('click',event=>{
    if (event.target.closest('summary') && playback==='playing') cancelTour('paused');
  });
  $('#open').onclick=showProof;
  $('#close').onclick=()=>panel.close();
  panel.addEventListener('click',event=>{
    if (event.target!==panel) return;
    const bounds=panel.getBoundingClientRect();
    if (event.clientX<bounds.left||event.clientX>bounds.right||event.clientY<bounds.top||event.clientY>bounds.bottom) panel.close();
  });
  $('#motion').onclick=()=>{
    cancelTour(); still=!still; setMotion(); repaint(false);
  };
  media.addEventListener('change',()=>{
    cancelTour(); still=media.matches; setMotion(); repaint(false);
  });
  pet.onclick=()=>{
    if (busy) return;
    cancelTour();
    if (still) {
      const current = scenes[story.page];
      pet.dataset.pose = pet.dataset.pose === current.pose
        ? (current.chapter === 'guard' ? 'dive' : 'inspect') : current.pose;
      return;
    }
    dance(scenes[story.page].chapter==='guard'?'search':'check',()=>{
      pet.dataset.pose=scenes[story.page].pose;
    });
  };
  document.addEventListener('visibilitychange',()=>{
    if (document.hidden && (busy || playback==='playing')) {
      cancelTour(playback==='playing'?'paused':'idle');
      pet.dataset.pose = scenes[story.page].pose;
    }
  });
}
try { init(); } catch {
  $('.room').hidden=true;
  set('#fail',text.issue);
  $('#fail').hidden=false;
}
