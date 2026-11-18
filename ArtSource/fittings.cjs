const {TAU,unit,cross,add,mul,sub}=require('./geometry.cjs');
function basis(axis){
  const n=unit(axis),u=unit(cross(Math.abs(n[2])>.92?[0,1,0]:[0,0,1],n));
  return [u,cross(n,u),n];
}
function point(c,u,v,n,x,y,z){return add(c,add(mul(u,x),add(mul(v,y),mul(n,z))));}
function wheel(m,c,r,axis,material='red'){
  const [u,v,n]=basis(axis),p=(x,y,z)=>point(c,u,v,n,x,y,z);
  m.turn(c,[[r*.77,-r*.11],[r*.96,-r*.11],[r,r*.005],[r*.94,r*.105],[r*.78,r*.105],[r*.75,0],[r*.77,-r*.11]],material,{axis,n:24});
  for(let i=0;i<3;i++){
    const a=.32+i*TAU/3;m.rod(c,p(r*.84*Math.cos(a),r*.84*Math.sin(a),0),r*.095,material,7);
  }
  m.drum(p(0,0,-r*.13),r*.22,r*.34,'brassDark',r*.025,6,axis);
}
function gauge(m,c,r,axis=[0,-.88,.48]){
  const [u,v,n]=basis(axis),p=(x,y,z)=>point(c,u,v,n,x,y,z);
  m.drum(p(0,0,-r*.36),r,r*.4,'brass',r*.08,28,n);
  m.drum(p(0,0,r*.025),r*.81,r*.065,'paper',r*.02,28,n);
  for(let i=0;i<7;i++){
    const a=Math.PI*(.85-i*.7/3);
    const q=s=>p(Math.cos(a)*s*r,Math.sin(a)*s*r,r*.10);
    m.rod(q(.58),q(.72),r*.022,'dial',5);
  }
  m.rod(p(-r*.10,-r*.08,r*.12),p(r*.42,r*.41,r*.12),r*.038,'redDark',6);
  m.drum(p(0,0,r*.095),r*.09,r*.06,'dial',.001,8,n);
}
function flange(m,p,axis,r,mat='ironLight',bolts=0) {
  const [u,v,n]=basis(axis),b=r*.21;
  m.drum(add(p,mul(n,-b/2)),r,b,mat,b*.18,bolts?24:12,n);
  for(let j=0;j<bolts;j++) {
    const a=TAU*(j+.5)/bolts;
    m.drum(point(p,u,v,n,r*.79*Math.cos(a),r*.79*Math.sin(a),b*.5),r*.088,b*.26,'charcoal',.001,6,n);
  }
}
function ladder(m,x,y,z,h,w){
  for(const dx of [-w/2,w/2])m.rod([x+dx,y,z],[x+dx,y,z+h],.038,'ironLight',8);
  const steps=Math.round(h/.30);
  for(let i=0;i<=steps;i++)m.rod([x-w/2,y-.003,z+h*i/steps],[x+w/2,y-.003,z+h*i/steps],.027,'brassDark',8);
}
module.exports={wheel,gauge,flange,ladder};
