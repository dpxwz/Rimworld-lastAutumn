/* Run node ArtSource/kingdom-howitzer.cjs from the repository root.
   The axle is across X, the gun points north. All four views share a 2x2 carriage. */
const path = require('node:path');
const {Mesh, PI, TAU, add, mul, unit, mix} = require('./geometry.cjs');
const {render} = require('./illustrate.cjs');
const m = new Mesh();
const axle = [1,0,0];
const paint = {
  enamel:'#809081', enamelDark:'#596b61', sage:'#a6b1a0', black:'#252729',
  charcoal:'#37393b', brass:'#d1a559', red:'#ad4430', cream:'#eee1bd'
};

function wheel(s) {
  const c = [s*.81,.13,.435], axis = [s,0,0];
  const hub = (x,r,d,mat,n=32) => m.drum(add(c,mul(axis,x)),r,d,mat,.01,n,axis);
  m.turn(c,[[.26,-.13],[.37,-.13],[.422,-.085],[.422,.085],[.37,.13],[.26,.13]],
    'black',{axis,n:48});
  for(let j=0;j<24;j++){
    const a = TAU*j/24;
    const p = (r,x=0) => add(c,[x,r*Math.cos(a),r*Math.sin(a)]);
    m.beam(p(.425,-.097),p(.425,.097),.072,.072,'charcoal');
    if (j%3===0) m.drum(p(.158,s*.152),.024,.028,'edge',.004,6,axis);
  }
  hub(-.13,.28,.24,'enamelDark');
  hub(.106,.25,.046,'enamel');
  hub(.145,.107,.064,'gunmetal',8);
  hub(.202,.065,.021,'brassDark',6);
  m.turn(c,[[.243,.13],[.253,.166],[.277,.166],[.289,.125]],'sage',{axis});
}

function trail(s) {
  const start = [s*.28,.06,.38], end = [s*.83,-1.12,.104];
  const a = s*.43;
  m.beam(start,end,.176,.169,'enamelDark');
  m.beam(add(start,[0,0,.084]),add(end,[0,0,.084]),.19,.033,'enamel');
  for(const u of [.22,.79]) m.beam(mix(start,end,u),mix(start,end,u+.065),.219,.237,'gunmetal');
  m.box(end,.39,.174,.122,'ironDark',{a});
  m.box([end[0],end[1],.021],.415,.145,.092,'edge',{a});
  m.drum(add(end,[0,0,.112]),.059,.038,'brassDark',.006,6);
  const grip = mix(start,end,.53);
  m.bent([add(grip,[s*.06,.096,0]),add(grip,[s*.175,.05,0]),
          add(grip,[s*.245,-.13,-.034]),add(grip,[s*.135,-.18,-.034])],.023,'silver');
  m.drum([s*.305,.02,.411],.126,.116,'gunmetal');
  m.drum([s*.305,.02,.518],.064,.052,'silver',.008,6);
}

// Swept armour wings, with a narrow opening for the recoil cradle.
function shield(s) {
  function slab(x0,x1,z0,z1,y,thickness,mat,clip=0) {
    const edge = (x,z) => [s*x,y-.29*(x-.22)-.26*(z-.57),z];
    const face = [edge(x0,z0),edge(x1,z0),edge(x1,z1-clip),edge(x1-clip,z1),edge(x0,z1)];
    if(!clip) face.splice(3,1);
    if(s<0) face.reverse();
    m.rings([face.map(p=>add(p,[0,thickness,0])),face],mat);
  }
  slab(.195,.887,.565,1.31,.57,.064,'enamel',.145);
  slab(.202,.738,1.263,1.313,.556,.098,'sage');
  slab(.211,.273,.59,1.258,.545,.116,'enamelDark');
  slab(.32,.84,.695,.75,.546,.11,'ironDark');
  slab(.54,.69,.763,1.256,.563,.08,'red');
  slab(.54,.69,1.088,1.147,.556,.094,'cream');
  for(const x of [.32,.781]) for(const z of [.821,1.153]){
    const y = .57-.29*(x-.22)-.26*(z-.57);
    m.rod([s*x,y-.027,z],[s*x,y+.093,z],.023,'silver',8);
  }
  m.rod([s*.42,-.074,.498],[s*.467,.348,1.145],.036,'gunmetal');
}

