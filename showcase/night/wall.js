function landscape(day){
 const c=document.querySelector('#sky'),g=c.getContext('2d',{willReadFrequently:true});
 c.width=2400;c.height=1350;g.scale(1.25,1.25);
 let seed=873791;const rnd=()=>((seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296);
 function rect(x,y,w,h,k){g.fillStyle=k;g.fillRect(x,y,w,h)}
 function circle(x,y,r,k){g.fillStyle=k;g.beginPath();g.arc(x,y,r,0,Math.PI*2);g.fill()}
 function glow(x,y,r,k){let a=g.createRadialGradient(x,y,0,x,y,r);a.addColorStop(0,k);a.addColorStop(1,k.slice(0,7)+'00');circle(x,y,r,a)}
 function fade(y,end,...list){let a=g.createLinearGradient(0,y,0,end);list.forEach((v,i)=>a.addColorStop(i/(list.length-1),v));return a}
 function polygon(p,k){g.fillStyle=k;g.beginPath();for(let i=0;i<p.length;i+=2)g.lineTo(p[i],p[i+1]);g.closePath();g.fill()}
 rect(0,0,1920,1080,day?fade(0,730,'#3f78a3','#96c7ce','#ffbd97','#ffe8a6'):fade(0,780,'#08172d','#192c52','#315375','#40818a','#c69693'));
 if(!day){
   g.save();g.globalCompositeOperation='screen';
   for(let i=0;i<750;i++){
    let x=260+i*2.35,y=310+80*Math.sin(i/116)+21*Math.sin(i/52);
    g.strokeStyle=fade(y-340,y+30,'#4084ef00','#4377ed0b','#44e0bf17','#2fffce00');g.lineWidth=7+rnd()*5;
    g.beginPath();g.moveTo(x+95,y-300-rnd()*56);g.lineTo(x,y);g.stroke()
   }
   for(let i=0;i<440;i++){let x=rnd()*1920,y=rnd()*532,r=rnd();circle(x,y,r*1.6,'#fff9e0'+(70+Math.floor(152*r)).toString(16));if(r>.964){glow(x,y,12,'#ffc98277');polygon([x,y-8,x+1,y-1,x+6,y,x+1,y+1,x,y+8,x-1,y+1,x-6,y,x-1,y-1],'#ffedcd')}}
   g.restore();
 }else for(let i=0;i<90;i++){let x=rnd()*2200,y=215+rnd()*310;polygon([x,y,x+120+rnd()*350,y-8,x+30,y+1,x-200,y+5],'#ffebc728')}
 const sx=day?1300:1495,sy=day?422:200;
 glow(sx,sy,day?460:295,day?'#ffd27dec':'#f6dfbd63');glow(sx,sy,105,'#ffeeaccf');circle(sx,sy,day?76:49,'#fff6d8');
 if(!day)for(let i=0;i<20;i++){let a=rnd()*6.28,r=10+rnd()*30;circle(sx+Math.cos(a)*r,sy+Math.sin(a)*r,rnd()*6,'#e1ccac53')}
 const rock=(x,y,w,h)=>{
   const p=[x-w,y+h,x-w*.44,y+h*.38,x-w*.33,y+h*.32,x-w*.17,y+h*.1,x,y,x+w*.17,y+.07*h,x+w*.54,y+.54*h,x+w*.66,y+.59*h,x+w,y+h];
   polygon(p,day?'#7594af':'#2e4c69');
   polygon([x,y,x-w*.12,y+h*.29,x-w*.055,y+h*.24,x-w*.23,y+h*.67,x+w*.03,y+h*.47,x+w*.43,y+h,x+w,y+h,...p.slice(10).reverse().reduce((s,v,i,a)=>i%2?s.concat([v,a[i-1]]):s,[])],day?'#516c8a':'#253c59');
   polygon([...p.slice(2,16),x+w*.49,y+h*.48,x+w*.22,y+h*.26,x+w*.31,y+h*.42,x+w*.06,y+h*.17,x-w*.065,y+h*.25,x-w*.02,y+h*.115,x-w*.22,y+h*.28,x-w*.16,y+h*.17],day?'#ffe5cf':'#92b9ca');
   polygon([x-w*.44,y+h*.38,x-w*.33,y+h*.32,x-w*.19,y+h*.14,x-w*.42,y+h*.48,x-w*.35,y+h*.36],day?'#f8cbac':'#739ab9')
 };
 for(let i=0;i<10;i++){let y=390+rnd()*135;rock(-60+i*230,y,360+rnd()*150,835-y)}
 function pine(x,y,h,k,snow){
   let w=h*(.12+rnd()*.095);
   rect(x-w*.06,y-h*.4,w*.12,h*.43,k);
   for(let j=0;j<7;j++){
    let v=y-h+j*h*.109,b=w*(.24+j*.12),l=b*(.87+rnd()*.26),r=b*(.9+rnd()*.24);
    let z=v+h*(.16+j*.009);
    polygon([x,v,x+l*.4,(v+z)/2,x+r,z,x+b*.38,z-h*.015,x+b*.52,z+.033*h,x,z-h*.01,x-b*.73,z+h*.013,x-b*.49,z-h*.01,x-l,z],k);
    if(snow)polygon([x,v,x-l,z,x-l*.36,z-h*.038,x-l*.5,z-h*.012,x+l*.06,z-h*.057,x+r*.43,z-h*.047,x+l*.19,z-h*.071,x+r,z,x+r*.24,v+.058*h],snow)
   }
 }
 function hill(f,k,n,min,span,trees,snow){
   let shape=[-60,1200];
   for(let x=-60;x<=2000;x+=6)shape.push(x,f(x));
   polygon([...shape,1990,1200],k);
   for(let j=0;j<n;j++){let x=rnd()*1980-30;pine(x,f(x)+5,min+span*rnd(),trees,snow)}
 }
 hill(x=>651+Math.sin(x*.006+1)*45+Math.sin(x*.013)*18,day?'#577e98':'#193a54',560,10,66,day?'#486f8b':'#1c3c53');
 hill(x=>735+Math.sin(x*.006)*57+Math.cos(x*.012)*21,day?'#aed3dc':'#59849f',360,18,95,day?'#315875':'#123047',day?'#79a0ba':'#27536a');
 function cottage(x,y,s) {
   g.save();g.translate(x,y);g.scale(s,s);
   rect(-44,-54,108,53,'#552f36');rect(-2,-90,10,42,'#58343a');
   polygon([-52,-53,-18,-89,24,-54,24,1,-52,1],'#874937');
   polygon([-20,-91,42,-91,79,-51,14,-51],'#352e41');
   polygon([-62,-50,-21,-96,42,-96,81,-56,70,-58,43,-83,-20,-83,-54,-43],day?'#fff5da':'#cedbe4');
   for(let k of [-40,-9,32,49]){rect(k,-37,k>30?9:15,20,'#ffc15a');rect(k,-29,15,2,'#763f35');rect(k+6,-37,2,20,'#763f35');glow(k,-28,28,'#ff912a86')}
   for(let i=0;i<8;i++){circle(-54+9*i,-51-i*9,1.8,'#ffdf84');circle(11+9*i,-46,1.8,'#ffdf84')}
   g.restore();glow(x,y,s*100,'#ffbe6047')
 }
 for(let i=0;i<14;i++){let x=860+rnd()*645;cottage(x,782+rnd()*51,.25+rnd()*.35)}
 let level=x=>844+Math.sin(x*.005)*34+Math.sin(x*.011)*22;
 hill(level,day?'#a1bacd':'#3e5e7e',83,42,128,day?'#26425c':'#10283e',day?'#638ba2':'#28536c');
 cottage(1140,level(1140)+14,1.05);cottage(1032,level(1032)+18,.7);
 polygon([0,947,260,850,675,917,1320,832,1600,898,1920,822,1920,1080,0,1080],day?'#f6dac4':'#80a2b9');
 for(let i=0;i<55;i++){let x=rnd()*1920,y=919+rnd()*70;polygon([x,y,x+130,y-3,x+30,y+1,x-83,y+5],day?'#ffeed474':'#bbdcde52')}
 for(const side of [-1,1]) for(let i=0;i<20;i++){
    let r=rnd()*325,x=side===1?1920-r:r*.82;
    pine(x,946+rnd()*145,630-1.6*r+rnd()*190,day?'#183347':'#091d33',day?'#67879b':'#21425b')
 }
 hill(x=>1010+Math.sin(x*.004+2)*45,day?'#93a9c2':'#375776',0,0,0,'');
 let vign=g.createRadialGradient(995,599,180,995,599,1140);vign.addColorStop(0,'#00000000');vign.addColorStop(1,'#02132466');rect(0,0,1920,1080,vign);
 let p=g.getImageData(0,0,c.width,c.height);for(let i=0;i<p.data.length;i+=4){let noise=(rnd()-.5)*8;for(let j=0;j<3;j++)p.data[i+j]+=noise}g.putImageData(p,0,0);
}
