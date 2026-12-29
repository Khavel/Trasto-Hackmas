import { money } from '../prices.mjs';
import { sites } from '../routes.mjs';
import { publicPage } from '../public.mjs';
import { siteKeys, accessFor } from './settings.mjs';

const words={
  en:{
    local:'On this device',manual:'Try the sample shop',automatic:'Automatic checks',
    arrow:'I’ll pop up on the page if I spot a price jump. ↑ means higher, ? means unclear.',
    disclosure:'Chrome grants access to the host. I check only the listed page. On custom pages I may read one public renewal link on the same host without cookies. The site can see that request and my card.',
    enableHere:'Check this page automatically',approved:'On for this page',fromPage:'Visible price card.',fromLink:'Linked renewal terms.',
    plan:'Fine print',loading:'Give me a second…',tally:' of ',
    plans:{
      monthly:['Monthly offer','Confirm eligibility and extra fees.'],
      away:['Orbtile · Away','First subscription without a licence. I count payments after the trial. Other discounts can change the total.'],
      solo:['Premium Individual','For people who have never tried Premium. Check eligibility and taxes.'],
      duo:['Premium Duo','For couples living together. “No additional cost” can still include a monthly fee.']
    },
    failed:{
      outside:['My lens is tucked away.','Enable a pricing page below. I’ll check it automatically next time, too.'],
      multiple:['I see several plans.','I won’t mix the terms of different subscriptions.'],
      waiting:['I’m checking the page.','I’ll wait for the price to settle.'],
      unverified:['I couldn’t verify the renewal.','Check the linked terms before paying. Reload to try a fresh check.'],
      expired:['Check the end date.','This offer ends today, has expired or has no verifiable end date in Madrid.'],
      conflict:['Something doesn’t add up.','The amounts or plan details disagree. Check the full terms.'],
      interrupted:['I couldn’t check it.','Reopen the page and click my icon. I cleared the earlier price.']
    },
    unknown:['I can’t verify this offer.','I need a clear monthly price and renewal on the same plan.'],
    limit:'Watch that “up to”.',rise:'The price goes up.',steady:'No price increase.',
    period:' for 12 payments',upTo:'Up to ',one:'month',many:'months',at:' at ',per:' a month.',
    first:'First payment of ',then:'Then ',range:' Includes the case with no discount.',ends:' Ends on ',
    permissions:'I couldn’t confirm access. Check permissions in Chrome.',
    enabled:'On. I’ll check when the price card is visible.',denied:'Permission wasn’t granted.',
    removed:'Permission removed.',review:'Check site access in Chrome.',error:'I couldn’t change access. Check the site settings in Chrome.'
  },
  es:{
    local:'Solo en este equipo',manual:'Probar la tienda de ejemplo',automatic:'Lectura automática',
    arrow:'Te aviso en la página si sube la cuota. ↑ indica una subida y ? una duda.',
    disclosure:'Chrome permite leer el dominio. Solo reviso la página indicada. En las que añadas puedo consultar un enlace público de renovación del mismo dominio sin cookies. La web puede detectar la consulta y mi aviso.',
    enableHere:'Revisar esta página automáticamente',approved:'Activada para esta página',fromPage:'Precio visible.',fromLink:'Condiciones de renovación enlazadas.',
    plan:'La letra pequeña',loading:'Dame un segundo…',tally:' de ',
    plans:{
      monthly:['Oferta mensual','Comprueba los requisitos y otros cargos.'],
      away:['Orbtile · Away','Sin licencia y en la primera suscripción. Se cuentan las cuotas tras la prueba. Otros descuentos pueden cambiar el total.'],
      solo:['Premium Individual','Solo si nunca has probado Premium. Comprueba los requisitos e impuestos.'],
      duo:['Premium Duo','Para parejas que convivan. «Sin coste adicional» no equivale a una cuota de 0 €.']
    },
    failed:{
      outside:['Tengo la lupa guardada.','Activa una página de precios. También la revisaré en tu próxima visita.'],
      multiple:['Veo varios planes.','No mezclaré las condiciones de dos suscripciones.'],
      waiting:['Estoy revisando la página.','Espero a que se estabilice el precio.'],
      unverified:['No pude confirmar la renovación.','Revisa las condiciones antes de pagar. Recarga para volver a comprobar.'],
      expired:['La fecha no está clara.','La oferta vence hoy, ya ha vencido o no se puede comprobar la fecha en Madrid.'],
      conflict:['Algo no cuadra.','Las cifras o el plan de la ficha no coinciden. Revisa las condiciones completas.'],
      interrupted:['No pude comprobarlo.','Vuelve a abrir la ficha y pulsa mi icono. No estoy mostrando una tarifa anterior.']
    },
    unknown:['No veo una oferta clara.','Necesito el precio mensual y la renovación de un mismo plan.'],
    limit:'Ojo con el «hasta».',rise:'Sube la cuota.',steady:'La cuota no sube.',
    period:' en 12 cuotas',upTo:'Hasta ',one:'mes',many:'meses',at:' a ',per:' al mes.',
    first:'Primera cuota de ',then:'Luego, ',range:' Incluyo el caso sin descuento.',ends:' Vence el ',
    permissions:'No pude confirmar los permisos. Compruébalos en Chrome.',
    enabled:'Activada. La revisaré cuando aparezca el precio.',denied:'No se ha concedido el permiso.',
    removed:'Permiso retirado.',review:'Comprueba el permiso en Chrome.',error:'No pude cambiar el permiso. Revisa los ajustes del sitio en Chrome.'
  }
};

