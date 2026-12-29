const clock=new Intl.DateTimeFormat('en-GB',{timeZone:'Europe/Madrid',year:'numeric',month:'2-digit',day:'2-digit'});
export function madridDay(when) {
  const values=Object.fromEntries(clock.formatToParts(when).map(({type,value})=>[type,value]));
  return [values.year,values.month,values.day].join('-');
}
