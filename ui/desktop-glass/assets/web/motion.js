// Optional. Persist your change in commit() synchronously. Animations never own business state.
window.GlassMotion=Object.freeze({
  reduce:()=>document.documentElement.dataset.dgReduce==='true'||matchMedia('(prefers-reduced-motion: reduce)').matches,
  flip(container,commit){
    const before=new Map([...container.querySelectorAll('[data-flip]')].map(e=>[e.dataset.flip,e.getBoundingClientRect()]));
    commit();
    if(GlassMotion.reduce())return;
    for(const el of container.querySelectorAll('[data-flip]')){
      const a=before.get(el.dataset.flip),b=el.getBoundingClientRect();
      if(!a||!b.width||!b.height)continue;
      const x=a.left-b.left,y=a.top-b.top;
      if(Math.hypot(x,y)<.5)continue;
      el.getAnimations().filter(a=>a.id==='dg-flip').forEach(a=>a.cancel());
      el.animate([{translate:x+'px '+y+'px'},{translate:'0 0'}],
        {id:'dg-flip',duration:235,easing:'cubic-bezier(.18,.78,.24,1)'});
    }
  },
  // A touch hint stays legible after lift. Mouse users can leave immediately.
  hint(node,show,hide){
    let timer;
    const stop=()=>{clearTimeout(timer);hide()};
    node.addEventListener('pointermove',e=>{if(e.pointerType==='mouse')show(e)});
    node.addEventListener('pointerleave',e=>{if(e.pointerType==='mouse')stop()});
    node.addEventListener('pointerup',e=>{
      if(e.pointerType!=='mouse'){clearTimeout(timer);show(e);timer=setTimeout(stop,2100)}
    });
    node.addEventListener('focus',show);node.addEventListener('blur',stop);
  }
});
