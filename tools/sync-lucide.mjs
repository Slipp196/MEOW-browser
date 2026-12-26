// Run with lucide-static@0.468.0 and @resvg/resvg-js@2.6.2 installed.
// Optional argument points to the directory containing those node_modules.
import { createRequire } from 'node:module';
import { mkdirSync, readFileSync, writeFileSync, copyFileSync } from 'node:fs';
import { resolve, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root=resolve(fileURLToPath(new URL('..',import.meta.url)));
const modules=resolve(process.argv[2] || join(root,'node_modules'));
const require=createRequire(join(modules,'_loader.cjs'));
const { Resvg }=require('@resvg/resvg-js');
const source=join(modules,'lucide-static');
const dest=join(root,'assets','icons','lucide');
const names=['chevron-left','chevron-right','refresh-cw','x','minus','square',
  'copy','plus','folder','puzzle','ellipsis','search','clock','sun','moon',
  'panels-top-left','layout-grid','bookmark','history','download','square-play',
  'code','settings','star','globe','pin','volume-2','volume-x'];
mkdirSync(join(dest,'svg'),{recursive:true});
mkdirSync(join(dest,'png'),{recursive:true});
copyFileSync(join(source,'LICENSE'),join(dest,'LICENSE'));
for(const name of names) {
  const svg=readFileSync(join(source,'icons',name+'.svg'),'utf8');
  writeFileSync(join(dest,'svg',name+'.svg'),svg);
  const render=(value,output)=>writeFileSync(join(dest,'png',output+'.png'),
    new Resvg(value.replaceAll('currentColor','#000000'),{fitTo:{mode:'width',value:96}}).render().asPng());
  render(svg,name);
  if(name==='star') render(svg.replace('fill="none"','fill="currentColor"'),'star-filled');
}
