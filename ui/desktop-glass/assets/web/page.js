(() => {
  'use strict';
  if (window===parent || !parent.DesktopGlass) return;
  const api=parent.DesktopGlass;
  Object.defineProperty(window,'DesktopGlass',{value:api});
  function sync(s){
    const r=document.documentElement;
    r.dataset.dgTheme=s.theme;r.dataset.dgMaterial=s.material;
    r.dataset.dgReduce=s.reduce;r.dataset.dgPage=s.cards?'cards':'paper';
    r.style.setProperty('--dg-transmission',s.transmission);
    if(typeof s.card==='number')r.style.setProperty('--dg-alpha',(s.card/100).toString());
    dispatchEvent(new CustomEvent('desktopglasschange',{detail:s}));
  }
  const update=e=>sync(e.detail);
  parent.addEventListener('desktopglasschange',update);
  addEventListener('pagehide',()=>parent.removeEventListener('desktopglasschange',update),{once:true});
  sync(api.state);
})();
