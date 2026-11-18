// Meshes in tile units. +Y is north and +Z is up.
const PI = Math.PI, TAU = PI * 2;
const add = (a,b) => a.map((x,i) => x+b[i]);
const sub = (a,b) => a.map((x,i) => x-b[i]);
const mul = (a,k) => a.map(x => x*k);
const dot = (a,b) => a[0]*b[0]+a[1]*b[1]+a[2]*b[2];
const cross = (a,b) => [a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]];
const unit = a => mul(a,1/(Math.hypot(...a)||1));
const polar = (r,a,z) => [r*Math.cos(a),r*Math.sin(a),z];
const mix = (a,b,t) => a.map((x,i) => x+(b[i]-x)*t);
const rotate = (p,a) => [p[0]*Math.cos(a)-p[1]*Math.sin(a),p[0]*Math.sin(a)+p[1]*Math.cos(a),p[2]];
const shift = (p,c,a=0) => add(rotate(p,a),c);

class Mesh {
  constructor() { this.tris=[]; this.parts=0; }
  part() { return ++this.parts; }
  face(points,mat,id,normal) {
    const n=normal || unit(cross(sub(points[1],points[0]),sub(points[2],points[0])));
    if(Math.hypot(...n)<0.01) return;
    for(let i=1;i<points.length-1;i++) this.tris.push({p:[points[0],points[i],points[i+1]],n,mat,id});
  }
  // Parallel convex polygon rings. Both end caps are optional for hollow turnings.
  rings(rings,mat,{caps=true,id=this.part(),bands=[]}={}) {
    const count=rings[0].length;
    for(let j=1;j<rings.length;j++) for(let i=0;i<count;i++) {
      const k=(i+1)%count;
      this.face([rings[j-1][i],rings[j-1][k],rings[j][k],rings[j][i]],bands[j-1]||mat,id);
    }
    if(caps) {
      this.face([...rings[0]].reverse(),mat,id);
      this.face(rings.at(-1),mat,id);
    }
    return id;
  }
  turn(c,profile,mat,{n=40,phase=0,angle=TAU,axis=null,id=this.part(),caps=false,bands=[]}={}) {
    const steps=Math.max(2,Math.round(n*angle/TAU));
    let ex=[1,0,0],ey=[0,1,0],ez=[0,0,1];
    if(axis) {
      ez=unit(axis);
      ex=unit(cross(Math.abs(ez[2])<0.85?[0,0,1]:[0,1,0],ez)); ey=cross(ez,ex);
    }
    const rings=profile.map(([r,z])=>Array.from({length:steps+1},(_,i)=>{
      const a=phase+angle*i/steps;
      return add(c,add(mul(ez,z),add(mul(ex,r*Math.cos(a)),mul(ey,r*Math.sin(a)))));
    }));
    for(let j=1;j<rings.length;j++) for(let i=0;i<steps;i++) {
      this.face([rings[j-1][i],rings[j-1][i+1],rings[j][i+1],rings[j][i]],bands[j-1]||mat,id);
    }
    if(caps) { this.face(rings[0].slice(0,-1).reverse(),mat,id); this.face(rings.at(-1).slice(0,-1),mat,id); }
    if(angle<TAU-0.001 && profile.length>=3) {
      // Profiles used for partial revolutions are convex in radial cross-section.
      this.face(rings.map(r=>r[0]),mat,id);
      this.face(rings.map(r=>r.at(-1)).reverse(),mat,id);
    }
    return id;
  }
  drum(c,r,h,mat,bevel=0.015,n=36,axis=null) {
    const b=Math.min(bevel,h*0.33,r*0.3);
    return this.turn(c,[[r-b,0],[r,b],[r,h-b],[r-b,h]],mat,{n,caps:true,axis});
  }
  box(c,w,d,h,mat,{a=0,b=0.012,corner=0.025}={}) {
    const positions=(ww,dd,zz)=>{
      const x=ww/2,y=dd/2,k=Math.max(0.0001,Math.min(corner,x*.75,y*.75));
      return [[-x+k,-y],[x-k,-y],[x,-y+k],[x,y-k],[x-k,y],[-x+k,y],[-x,y-k],[-x,-y+k]].map(([u,v])=>shift([u,v,zz],c,a));
    };
    const v=Math.min(b,h*.28,w*.22,d*.22);
    return this.rings([positions(w-2*v,d-2*v,0),positions(w,d,v),positions(w,d,h-v),positions(w-2*v,d-2*v,h)],mat);
  }
  // A polygon plate extruded along X. Section points are given as [Y,Z].
  plate(x,width,section,mat) {
    let p=section;
    const area=p.reduce((s,v,i)=>s+v[0]*p[(i+1)%p.length][1]-p[(i+1)%p.length][0]*v[1],0);
    if(area<0) p=[...p].reverse();
    const rings=[x-width/2,x+width/2].map(u=>p.map(([y,z])=>[u,y,z]));
    return this.rings(rings,mat);
  }
  rod(p,q,r,mat,n=12) { this.drum(p,r,Math.hypot(...sub(q,p)),mat,r*.14,n,sub(q,p)); }
  beam(p,q,w,d,mat) {
    const along=unit(sub(q,p)), side=unit(cross(along,Math.abs(along[2])>.95?[0,1,0]:[0,0,1])), up=cross(along,side);
    const rings=[p,q].map(c=>[[-1,-1],[1,-1],[1,1],[-1,1]].map(([u,v])=>add(c,add(mul(side,u*w/2),mul(up,v*d/2)))));
    this.rings(rings,mat);
  }
  tube(points,r,mat,n=14) {
    let side;
    const rings=points.map((p,i)=>{
      const direction=unit(sub(points[Math.min(i+1,points.length-1)],points[Math.max(0,i-1)]));
      if(!side) side=unit(cross(Math.abs(direction[2])>.9?[0,1,0]:[0,0,1],direction));
      side=unit(sub(side,mul(direction,dot(side,direction))));
      const up=cross(direction,side);
      return Array.from({length:n},(_,j)=>add(p,add(mul(side,r*Math.cos(TAU*j/n)),mul(up,r*Math.sin(TAU*j/n)))));
    });
    this.rings(rings,mat);
  }
  bent(points,r,mat,bend=r*1.65) {
    const out=[points[0]];
    for(let i=1;i<points.length-1;i++) {
      const p=points[i], l=sub(points[i-1],p), v=sub(points[i+1],p);
      const b=Math.min(bend,Math.hypot(...l)*.47,Math.hypot(...v)*.47);
      const start=add(p,mul(unit(l),b)),end=add(p,mul(unit(v),b));
      for(let j=0;j<=5;j++) {const t=j/5;out.push(mix(mix(start,p,t),mix(p,end,t),t));}
    }
    out.push(points.at(-1)); this.tube(out,r,mat);
  }
  transform(a) {
    return this.tris.map(t=>({...t,p:t.p.map(p=>rotate(p,a)),n:rotate(t.n,a)}));
  }
}
module.exports={Mesh,PI,TAU,add,sub,mul,dot,cross,unit,polar,mix,rotate,shift};
