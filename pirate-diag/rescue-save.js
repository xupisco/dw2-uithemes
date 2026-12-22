// Copies a save without the fleet templates left behind by pirate factions that no longer exist.
// Usage: node rescue-save.js <save.DWGame> <new save.DWGame> 15000 gravar   (without "gravar" it only reports; the source is never changed)
const fs=require("fs");const [src,dst,KEEP]=[process.argv[2],process.argv[3],+process.argv[4]];const b=fs.readFileSync(src);
const names=["Frota de Ataque - Escoltas","Frota de Ataque","Força de Incursão - Escoltas","Força de Incursão","Frota de Defesa - Escoltas","Frota de Defesa","Frota de Invasão","Frota Pirata","Piratas Incursores","Attack Fleet - Escorts","Attack Fleet","Raiding Force - Escorts","Raiding Force","Defense Fleet - Escorts","Defense Fleet","Invasion Fleet","Pirate Fleet","Pirate Raiders"];
const h=[];for(const n of names){const t=Buffer.from(n,"utf16le"),k=Buffer.concat([Buffer.from([t.length]),t]);let p=-1;while((p=b.indexOf(k,p+1))>=0)h.push([p-4,n,b.readUInt16LE(p-4),b.readUInt16LE(p-2),k.length]);}
h.sort((x,y)=>x[0]-y[0]);
const head=h[0][0]-9,count=b.readInt32LE(head),next=b.readInt32LE(head+4);
const die=m=>{console.log("PAROU:",m);process.exit(1)};
if(count!==h.length)die(`cabeçalho ${count} != registros ${h.length}`);
if(next!==h.at(-1)[2]+1)die(`próximo id ${next} != ${h.at(-1)[2]+1}`);
// a record ends where the next begins: every record of one name must have one size
const size={};for(let i=0;i+1<h.length;i++){const s=h[i+1][0]-h[i][0];(size[h[i][1]]??=new Map()).set(s,(size[h[i][1]].get(s)||0)+1);}
const cut=h.findIndex((x,i)=>i>300&&x[2]>=KEEP&&(x[1]==="Frota Pirata"||x[1]==="Pirate Fleet"));
const gone=h.slice(cut);const kinds=new Set(gone.map(x=>x[1]));if(![...kinds].every(n=>/Defesa|Invasão|Pirat|Defense|Invasion/.test(n)))die("há outros tipos no trecho: "+[...kinds]);
if(gone.some(x=>x[2]<h[cut][2]))die("ids fora de ordem");
const last=h.at(-1),ls=size[last[1]];if(ls.size!==1)die("tamanho do último é incerto "+JSON.stringify([...ls]));
const end=last[0]+[...ls.keys()][0];
const out=Buffer.concat([b.subarray(0,h[cut][0]),b.subarray(end)]);out.writeInt32LE(cut,head);out.writeInt32LE(h[cut][2],head+4);
if(fs.existsSync(dst))die("destino já existe");
console.log("tinha",count,"próximo id",next,"| fica",cut,"próximo id",h[cut][2],"| tamanho",b.length,"->",out.length,"| depois do trecho:",out.subarray(h[cut][0],h[cut][0]+24).toString("hex"));
if(process.argv[5]==="gravar"){fs.writeFileSync(dst,out);console.log("gravado",dst);}
