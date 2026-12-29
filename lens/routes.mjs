// Each entry points at exactly one public pricing page. Chrome itself grants an
// entire origin. Both the script registration and this second guard narrow it.
export const sites=Object.freeze({
  music:Object.freeze({address:'https://www.spotify.com/es/premium/',name:'Spotify · Premium ES',
    scope:'section[data-testid="intro-section"]'}),
  away:Object.freeze({address:'https://orbtile.com/pricing',name:'Orbtile · Away',
    scope:'main article.away-card'})
});
export const siteFor=address=>Object.keys(sites).find(k=>sites[k].address===address);
