// Behavior check for src/blazor/ArggonStores.Web/wwwroot/js/canonical-host.js (#1267 B1 + Security ruling),
// run by scripts/tests/apply-migrations.test.sh when node is available: node <this> <script>.
const fs = require('fs');
const src = fs.readFileSync(process.argv[2], 'utf8');
function run(meta, href) {
  let replaced = null;
  const u = new URL(href);
  const loc = { hostname: u.hostname, host: u.host, pathname: u.pathname, search: u.search, hash: u.hash, replace: x => replaced = x };
  const document = { querySelector: () => meta ? { getAttribute: k => meta[k] } : null };
  new Function('window', 'document', 'URL', src)({ location: loc }, document, URL);
  return replaced;
}
const ON = { content: 'on' };
const SWA = 'https://lively-rock-0b3899b0f.7.azurestaticapps.net';
const cases = [
  [ON, SWA + '/s/kiosco?orderId=1&x=2#top', 'https://arggonstores.com/s/kiosco?orderId=1&x=2#top'],
  [ON, 'https://LIVELY-ROCK-0b3899b0f.7.azurestaticapps.net/', 'https://arggonstores.com/'],
  // The meta is only a switch: a URL in it is ignored, the target stays hard-coded.
  [{ content: 'https://evil.example' }, SWA + '/a', 'https://arggonstores.com/a'],
  [ON, 'https://lively-rock-0b3899b0f-12.7.azurestaticapps.net/a', null],
  [ON, 'https://lively-rock-0b3899b0f-preview.brazilsouth.7.azurestaticapps.net/a', null],
  [ON, 'https://evil-lively-rock-0b3899b0f.7.azurestaticapps.net.example/a', null],
  [ON, 'http://localhost:5000/a', null],
  [ON, 'https://arggonstores.com/a', null],
  [{ content: '' }, SWA + '/', null],
  [null, SWA + '/', null],
];
let f = 0;
for (const [m, h, want] of cases) { const got = run(m, h); if (got !== want) { f++; console.log('FAIL', h, got, want); } }
console.log(cases.length - f, 'passed', f, 'failed');
process.exitCode = f ? 1 : 0;
