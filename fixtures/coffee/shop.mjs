// The same fictional shop is used by tools/real-runs.mjs and by the web puzzle.
// A checkout screen, a renewal screen and an annual quote are separate tests.
// Only these known fixtures have amounts. A visitor's TRX never supplies one.
export function coffeeShop(round){
  if(![1,2,3,4].includes(round))throw new Error('Unsupported shop round.');
  const first=round===3?600:500;
  const renewal=round===1?500:2000;
  const includesIntro=round>=3;
  const annual=includesIntro?500+11*renewal:12*renewal;
  return {first,renewal,includesIntro,annual};
}

export const priceTargets=[500,2000,22500];
