// From the project root: node ArtSource/export.cjs
const path=require('node:path'),{spawnSync}=require('node:child_process');
const {Mesh,PI}=require('./geometry.cjs');
const {render,v}=require('./illustrate.cjs');
const {tower,towerMaterials}=require('./generator.cjs');
const {radiators}=require('./radiators.cjs');
const {junctions,junctionModel}=require('./pipe-junctions.cjs');
const root=path.join(__dirname,'..','Textures','Things','Building','LastAutumn');
const stages=['Site','Frame','Boiler','Core','Complete'];
const dirs=[['south',0],['east',PI/2],['north',PI],['west',-PI/2]];
const selected=new Set(process.argv.slice(2));
const wants=key=>!selected.size||selected.has(key);
if(wants('tower'))for(const [index,name] of stages.entries()){
  render(tower(index).tris,path.join(root,'EnergyTower','EnergyTower_'+name+'.png'),
    {width:1024,height:1536,cy:1152,ss:2,outer:.032,inner:.010,materials:towerMaterials,inkColor:[24,28,29]});
}
if(wants('radiators'))for(const spec of radiators){
  const model=spec.model();
  for(const [direction,angle] of dirs){
    const size=(direction==='east'||direction==='west')?[...spec.size].reverse():spec.size;
    const [width,height]=size.map(i=>i*128);
    const scale=spec.size[0]===spec.size[1]?(width===128?.85:.94):1;
    const tris=model.transform(angle+spec.base);
    for(const t of tris)t.p=t.p.map(p=>p.map(v=>v*scale));
    render(tris,path.join(root,'Radiators',spec.name,spec.name+'_'+direction+'.png'),
      {width,height,cy:height/2+18,ss:4,outer:.019,inner:.0075});
  }
}
function pipeModel(){
  const m=new Mesh(),axis=[1,0,0];
  m.box([-.135,0,.004],.104,.406,.053,'charcoal',{b:.010,corner:.027});
  const lines=[{y:.074,z:.110,r:.093,body:'ironLight',sleeve:'enamelDark',x:-.135},
    {y:-.107,z:.089,r:.057,body:'copper',sleeve:'brassDark',x:.176}];
  for(const {y,z,r,body,sleeve,x} of lines){
    m.rod([-.98,y,z],[.98,y,z],r,body,32);
    const rr=r*1.25;
    m.turn([x,y,z],[[r*.97,-.117],[rr,-.095],[rr,.085],[r*1.09,.111],[r*.98,.111]],sleeve,{axis,n:28});
    for(const xx of [-.096,.076])m.drum([x+xx,y,z],rr*1.065,.030,'ironDark',.006,24,axis);
  }
  m.drum([-.135,-.162,.055],.031,.026,'brassDark',.003,6);
  return m;
}
function exportPipes(prefix, materials, straights){
  const directory = path.join(root, 'Pipes');
  const options = {width:128, height:128, cy:64+.105*v*128, ss:4, outer:.016, inner:.007, materials};
  if(straights){
    const model = pipeModel();
    for(const [name, angle] of [['Horizontal', 0], ['Vertical', PI/2]]){
      const file = path.join(directory, `${prefix}_${name}.png`);
      render(model.transform(angle), file, options);
      // Equalise the opposing edge texels after downsampling for seamless repetition.
      const code="from PIL import Image; import sys; p=sys.argv[1]; im=Image.open(p).convert('RGBA'); h=sys.argv[2]=='Horizontal'; w,d=im.size; im.paste(im.crop((0,0,1,d) if h else (0,0,w,1)),(w-1,0) if h else (0,d-1)); im.save(p,compress_level=8)";
      const result=spawnSync(process.env.PYTHON||'python',['-c',code,file,name]);
      if(result.status!==0)throw Error(String(result.stderr || result.error));
    }
  }
  for(const sides of junctions){
    const file = path.join(directory, `${prefix}_Junction${sides}.png`);
    render(junctionModel(sides).tris, file, options);
  }
  const result = spawnSync(process.env.PYTHON || 'python',
    [path.join(__dirname, 'tile_pipe_edges.py'), directory, prefix, ...junctions]);
  if(result.status!==0)throw Error(String(result.stderr || result.error));
}

if(wants('pipes') || wants('junctions')){
  exportPipes('HeatingPipe', undefined, wants('pipes'));
}
if(wants('pipes')){
  const underground=path.join(root,'Pipes','HeatingPipe_Underground.png');
  const blank="from PIL import Image; import sys; Image.new('RGBA', (128, 128)).save(sys.argv[1], compress_level=9)";
  const result=spawnSync(process.env.PYTHON||'python',['-c',blank,underground]);
  if(result.status!==0)throw Error(String(result.stderr));
}
if(wants('snow-melt-pipes')){
  // Painted fittings identify the variant while the steel and copper match at the ports.
  exportPipes('SnowMeltHeatingPipe', {enamelDark:'#b7533d', brassDark:'#c8ac75'}, true);
}
