// Behavior check for src/blazor/ArggonStores.Web/wwwroot/js/canonical-host.js (#1267 B1),
// run by scripts/tests/apply-migrations.test.sh when node is available: node <this> <script>.
const fs=require('fs');const src=fs.readFileSync(process.argv[2],'utf8');
function run(meta,href){let replaced=null;const u=new URL(href);
 const loc={hostname:u.hostname,host:u.host,pathname:u.pathname,search:u.search,hash:u.hash,replace:x=>replaced=x};
 const document={querySelector:()=>meta?{getAttribute:k=>meta[k]}:null};
 new Function('window','document','URL',src)({location:loc},document,URL);return replaced;}
const M={content:'https://arggonstores.com','data-redirect-from':'lively-rock-0b3899b0f.7.azurestaticapps.net'};
const cases=[
 [M,'https://lively-rock-0b3899b0f.7.azurestaticapps.net/s/kiosco?orderId=1&x=2#top','https://arggonstores.com/s/kiosco?orderId=1&x=2#top'],
 [M,'https://LIVELY-ROCK-0b3899b0f.7.azurestaticapps.net/','https://arggonstores.com/'],
 [M,'https://lively-rock-0b3899b0f-12.7.azurestaticapps.net/a',null],
 [M,'https://lively-rock-0b3899b0f-preview.brazilsouth.7.azurestaticapps.net/a',null],
 [M,'http://localhost:5000/a',null],[M,'https://arggonstores.com/a',null],
 [{content:'','data-redirect-from':''},'https://lively-rock-0b3899b0f.7.azurestaticapps.net/',null],
 [null,'https://lively-rock-0b3899b0f.7.azurestaticapps.net/',null],
 [{content:'http://arggonstores.com','data-redirect-from':M['data-redirect-from']},'https://lively-rock-0b3899b0f.7.azurestaticapps.net/',null],
 [{content:'not a url','data-redirect-from':M['data-redirect-from']},'https://lively-rock-0b3899b0f.7.azurestaticapps.net/',null]];
let f=0;for(const [m,h,want] of cases){const got=run(m,h);if(got!==want){f++;console.log('FAIL',h,got,want)}}
console.log(cases.length-f,'passed',f,'failed');
process.exitCode = f ? 1 : 0;
