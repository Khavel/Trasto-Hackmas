// The page is an offline player. Only the C# agent makes decisions.
export const scenes = Object.freeze({
  bet:      {chapter:'guard', pose:'peek',      frame:0, next:'swap',    animation:'search', puzzle:true},
  swap:     {chapter:'guard', pose:'found',     frame:1, next:'settled', animation:'verify', puzzle:true},
  settled:  {chapter:'guard', pose:'gift',      frame:2, next:'entry',   animation:'peek', puzzle:true},
  entry:    {chapter:'guard', pose:'peek',      frame:1, next:'pending', animation:'search'},
  pending:  {chapter:'guard', pose:'found',     frame:1, next:'read',    animation:'nap'},
  read:     {chapter:'guard', pose:'asleep',    frame:4, next:'clear',   animation:'wake'},
  clear:    {chapter:'guard', pose:'gift',      frame:6, next:'plan',    animation:'nap'},
  plan:     {chapter:'price', pose:'asleep',    frame:0, next:'raise',   animation:'check'},
  raise:    {chapter:'price', pose:'warning',   frame:5, next:'flat',    animation:'verify'},
  flat:     {chapter:'price', pose:'gift',      frame:7, next:'entry',   animation:'peek'}
});

export function facts(record) {
  if (record?.mode !== 'recorded' || record.content !== 'synthetic' ||
      record.provider !== 'box' || !record.removed || record.receipts?.length !== 8)
    throw Error('Expected the verified Sprite rehearsal');
  const decisions = record.receipts.map(row => row.observation);
  const [idle, morning, repeat, acknowledged, read, deal, green, changed] = decisions;
  const receipts = decisions.map(row => row.delivery).join(' ');
  if (receipts !== 'none show repeat read read show withdraw withdraw' ||
      decisions.some(row => row.source !== 'box' || row.schema !== 1) ||
      idle.reads.length || acknowledged.reads.length || !morning.ticket ||
      [repeat, acknowledged, read].some(row => row.ticket !== morning.ticket) ||
      !deal.ticket || deal.ticket === morning.ticket || green.ticket || changed.ticket)
    throw Error('Receipt sequence differs from the recording');

  function stats(runs) {
    const byName = {};
    let before=0, after=0, total=0;
    for (const {first,latest} of runs.night.lanes) {
      const current = latest ?? first;
      if (first.lane !== current.lane || first.total !== current.total) throw Error('Mismatched lanes');
      before += first.total-first.passed;
      after += current.total-current.passed;
      total += current.total;
      byName[first.lane] = {first, current, repeated:!!latest};
    }
    return {before, after, total, byName};
  }
  const start = stats(morning), end = stats(green);
  const price = deal.price, steady = changed.price;
  const reads = decisions.flatMap(row=>row.reads);
  if (start.before !== 3 || start.after !== 1 || start.byName.cart.current.passed !== 17 ||
      start.byName.login.current.passed !== 40 || end.total !== start.total || end.after ||
      price.firstCents !== 500 || price.renewalCents !== 2000 ||
      price.firstCents + 11*price.renewalCents !== price.yearCents ||
      steady.firstCents !== price.firstCents || steady.firstCents !== steady.renewalCents ||
      12*steady.firstCents !== steady.yearCents || reads.length !== record.gatewayReads ||
      reads.reduce((n,r)=>n+r.calls,0) !== record.httpRequests)
    throw Error('Unexpected rehearsal inputs');
  return {start,end,price,steady,extra:price.yearCents-steady.yearCents, decisions};
}

// The December 29 recording is a separate, real TRX run. No file IDs
// or test names travel with it. These are aggregate changes by identity.
export function puzzleFacts(r) {
  const events=r.receipts.map(row=>row.observation);
  const [wake,repeat,clear]=events;
  const pair=wake.night.lanes[0], end=clear.night.lanes[0];
  const delta=wake.night.changes;
  const same=(a,b)=>JSON.stringify(a)===JSON.stringify(b);
  if (r.mode!=='recorded' || r.provider!=='box' || r.content!=='synthetic' ||
      !r.connected || !r.complete || !r.removed || !r.binaryVerified || !r.private ||
      r.runtime!=='sprites_2' || r.httpRequests!==6 || r.gatewayReads!==6 ||
      events.map(e=>e.delivery).join(' ')!=='show repeat withdraw' ||
      events.some(e=>e.schema!==1 || e.source!=='box' || e.event!=='guard' ||
        e.night.lanes.length!==1 || e.reads.length!==2 ||
        e.reads.some((read,i)=>read.slot!==['night','again'][i] || read.result!=='read' || read.calls!==1)) ||
      !wake.ticket || clear.ticket || wake.ticket!==repeat.ticket ||
      wake.reason!=='new-failure' || repeat.reason!==wake.reason || clear.reason!=='recovered' ||
      wake.state!=='alert' || repeat.state!=='alert' || clear.state!=='quiet' ||
      !same(wake.night,repeat.night) || !same(pair.first,end.first) ||
      [pair.first,pair.latest,end.latest].some(x=>x.lane!=='trx' || x.total!==3) ||
      pair.first.passed!==2 || pair.latest.passed!==2 || end.latest.passed!==3 ||
      delta.recovered!==1 || delta.regressions!==1 || delta.persistent!==0 ||
      clear.night.changes.regressions!==0 || clear.night.changes.persistent!==0 ||
      !(pair.first.completedUtc<pair.latest.completedUtc && pair.latest.completedUtc<end.latest.completedUtc))
    throw Error('Expected the verified two-score recording');
  const score=x=>x.passed+'/'+x.total;
  return {before:score(pair.first),after:score(pair.latest),fixed:score(end.latest),
    recovered:delta.recovered,failed:delta.regressions,events};
}

export function startStory() {
  return {page:'bet', guard:'bet', price:'plan', vote:null};
}
// Stop on the last page. Playback is explicit and never runs on a hidden page.
export const dwellMs = Object.freeze({bet:4300,swap:6300,settled:4100,entry:4250,pending:5400,read:3700,clear:3300,plan:4600,raise:7300,flat:0});
export function step(prev, action) {
  const page = prev.page;
  switch (action) {
    case 'restart': return startStory();
    case 'guard': case 'price': return {...prev,page:prev[action]};
    case 'wake': case 'sleep':
      return page==='bet'?{...prev,vote:action,page:'swap',guard:'swap'}:prev;
    case 'fixed': return {...prev,guard:'clear',page:'clear'};
    case 'again': return scenes[page].chapter === 'guard'
      ? {...prev,guard:'entry',page:'entry'} : {...prev,price:'plan',page:'plan'};
    case 'next': {
      if (page === 'flat') return startStory();
      const next = scenes[page].next;
      return {...prev,page:next,[scenes[next].chapter]:next};
    }
    default: return prev;
  }
}
