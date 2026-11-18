const {Mesh,PI,TAU,add}=require('./geometry.cjs');
const {wheel,gauge,flange}=require('./fittings.cjs');
const X=[1,0,0],Z=[0,0,1];
function shoe(m,x,y,z,d){
  m.box([x,y,z],.115,d+.08,.047,'charcoal',{b:.012,corner:.035});
  for(const s of [-1,1]){
    m.beam([x,y+s*(d/2+.008),z+.035],[x,y+s*(d/2-.047),z+.14],.073,.075,'enamelDark');
  }
}
// Each radiator section is a hollow iron casting with a bevel around its opening.
function casting(m,x,y,z,w,d,h,mat) {
  const pts=(u,dy,dz,mid,power)=>Array.from({length:32},(_,i)=>{
    const a=TAU*i/32,c=Math.cos(a),s=Math.sin(a);
    return [x+u,y+dy*Math.sign(c)*Math.abs(c)**power,z+mid+dz*Math.sign(s)*Math.abs(s)**power];
  });
  const hh=h/2,dd=d/2,lip=Math.min(.022,w*.23),ix=d*.155,iz=h*.30;
  const rings=[
    pts(-w/2,ix+.008,iz+.009,hh,.68),pts(-w/2,dd-lip,hh-lip,hh,.58),
    pts(-w/2+lip,dd,hh,hh,.58),pts(w/2-lip,dd,hh,hh,.58),
    pts(w/2,dd-lip,hh-lip,hh,.58),pts(w/2,ix+.008,iz+.009,hh,.68),
    pts(w/2-lip,ix,iz,hh,.68),pts(-w/2+lip,ix,iz,hh,.68),pts(-w/2,ix+.008,iz+.009,hh,.68)
  ];
  m.rings(rings,mat,{caps:false});
}
function bank(m,cx,cy,width,count,d,h,mat,foot=true){
  const pitch=width/count,w=pitch*.72,bot=.086;
  for(const z of [bot+h*.24,bot+h*.75]){
    m.rod([cx-width/2-.024,cy,z],[cx+width/2+.023,cy,z],d*.125,'enamelDark',16);
  }
  for(let i=0;i<count;i++){
    const x=cx+(i-(count-1)/2)*pitch;
    casting(m,x,cy,bot,w,d,h,mat);
    if(foot&&(i===0||i===count-1))shoe(m,x,cy,.012,d*.85);
  }
  for(const side of [-1,1]){
    const u=cx+side*(width/2+.015);
    for(const z of [bot+h*.24,bot+h*.75])m.drum([u,cy,z],.053,.027,'brassDark',.004,6,[side,0,0]);
  }
}
function inlet(m,x,y,z,r=.09){
  m.rod([x,y,.035],[x,y,z+.015],.031,'copper',12);
  m.drum([x,y,.015],.065,.035,'ironDark',.006,12);
  m.drum([x,y,z-.095],.054,.077,'brass',.007,8);
  m.drum([x,y,z-.014],.024,.055,'brassDark',.004,8);
  wheel(m,[x,y,z+.045],r,[0,-.34,.94]);
}
function castRadiator(long){
  const m=new Mesh(),width=long?1.48:.64,cx=long?-.07:-.05,h=long?.435:.415,d=long?.37:.39;
  bank(m,cx,0,width,long?8:4,d,h,long?'enamel':'sage');
  const end=cx+width/2,valve=end+.095,z=.086+h*.84;
  m.bent([[end,0,z],[valve,0,z],[valve,-.125,z]],.036,'brass',.045);
  inlet(m,valve,-.125,z+.015,long?.083:.078);
  const left=cx-width/2;
  m.bent([[left,0,.175],[left-.069,0,.175],[left-.069,.12,.175],[left-.069,.12,.045]],.031,'copperDark',.044);
  m.drum([left-.069,.12,.015],.054,.034,'ironDark',.005,12);
  if(long){
    m.bent([[left+.07,.08,.15],[left+.07,.263,.15],[end-.10,.263,.15],[end-.10,.07,.15]],.034,'copper',.057);
    for(const x of [cx-.43,cx+.43])flange(m,[x,.263,.15],X,.045,'brass');
  }
  return m;
}
function doubleRadiator(){
  const m=new Mesh();
  for(const x of [-.51,.49]) {
    m.box([x,0,.012],.18,1.51,.063,'ironDark',{b:.018,corner:.035});
    m.box([x,0,.069],.09,1.40,.055,'iron',{b:.01});
  }
  for(const y of [-.41,.40])bank(m,-.1,y,1.30,6,.48,.60,'enamel',false);
  for(const x of [-.67,.475])for(const y of [-.41,.40]){
    m.box([x,y,.03],.15,.45,.09,'charcoal',{b:.015});
  }
  // Exposed common return, with an inspection body and dial in the service gap.
  const right=.73;
  for(const z of [.205,.585]){
    m.bent([[.53,-.41,z],[right,-.41,z],[right,.40,z],[.53,.40,z]],.058,z>.4?'copper':'copperDark',.11);
    for(const y of [-.27,.25])flange(m,[right,y,z],[0,1,0],.079,'brassDark');
  }
  m.drum([right,0,.15],.13,.47,'enamelDark',.022,20);
  m.drum([right,0,.58],.152,.06,'brassDark',.013,24);
  m.drum([right,0,.632],.116,.056,'enamel',.015,24);
  m.rod([right,-.04,.655],[right,-.08,.75],.035,'brass',10);
  gauge(m,[right,-.08,.765],.111,[0,-.72,.69]);
  m.bent([[-.75,.40,.61],[-.84,.40,.61],[-.84,.15,.61]],.041,'brass',.065);
  inlet(m,-.84,.15,.62,.097);
  m.bent([[-.75,-.41,.20],[-.85,-.41,.20],[-.85,-.54,.20],[-.85,-.54,.046]],.039,'copperDark',.042);
  return m;
}
function wallRadiator(long){
  const m=new Mesh(),w=long?1.48:.645,end=w/2,y=.07,z=.14,h=long?.379:.35;
  // Saddle brackets stand off the wall. Their soles give the rear a separate silhouette.
  for(const x of [-w*.31,w*.31]){
    m.box([x,.348,.105],.122,.051,.411,'ironDark',{b:.012,corner:.013});
    for(const zz of [.159,.441]){
      m.box([x,.269,zz],.089,.153,.052,'iron',{b:.009});
      m.drum([x,.378,zz+.016],.022,.012,'brassDark',.002,6,[0,1,0]);
    }
  }
  m.box([0,y+.046,z],w,.17,h,'creamDark',{b:.026,corner:.037});
  // Pressed steel face. A broad centre and a pair of bevels form each fluting.
  const count=long?8:4,pitch=(w-.066)/count;
  for(let i=0;i<count;i++){
    const x=-w/2+.033+(i+.5)*pitch;
    const contour=(wid,dep,zz,base=.007)=>[
      [x-wid*.5,base+.034,zz],[x-wid*.50,base,zz],
      [x-wid*.32,base-dep,zz],[x+wid*.24,base-dep,zz],
      [x+wid*.5,base,zz],[x+wid*.5,base+.034,zz]
    ];
    m.rings([contour(pitch*.74,.007,z+.017),contour(pitch*.93,.047,z+.055),
      contour(pitch*.93,.047,z+h-.06),contour(pitch*.72,.008,z+h-.023)],'cream');
  }
  m.box([0,.076,z+h-.019],w+.018,.213,.040,'cream',{b:.010,corner:.026});
  m.box([0,.083,z+.006],w+.012,.197,.035,'cream',{b:.008,corner:.023});
  for(let i=0;i<count;i++){
    const x=-w/2+.033+(i+.5)*pitch;
    m.box([x,.092,z+h+.0202],pitch*.61,.053,.005,'charcoal',{b:.001,corner:.014});
  }
  // Back circulation rail and two return elbows distinguish the service face.
  m.bent([[-end+.056,.179,z+.09],[-end+.056,.257,z+.09],[end-.056,.257,z+.09],[end-.056,.176,z+.09]],.026,'copperDark',.036);
  for(const side of [-1,1]){
    const x=side*(end+.070),zz=side>0?z+h-.053:z+.071;
    m.bent([[side*(end-.015),.103,zz],[x,.103,zz],[x,.295,zz]],.031,side>0?'brass':'copperDark',.043);
    flange(m,[x,.311,zz],[0,1,0],.049,'ironDark');
    if(side>0){
      m.rod([x,.103,zz],[x,.103,zz+.062],.019,'brassDark',8);
      wheel(m,[x,.103,zz+.069],long?.079:.069,[0,-.28,.96],'redDark');
    }
  }
  return m;
}
const radiators=[
  {name:'CastRadiator1x1',model:()=>castRadiator(false),size:[1,1],base:0},
  {name:'CastRadiator1x2',model:()=>castRadiator(true),size:[1,2],base:-PI/2},
  {name:'ManifoldRadiator2x2',model:doubleRadiator,size:[2,2],base:0},
  {name:'WallRadiator1x1',model:()=>wallRadiator(false),size:[1,1],base:0},
  {name:'WallRadiator1x2',model:()=>wallRadiator(true),size:[1,2],base:-PI/2}
];
module.exports={radiators};