export function panel(doc,api){
  const node=id=>doc.getElementById(id);
  const set=(id,value)=>{node(id).textContent=value;};
  // Language lives only as long as this popup. Redisplay the already reduced model
  // without requesting another grant or reading the merchant page again.
  let locale='en', w=words.en, last, result='', initial=true;
  const eur=value=>money(value,locale);
  let health={};
  function report(){
    const pick=(en,es)=>locale==='es'?es:en;
    const {grant,registered,last,paired}=health;
    set('health',pick('Last automatic check','Última lectura automática'));
    set('access',grant===undefined?pick('Open a pricing page.','Abre una página de precios.'):
      !grant?pick('Chrome access missing.','Falta el permiso de Chrome.'):
      !registered?pick('Reader off. Enable the page below.','Lectura desactivada. Activa la página abajo.'):
      pick('Access granted · reader registered','Con permiso · lectura activada'));
    const stages={
      card:pick('Page card attached','Aviso en la página'),alert:pick('Rise detected · card unconfirmed','Subida · aviso sin confirmar'),
      quiet:w.steady,injection:pick('Chrome blocked the reader','Chrome bloqueó el lector'),
      missing:pick('Price card missing','Falta la oferta'),changed:pick('Offer format changed','Formato nuevo'),
      eligibility:pick('Eligibility unclear','Requisitos sin confirmar')
    };
    const when=last?new Date(last.at).toISOString().slice(11,19)+' UTC · ':'';
    set('diagnosis',last?when+(stages[last.stage]??w.failed[last.stage]?.[0]??last.stage):
      pick('No automatic result this session.','Aún sin lectura en esta sesión.'));
    const delivery={shown:pick('Desktop accepted','Recibido en el escritorio'),quiet:pick('Desktop muted or busy','En silencio u ocupado'),
      offline:pick('Start desktop Trasto','Abre Trasto'),unavailable:pick('Desktop link unavailable','Enlace no disponible'),
      rejected:pick('Desktop rejected the message','Mensaje rechazado')};
    set('desktop',paired?(delivery[last?.desktop]??pick('Desktop · awaiting a new alert','Escritorio · sin aviso nuevo')):'');
  }
  const status=key=>{result=key;set('status',w[key]??'');};
  function labels(){
    const isEs=locale==='es';
    doc.documentElement.lang=locale;
    doc.title='Trasto · '+w.plan;
    report();
    for(const key of ['local','manual','automatic','arrow','disclosure'])set(key,w[key]);
    node('language').lang=isEs?'en':'es';
    set('language',isEs?'English':'Español');
    const link=node('manual').parentElement;
    if(link.hasAttribute('href'))link.href=isEs?'lab-es.html':'lab.html';
    if(!initial)showSites();
    status(result);
    if(initial){set('plan',w.plan);set('summary',w.loading);}
    else display(last);
  }
  node('language').onclick=()=>{
    locale=locale==='en'?'es':'en';
    w=words[locale];
    labels();
  };
  labels();
  function display(model){
    last=model;
    const show=['alert','quiet'].includes(model?.state)&&Object.hasOwn(w.plans,model.plan);
    if(initial)node('choices').open=!show;
    initial=false;
    node('proof').hidden=!show;
    for(const id of ['price','first','period'])set(id,'');
    if(!show){
      const reason=model?.reason;
      const [headline,details]=Object.hasOwn(w.failed,reason)?w.failed[reason]:w.unknown;
      node('pet').dataset.pose=reason==='outside'?'asleep':'inspect';
      set('plan',w.plan);
      set('summary',headline);
      set('why',details);
      return;
    }
    const [name,eligibility]=w.plans[model.plan];
    const {upTo,duration,first,renewal,low,high}=model;
    node('pet').dataset.pose=upTo?'inspect':model.state==='alert'?'warning':'asleep';
    set('plan',name);
    set('summary',upTo?w.limit:model.state==='alert'?w.rise:w.steady);
    set('price',(low===high?eur(low):eur(low)+' – '+eur(high))+w.period);
    set('first',duration===1&&!upTo?w.first+eur(first)+'.':(upTo?w.upTo:'')+duration+' '+(duration===1?w.one:w.many)+w.at+eur(first)+w.per);
    set('period',w.then+eur(renewal)+w.per+(upTo?w.range:''));
    const end=model.ends&&locale==='es'?model.ends.split('-').reverse().join('/'):model.ends;
    set('why',(model.plan==='monthly'?(model.source==='link'?w.fromLink:w.fromPage)+' ':'')+eligibility+(end?w.ends+end+'.':''));
  }
  let extra=[],data={custom:[]};
  function showSites(){
    extra=[];
    const wrap=node('custom');
    wrap.replaceChildren();
    const active=data.custom??[];
    const targets=[...(data.here?[data.here]:[]),...active];
    for(const address of targets){
      const page=publicPage(address);
      if(page?.key!=='custom')continue;
      const row=doc.createElement('div'),label=doc.createElement('label');
      const name=doc.createElement('b'),value=doc.createElement('span'),toggle=doc.createElement('input');
      row.className='option';
      toggle.type='checkbox';
      toggle.id='choice-'+extra.length;
      toggle.checked=active.includes(address);
      toggle.setAttribute('role','switch');
      toggle.setAttribute('aria-describedby','disclosure');
      label.htmlFor=toggle.id;
      name.textContent=toggle.checked?w.approved:w.enableHere;
      value.textContent=page.caption;
      toggle.onchange=()=>change(page,toggle);
      label.append(name,value);
      row.append(label,toggle);
      wrap.append(row);
      extra.push(toggle);
    }
    const count=active.length+siteKeys.filter(k=>data[k]).length;
    set('tally',count+w.tally+(siteKeys.length+extra.length));
  }
  const lock=busy=>[...siteKeys.map(node),...extra].forEach(box=>{box.disabled=busy;});
  let revision=0;
  async function refresh(){
    const token=++revision;
    lock(true);
    try{
      health=await api.runtime.sendMessage({type:'diagnostic'}).catch(()=>null)??{};
      report();
      const flags=await api.runtime.sendMessage({type:'sync'});
      if(siteKeys.some(key=>typeof flags?.[key]!=='boolean'))throw Error('state');
      if(token!==revision)return;
      for(const key of siteKeys)node(key).checked=flags[key];
      data=flags;
      showSites();
      lock(true);
      let fact=await api.runtime.sendMessage({type:'read'});
      if(fact?.reason==='waiting'&&token===revision){
        display(fact);
        await new Promise(resolve=>setTimeout(resolve,450));
        if(token!==revision)return;
        fact=await api.runtime.sendMessage({type:'read'});
      }
      if(token===revision)display(fact);
    }catch{
      if(token===revision){
        display({reason:'interrupted'});
        status('permissions');
      }
    }finally{
      if(token===revision)lock(false);
    }
  }
  async function change(page,toggle){
    const enable=toggle.checked;
    lock(true);
    ++revision;
    status('');
    try{
      const grant=accessFor(page);
      if(enable){
        // Start both calls in the click handler. Awaiting a worker round-trip
        // before request() can lose Chrome's user gesture.
        const prepared=api.runtime.sendMessage({type:'prepare',address:page.address}).catch(()=>false);
        let ok=false;
        try{ok=await api.permissions.request(grant);}
        finally{
          await prepared;
          if(!ok)await api.runtime.sendMessage({type:'cancel',address:page.address}).catch(()=>{});
        }
        if(ok){
          let armed=false;
          try{armed=await api.runtime.sendMessage({type:'enable',address:page.address})===true;}
          finally{if(!armed)await api.permissions.remove(grant);}
          status(armed?'enabled':'error');
        }else status('denied');
      }else{
        await api.runtime.sendMessage({type:'quiet',address:page.address}).catch(()=>{});
        const ok=await api.permissions.remove(grant);
        status(ok?'removed':'review');
      }
    }catch{
      status('error');
    }
    await refresh();
  }
  for(const key of siteKeys)node(key).onchange=()=>change(publicPage(sites[key].address),node(key));
  return refresh();
}
