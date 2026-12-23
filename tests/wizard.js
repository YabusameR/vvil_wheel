const fs=require('fs'),vm=require('vm'),assert=require('assert');const M={};new Function('module',fs.readFileSync('resource/vvil_wheel/html/map.js','utf8'))({exports:M});const W=M.WheelMap;
const st={center:0,left:-1,right:1,gain:1,curve:1,assist:0.2,dead:0.02};assert.equal(W.steer(0,st),0);assert(Math.abs(W.steer(1,st)-1)<1e-9);assert(Math.abs(W.steer(-1,st)+1)<1e-9);
const inv={...st,left:1,right:-1};assert(W.steer(1,inv)<-0.99);assert(W.steer(-0.5,inv)>0);assert.equal(W.pedal(1,{rest:1,full:-1}),0);assert(W.pedal(-1,{rest:1,full:-1})===1);
// run the wizard end to end with a fake wheel (inverted pedals)
const els={};const mk=(id)=>els[id]=els[id]||{style:{},nextElementSibling:{},replaceChildren(...c){this.c=c}};let msg,frame,posts=[];const dev={id:'G29',axes:[0,1,1],buttons:[0,1,2].map(()=>({pressed:false}))};
const ctx={WheelMap:W,navigator:{getGamepads:()=>[null,dev]},document:{getElementById:mk,createElement:()=>({})},addEventListener:(n,f)=>{if(n==='message')msg=f},requestAnimationFrame:f=>{frame=f},performance:{now:()=>1000},setInterval(){},setTimeout(f){f()},WebSocket:class{constructor(u){this.readyState=1;this.bufferedAmount=0;this.sent=[];ctx.sock=this}send(v){this.sent.push(v)}close(){this.onclose()}},GetParentResourceName:()=>'x',fetch:(u,o)=>{posts.push([u.split('/').pop(),JSON.parse(o.body)]);return Promise.resolve()},JSON,Object,Math,Number,Array,console};
vm.createContext(ctx);vm.runInContext(fs.readFileSync('resource/vvil_wheel/html/app.js','utf8'),ctx);
msg({data:{type:'open'}});const n=()=>els.next.onclick();n();n();dev.axes=[-1,1,1];n();n();assert(els.msg.textContent.includes('右への'));dev.axes=[1,1,1];n();dev.axes=[0,-1,1];n();dev.axes=[0,1,-1];n();
const sv=posts.find(p=>p[0]==='save')[1];assert.equal(sv.gas.axis,1);assert.equal(sv.brake.axis,2);assert(sv.enabled);
els.binds.c[0].onclick();frame();dev.buttons[2].pressed=true;frame();dev.buttons[2].pressed=false;n();assert.equal(posts.filter(p=>p[0]==='save').pop()[1].binds.handbrake,2);
dev.axes=[1,-1,1];dev.buttons[2].pressed=true;frame();const i=posts.filter(p=>p[0]==='input').pop()[1];assert(i.steer===1&&i.gas===1&&i.brake===0&&i.buttons.handbrake);
msg({data:{type:'settings',settings:sv}});ctx.sock.onopen();assert(posts.some(p=>p[0]==='link'&&p[1].on));msg({data:{type:'tel',v:'1,0,0,5,0'}});assert.equal(ctx.sock.sent[0],'1,0,0,5,0');msg({data:{type:'settings',settings:{...sv,enabled:false}}});assert.equal(posts.filter(p=>p[0]==='link').pop()[1].on,false);
console.log('wheel test ok');
