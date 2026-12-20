/* Run inside the packaged WebView. Only computed styles and element geometry are inspected.
   No source parsing, no raw data URI scan, no reading of other applications. */
(() => {
  const app=document.getElementById('app').contentDocument;
  const samples=[], unknown=[], tokens=[];
  const parse=value=>{
    if(!value.startsWith('rgb')||value.length>72)return null;
    const n=value.match(/[0-9.]+/g)?.map(Number);
    return n?.length===3?[...n,1]:n?.length===4?n:null;
  };
  const over=(a,b)=>a.slice(0,3).map((c,i)=>a[3]*c+(1-a[3])*b[i]);
  const light=rgb=>rgb.slice(0,3).map(n=>n/255).reduce((sum,c,i)=>sum+[.2126,.7152,.0722][i]*
    (c<=.04045?c/12.92:Math.pow((c+.055)/1.055,2.4)),0);
  const ratio=(a,b)=>(Math.max(a,b)+.05)/(Math.min(a,b)+.05);
  function probe(el,token,prop){
    if(!el)return;
    const root=el.ownerDocument.documentElement;
    const s=root.style,prev=s.getPropertyValue(token),before=getComputedStyle(el)[prop];
    const value=parseFloat(getComputedStyle(root).getPropertyValue(token));
    if(!Number.isFinite(value))return;
    s.setProperty(token,(value+3)+'px');
    const after=getComputedStyle(el)[prop];
    prev?s.setProperty(token,prev):s.removeProperty(token);
    tokens.push({token,prop,before,after,linked:Math.abs(parseFloat(after)-parseFloat(before)-3)<.01});
  }
  probe(document.querySelector('header'),'--sp-2','paddingTop');
  probe(document.querySelector('header'),'--sp-4','paddingLeft');
  const card=[...app.querySelectorAll('.dg-card')].find(e=>e.getClientRects().length);
  if(card){
    const style=getComputedStyle(app.documentElement),pad=getComputedStyle(card).paddingLeft;
    const token=[1,2,3,4,5,6,8,10].map(i=>'--sp-'+i).find(t=>style.getPropertyValue(t).trim()===pad);
    if(token)probe(card,token,'paddingLeft');
    else tokens.push({token:'--sp-*',prop:'paddingLeft',before:pad,linked:false});
  }
  function inspect(el,area,pseudo){
    const style=getComputedStyle(el,pseudo),fg=parse(style.color);
    const name=area+'/'+el.tagName.toLowerCase()+(el.id?'#'+el.id:'')+(pseudo||'');
    const layers=[];
    if(!fg||fg[3]!==1||pseudo&&Number(style.opacity)!==1){unknown.push(name+' translucent ink');return}
    let opaque=false;
    for(let p=el;p;p=p.parentElement){
      const c=getComputedStyle(p);
      if(c.opacity!=='1'||c.filter!=='none'||c.mixBlendMode!=='normal'||c.textShadow!=='none'){
        unknown.push(name+' effect');return;
      }
      if(opaque)continue;
      // This comparison never traverses a long URL or evaluates it as a regular expression.
      if(c.backgroundImage!=='none'){unknown.push(name+' image/gradient');return}
      const bg=parse(c.backgroundColor);
      if(!bg){unknown.push(name+' color space');return}
      if(bg[3])layers.push(bg);
      opaque=bg[3]===1;
    }
    const range=[0,255].map(v=>light(layers.reduceRight((b,a)=>over(a,b),[v,v,v])));
    const ink=light(fg);
    const min=ink>=range[0]&&ink<=range[1]?1:Math.min(...range.map(bg=>ratio(ink,bg)));
    if(!Number.isFinite(min)){unknown.push(name+' invalid luminance');return}
    samples.push({name,ink:style.color,min:Math.floor(min*1000)/1000});
  }
  for(const [doc,area] of [[document,'shell'],[app,'page']]){
    for(const el of doc.body.querySelectorAll('*')){
      if(el.matches('script,style,noscript,option,svg,link,meta,template'))continue;
      if(!el.checkVisibility({visibilityProperty:true,opacityProperty:true})||!el.getClientRects().length)continue;
      if(el.matches('textarea,select,input:not([type=range],[type=checkbox],[type=radio])')||
        [...el.childNodes].some(n=>n.nodeType===3&&n.textContent.trim()))inspect(el,area);
      if(el.matches('textarea[placeholder],input[placeholder]')&&!el.value)inspect(el,area,'::placeholder');
    }
  }
  const values=samples.map(s=>s.min), page=samples.filter(s=>s.name.startsWith('page/'));
  const pass=values.length>0&&page.length>0&&Math.min(...values)>=4.5&&!unknown.length&&
     tokens.length>=2&&tokens.every(t=>t.linked);
  return {pass,min:values.length?Math.min(...values):null,count:values.length,tokens,unknown,samples,
    theme:app.documentElement.dataset.dgTheme,material:app.documentElement.dataset.dgMaterial,
    pageMode:app.documentElement.dataset.dgPage,
    fonts:[...app.fonts].map(f=>[f.family,f.status]),
    roots:[document.documentElement,document.body,app.documentElement,app.body].map(e=>getComputedStyle(e).backgroundColor)};
})()