m.rod([-.82,.13,.435],[.82,.13,.435],.113,'ironDark');
m.box([0,.12,.267],1.18,.44,.224,'enamelDark');
m.drum([0,.084,.464],.443,.125,'gunmetal');
m.drum([0,.084,.579],.404,.066,'enamel');
for(const s of [-1,1]){
  trail(s);
  wheel(s);
  shield(s);
  m.plate(s*.249,.098,[[-.294,.591],[.34,.591],[.235,.951],[.036,1.024],[-.094,.963]],'enamel');
  m.drum([s*.292,.057,.899],.112,.065,'gunmetal',.009,12,[s,0,0]);
  m.drum([s*.353,.057,.899],.063,.035,'brassDark',.008,6,[s,0,0]);
}

// A recessed bore, two-band muzzle brake and a shorter recuperator below the tube.
const axis = unit([0,1,.244]), pivot = [0,.068,.948];
const at = d => add(pivot,mul(axis,d));
m.turn(pivot,[[.169,-.44],[.169,.412],[.148,.48],[.119,1.414],[.116,1.76]],
       'blueSteel',{axis,caps:true});
for (const [d,r,len,mat] of [[-.36,.187,.104,'ironDark'],[.294,.188,.084,'enamelDark'],
    [.383,.17,.056,'silver'],[1.219,.132,.069,'cream'],[1.349,.134,.072,'cream'],
    [1.446,.15,.068,'gunmetal'],[1.52,.165,.089,'ironDark'],[1.647,.165,.067,'ironDark']])
  m.drum(at(d),r,len,mat,.009,32,axis);
m.turn(pivot,[[.135,1.71],[.166,1.72],[.166,1.788],[.151,1.815],[.105,1.815],[.104,1.763]],
  'gunmetal',{axis,bands:['ironDark','gunmetal','edge','ironLight','black']});
m.drum(at(1.754),.107,.012,'black',.001,32,axis);
m.rod(add(at(-.34),[0,0,-.214]),add(at(.868),[0,0,-.214]),.103,'enamelDark');
m.drum(add(at(.794),[0,0,-.214]),.119,.084,'ironLight',.009,24,axis);
m.box([0,-.444,.682],.402,.346,.33,'gunmetal',{corner:.056,b:.034});
m.box([0,-.622,.744],.277,.073,.203,'silver');
m.box([0,-.435,1.004],.23,.193,.044,'ironLight');
m.bent([[.168,-.54,.873],[.263,-.665,.907],[.263,-.683,1.044]],.028,'brass');

// Traverse wheel on the left, sight and leather tool case on opposite sides.
const hand = [-.449,-.328,.82];
m.rod([-.212,-.328,.82],hand,.039,'ironDark');
m.turn(hand,[[.129,-.019],[.168,-.019],[.168,.019],[.129,.019],[.129,-.019]],'brass',{axis:axle});
for(let i=0;i<3;i++) m.rod(hand,add(hand,[0,.14*Math.cos(i*TAU/3),.14*Math.sin(i*TAU/3)]),.017,'brassDark');
m.rod([-.386,-.086,.73],[-.386,-.086,1.188],.045,'ironDark');
m.rod([-.386,-.21,1.184],[-.386,.172,1.184],.07,'gunmetal');
m.rod([-.386,-.215,1.184],[-.386,-.14,1.184],.087,'brass');
m.box([.48,-.338,.585],.251,.419,.193,'woodDark',{a:.23});
m.box([.48,-.338,.77],.267,.431,.063,'wood',{a:.23});
for(const y of [-.12,.12]) m.box([.48-y*.23,-.338+y,.599],.28,.049,.244,'umber',{a:.23});

const dir = path.join(__dirname,'..','Textures','Things','Building','LastAutumn','KingdomHowitzer');
for(const [name,angle] of [['north',0],['east',-PI/2],['south',PI],['west',PI/2]]) {
  render(m.transform(angle),path.join(dir,'KingdomHowitzer_'+name+'.png'),{
    width:512,height:512,cy:309,ss:3,outer:.028,inner:.011,materials:paint,inkColor:[21,24,26]});
}
