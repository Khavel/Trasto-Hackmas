export const labels={
  es:{
    title:'Trasto · La letra pequeña',local:'Solo en tu equipo',switchTo:'EN',lang:'Switch to English',
    kicker:'Letra pequeña  /  automática',headline:'¿Y después, cuánto?',lead:'Cambia la oferta. Trasto revisa la letra pequeña por su cuenta.',
    fiction:'Tienda ficticia',termsLink:'Condiciones de renovación',publicClause:'Documento de ejemplo',missingLink:'Falta el precio de renovación',
    swap:'Prueba',regular:'Oferta',noTerms:'Sin datos',checking:'Comprobando el precio…',checkingShort:'Un segundo…',
    proofLine:'Ver la frase',hideLine:'Ocultar la frase',returnAuto:'Volver a la lectura automática',fallback:'Comprobar otra oferta a mano',
    linked:'Fuente · Condiciones enlazadas del ejemplo.',visibleRate:'Fuente · La propia oferta.',
    unverified:'Veo la oferta, pero no está claro el precio de renovación. Compruébalo antes de pagar.',
    manualLead:'Introduce los importes mensuales o pega solo la frase con el precio.',
    listings:{
      coffee:['5 €','el primer mes','5 € el primer mes. Después, 20 € al mes.'],
      limited:['8 €','al mes durante hasta 3 meses','8 € al mes durante hasta 3 meses. Luego, 15 € al mes.'],
      flat:['5 €','el primer mes',null,'Luego, 5 € al mes.'],
      mismatch:['5 €','el primer mes','9 € el primer mes. Después, 20 € al mes.'],
      missing:['5 €','el primer mes',null]
    },
    mode:'Cómo introducir el precio',text:'Leer una oferta',numbers:'Usar cifras',terms:'Condiciones de la oferta',clear:'Borrar',
    compare:'Comprobar también el precio del anuncio',ad:'Frase de bienvenida del anuncio',
    placeholder:'5 € el primer mes. Después, 20 € al mes.',adHint:'5 € el primer mes',
    amount:'Oferta al mes (€)',renewal:'Luego al mes (€)',duration:'Duración de la oferta',upto:'Es una duración máxima',
    samples:'Prueba',exampleGroup:'Ejemplos que sustituyen la frase',coffee:'5 € → 20 €',trial:'Gratis',limited:'Hasta 3 meses',flat:'Sin subida',mismatch:'No cuadra',
    receipt:'Si te quedas…',period:'Meses que quieres comparar',plural:'meses',one:'mes',
    unknown:'No me salen las cuentas',retry:'Introducir las cifras',missing:'Me falta el precio de renovación. Pega la frase completa con las dos tarifas.',
    format:'Necesito una oferta en euros con dos precios y renovación mensual. Si hay permanencia, impuestos o varias tarifas, comprueba los términos completos.',
    periodError:'Me falta saber cuánto dura la oferta o si ese importe es por mes. No voy a adivinarlo.',
    conflict:'El precio inicial o la duración no coinciden con el anuncio. Comprueba el plan y sus condiciones.',
    invalid:'Usa importes en euros desde 0 hasta 999999,99 con dos decimales como máximo. Sin símbolos ni separadores de miles.',
    alert:'¡Mira el asterisco!',quiet:'Todo en su sitio.',ask:'Me falta una pista.',range:'Ojo con el «hasta».',
    rise:'Después sube {delta} al mes.',same:'La cuota mensual se mantiene.',drop:'Después baja {delta} al mes.',
    exact:'La oferta dura {time}. Luego, {renewal} al mes.',
    possible:'El intervalo incluye el caso sin descuento. El desglose supone {time} de oferta.',
    bound:'Es un máximo de {time}. Luego, {renewal} al mes.',
    intro:'Con oferta',standard:'Tarifa normal',renew:'Después',mul:'{count} × {rate}',
    manual:'Cálculo con tus cifras.',compared:'Coinciden importe y duración.',clause:'Según la frase que has pegado.',sample:'Ejemplo de precio mensual.',
    unknownNote:'Si no lo veo claro, dejo el total en blanco.',
    limitations:'Solo euros y cuotas mensuales. Comprueba requisitos, impuestos y permanencia antes de contratar.',
    guide:'Qué puede comprobar',close:'Cerrar ayuda',credits:'Licencias de las tipografías',
    use:'La tienda ficticia y sus condiciones están incluidas en la página. Elige una oferta y observa cómo la revisa Trasto. También puedes comprobar otro precio a mano.',
    privacyInfo:'Esta demo funciona en una sola pestaña. No lee otras webs, no guarda el texto ni consulta precios externos. Para otras webs se requiere la extensión de Chrome y dar permiso a cada página de precios.',
    boundaries:'El resultado suma cuotas mensuales según las cifras indicadas. No verifica que te corresponda la promoción ni incluye importes adicionales. Con «hasta» enseña el intervalo entre recibir la duración máxima y no recibir descuento. La comparación solo comprueba el importe y la duración, sin autenticar el plan ni el comercio.',
    poses:{warning:'Trasto enseña el asterisco de un recibo.',inspect:'Trasto estudia un recibo con la lupa.',asleep:'Trasto duerme sobre su cola.'},
    examples:{
      coffee:['5 € el primer mes. Después, 20 € al mes.'],
      trial:['3 meses gratis. Luego, 11,99 € al mes.'],
      limited:['8 € al mes durante hasta 3 meses. Luego, 15 € al mes.'],
      flat:['5 € el primer mes. Luego, 5 € al mes.'],
      mismatch:['9 € el primer mes. Después, 20 € al mes.','5 € el primer mes']
    }
  },
  en:{
    title:'Trasto · Fine print',local:'On this device',switchTo:'ES',lang:'Cambiar a español',
    kicker:'Fine print  /  automatic',headline:'What’s the next bill?',lead:'Change the offer. Trasto checks the renewal.',
    fiction:'Sample shop',termsLink:'Renewal terms',publicClause:'Sample document',missingLink:'Renewal price missing',
    swap:'Try',regular:'Intro deal',noTerms:'No terms',checking:'Checking the price…',checkingShort:'One second…',
    proofLine:'Show me the line',hideLine:'Hide the line',returnAuto:'Back to automatic checks',fallback:'Check a different offer by hand',
    linked:'Source · Linked renewal terms in this demo.',visibleRate:'Source · On the price card.',
    unverified:'I can see the offer, but there’s no clear renewal price. Check before paying.',
    manualLead:'Enter the monthly rates or paste just the pricing sentence.',
    listings:{
      coffee:['€5','for the first month','€5 for the first month. Then €20/month.'],
      limited:['€8','per month for up to 3 months','€8 per month for up to 3 months. Then €15/month.'],
      flat:['€5','for the first month',null,'Then €5/month.'],
      mismatch:['€5','for the first month','€9 for the first month. Then €20/month.'],
      missing:['€5','for the first month',null]
    },
    mode:'How to enter the price',text:'Read an offer',numbers:'Use numbers',terms:'Offer terms',clear:'Clear',
    compare:'Check the advertised price too',ad:'Introductory phrase from the ad',
    placeholder:'€5 for the first month. Then €20/month.',adHint:'€5 for the first month',
    amount:'Intro per month (€)',renewal:'Then per month (€)',duration:'Intro period',upto:'This is a maximum',
    samples:'Try',exampleGroup:'Examples replace the current offer',coffee:'€5 → €20',trial:'Free trial',limited:'Up to 3 months',flat:'Flat price',mismatch:'Mismatch',
    receipt:'If you stay for…',period:'Months to compare',plural:'months',one:'month',
    unknown:'I can’t confirm the total',retry:'Enter the numbers',missing:'I need a renewal price. Paste the full sentence with both rates.',
    format:'I need two euro prices and monthly renewal. Check the full terms if there’s an annual commitment, tax or more than one offer.',
    periodError:'How long is the deal, and is that amount per month? I’d rather leave the total blank.',
    conflict:'The starting price or duration differs from the ad. Check that the offer and terms describe the same plan.',
    invalid:'Enter amounts from 0 to 999999.99 with up to two decimals. Leave out symbols and thousands separators.',
    alert:'The price goes up!',quiet:'Nothing to flag.',ask:'I need another clue.',range:'Careful with “up to”.',
    rise:'It goes up by {delta} a month.',same:'The monthly rate stays the same.',drop:'It goes down by {delta} a month.',
    exact:'The offer lasts {time}. Then it’s {renewal} a month.',
    possible:'The range includes getting no discount. This breakdown assumes {time} at the intro rate.',
    bound:'Up to {time} at the intro rate. Then {renewal} a month.',
    intro:'Intro',standard:'Regular',renew:'Then',mul:'{count} × {rate}',
    manual:'Calculated from your figures.',compared:'Intro price and duration match.',clause:'Based on the pasted sentence.',sample:'Example monthly pricing.',
    unknownNote:'When the evidence is unclear I leave the total blank.',
    limitations:'Monthly payments in euros only. Check eligibility, taxes and commitments before subscribing.',
    guide:'What I can check',close:'Close help',credits:'Font licences',
    use:'The sample shop and its renewal document are built into this page. Pick an offer to watch Trasto check it. You can also try your own prices using “Check a different offer by hand”.',
    privacyInfo:'This demo runs in one tab. It never reads other websites, stores input or sends requests for prices. Real websites require the separate Chrome add-on and approval for each pricing page.',
    boundaries:'The total adds up the monthly fees you provide. It cannot verify your eligibility and excludes other fees. “Up to” shows a range from getting the full promotion to getting no discount. Only the introductory amount and duration are compared. Check the merchant and plan yourself.',
    poses:{warning:'Trasto holds up the asterisk on a receipt.',inspect:'Trasto inspects a receipt with his lens.',asleep:'Trasto is asleep on his tail.'},
    examples:{
      coffee:['€5 for the first month. Then €20/month.'],
      trial:['3 free months. Then €11.99/month.'],
      limited:['€8 per month for up to 3 months. Then €15/month.'],
      flat:['€5 for the first month. Then €5/month.'],
      mismatch:['€9 for the first month. Then €20/month.','€5 for the first month']
    }
  }
};
export function interpolate(template,parts){
  return template.replace(/\{([a-z]+)\}/gu,(_,key)=>{
    if(!Object.hasOwn(parts,key))throw Error(key);
    return String(parts[key]);
  });
}
