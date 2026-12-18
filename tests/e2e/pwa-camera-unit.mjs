// Testes unitários Node (sem navegador) para camera.js e sw.js.
// Uso: node tests/e2e/pwa-camera-unit.mjs
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
let falhas = 0;
const ok = (desc, cond, extra = '') => {
  if (cond) console.log(`OK   ${desc}`);
  else { falhas++; console.log(`FAIL ${desc}${extra ? ' — ' + extra : ''}`); }
};
const ler = rel => fs.readFileSync(path.join(root, rel), 'utf8');

// 1) Sintaxe de todos os scripts do front-end
for (const rel of [
  'src/NewWebEpi.Web/wwwroot/js/app.js',
  'src/NewWebEpi.Web/wwwroot/js/camera.js',
  'src/NewWebEpi.Web/wwwroot/js/ponto-entrega.js',
  'src/NewWebEpi.Web/wwwroot/js/biometria.js',
  'src/NewWebEpi.Web/wwwroot/js/ficha-editor.js',
  'src/NewWebEpi.Web/wwwroot/sw.js'
]) {
  let erro = null;
  try { new vm.Script(ler(rel), { filename: rel }); } catch (e) { erro = e; }
  ok(`Sintaxe válida: ${path.basename(rel)}`, !erro, erro && erro.message);
}

function carregarCamera({ secure, getUserMedia }) {
  const navigatorObj = {};
  if (getUserMedia) navigatorObj.mediaDevices = { getUserMedia };
  const windowObj = { isSecureContext: secure, navigator: navigatorObj };
  const sandbox = { window: windowObj, navigator: navigatorObj, console, setTimeout, clearTimeout, Date, Math, Promise };
  vm.createContext(sandbox);
  vm.runInContext(ler('src/NewWebEpi.Web/wwwroot/js/camera.js'), sandbox, { filename: 'camera.js' });
  return windowObj.EpiCamera;
}

// 2) camera.js — contexto inseguro bloqueia antes de chamar getUserMedia
try {
  let chamouInseguro = false;
  const insegura = carregarCamera({ secure: false, getUserMedia: async () => { chamouInseguro = true; return { getTracks: () => [] }; } });
  ok('camera.js: sem HTTPS não se declara disponível', insegura.disponivel() === false);
  let erroInseguro = null;
  try { await insegura.iniciar({}); } catch (e) { erroInseguro = e; }
  ok('camera.js: sem HTTPS recusa antes de chamar getUserMedia',
    !!erroInseguro && erroInseguro.name === 'InsecureContext' && chamouInseguro === false,
    JSON.stringify(erroInseguro));
  ok('camera.js: erro inseguro orienta HTTPS', insegura.erroAmigavel({ name: 'InsecureContext' }).includes('HTTPS'));

  // Contexto seguro com câmera simulada
  let constraintsRecebidas = null;
  let stopCount = 0;
  const stream = { getTracks: () => [{ stop: () => { stopCount++; } }] };
  const segura = carregarCamera({ secure: true, getUserMedia: async c => { constraintsRecebidas = c; return stream; } });
  ok('camera.js: disponível em contexto seguro', segura.disponivel() === true);

  const video = { readyState: 4, videoWidth: 640, videoHeight: 480, hidden: true, srcObject: null, play: async () => { }, pause: () => { } };
  const iniciado = await segura.iniciar(video);
  ok('camera.js: inicia câmera frontal 640x480',
    iniciado === stream && constraintsRecebidas && constraintsRecebidas.audio === false &&
    constraintsRecebidas.video.facingMode === 'user' && constraintsRecebidas.video.width.ideal === 640 &&
    constraintsRecebidas.video.height.ideal === 480 && video.srcObject === stream && video.hidden === false,
    JSON.stringify(constraintsRecebidas));

  let desenhou = 0;
  const canvas = {
    width: 0, height: 0,
    getContext: () => ({ drawImage: () => { desenhou++; } }),
    toDataURL: () => 'data:image/jpeg;base64,QUJD'
  };
  const frame = segura.capturar(video, canvas, 0.82);
  ok('camera.js: captura retorna JPEG base64 sem prefixo', frame === 'QUJD' && desenhou === 1 && canvas.width === 640 && canvas.height === 480, frame);

  const seq = await segura.capturarSequencia(video, canvas, 3, 1);
  ok('camera.js: captura sequência de 3 frames', seq.length === 3 && seq.every(f => f === 'QUJD') && desenhou === 4, `len=${seq.length}`);

  segura.parar(stream, video);
  ok('camera.js: parar encerra tracks e limpa vídeo', stopCount === 1 && video.srcObject === null && video.hidden === true);

  ok('camera.js: mensagens de erro amigáveis',
    segura.erroAmigavel({ name: 'NotAllowedError' }).includes('Permissão') &&
    segura.erroAmigavel({ name: 'NotFoundError' }).includes('Nenhuma câmera') &&
    segura.erroAmigavel({ name: 'NotReadableError' }).includes('em uso') &&
    segura.erroAmigavel({ name: 'TimeoutError' }).includes('demorou'));
} catch (e) {
  falhas++;
  console.log('FAIL exceção camera.js: ' + (e && e.stack ? e.stack.split('\n')[0] : e));
}

// 3) sw.js — cache apenas de estáticos, nunca de HTML/API autenticados
try {
  const listeners = {};
  const estaticosPreCache = [];
  const cachesAbertos = [];
  const cachesRemovidos = [];
  const puts = [];
  let claim = false;
  const sandbox = {
    console, URL, Promise, setTimeout, clearTimeout,
    self: {
      location: { origin: 'https://empresa-a.localhost', href: 'https://empresa-a.localhost/sw.js?v=v2' },
      addEventListener: (tipo, fn) => { listeners[tipo] = fn; },
      clients: { claim: async () => { claim = true; } },
      skipWaiting: () => { throw new Error('skipWaiting não deve ser automático'); }
    },
    caches: {
      open: async nome => {
        cachesAbertos.push(nome);
        return {
          addAll: async lista => { if (Array.isArray(lista)) estaticosPreCache.push(...lista); },
          put: async (req, res) => { puts.push([req.url, res]); },
          match: async () => undefined
        };
      },
      match: async () => undefined,
      keys: async () => ['newwebepi-ponto-v0', 'outro-cache', 'newwebepi-ponto-v1'],
      delete: async k => { cachesRemovidos.push(k); return true; }
    },
    fetch: async req => ({ ok: true, type: 'basic', clone: () => ({ url: req.url }) })
  };
  vm.createContext(sandbox);
  vm.runInContext(ler('src/NewWebEpi.Web/wwwroot/sw.js'), sandbox, { filename: 'sw.js' });

  ok('sw.js: registra install/activate/fetch', typeof listeners.install === 'function' && typeof listeners.activate === 'function' && typeof listeners.fetch === 'function');

  let installP = null;
  listeners.install({ waitUntil: p => { installP = p; } });
  await installP;
  ok('sw.js: pré-cache contém somente estáticos (sem /entrega, /biometria, /api ou HTML)',
    estaticosPreCache.length === 2 && estaticosPreCache.includes('/manifest.webmanifest') && estaticosPreCache.includes('/img/pwa-icon.svg') &&
    !estaticosPreCache.some(p => /^(\/entrega|\/biometria|\/api)|\.html|\.aspx/i.test(p)),
    JSON.stringify(estaticosPreCache));

  let activateP = null;
  listeners.activate({ waitUntil: p => { activateP = p; } });
  await activateP;
  ok('sw.js: activate remove caches antigos, mantém o atual e chama clients.claim',
    cachesRemovidos.includes('newwebepi-ponto-v0') && cachesRemovidos.includes('newwebepi-ponto-v1') &&
    !cachesRemovidos.includes('newwebepi-ponto-v2') && !cachesRemovidos.includes('outro-cache') && claim === true,
    JSON.stringify({ cachesRemovidos, claim }));

  for (const caminho of ['/entrega', '/entrega/abc/confirmar', '/express/entrega', '/biometria', '/retiradas', '/api/webhooks']) {
    let respondeu = false;
    listeners.fetch({ request: { method: 'GET', url: 'https://empresa-a.localhost' + caminho }, respondWith: () => { respondeu = true; } });
    await new Promise(r => setTimeout(r, 0));
    ok(`sw.js: não intercepta nem cacheia ${caminho}`, respondeu === false);
  }

  let positivo = false;
  listeners.fetch({ request: { method: 'POST', url: 'https://empresa-a.localhost/css/app.css' }, respondWith: () => { positivo = true; } });
  ok('sw.js: ignora métodos não-GET', positivo === false);

  let respP = null;
  listeners.fetch({ request: { method: 'GET', url: 'https://empresa-a.localhost/css/app.css' }, respondWith: p => { respP = p; } });
  ok('sw.js: intercepta estático no mesmo origin', !!respP && typeof respP.then === 'function');
  if (respP) await respP;
  await new Promise(r => setTimeout(r, 10));
  ok('sw.js: cacheia estático após busca na rede', puts.length === 1 && puts[0][0] === 'https://empresa-a.localhost/css/app.css', JSON.stringify(puts.map(p => p[0])));

  let externo = false;
  listeners.fetch({ request: { method: 'GET', url: 'https://outro.example/css/app.css' }, respondWith: () => { externo = true; } });
  ok('sw.js: não interfere em outros origins', externo === false);
} catch (e) {
  falhas++;
  console.log('FAIL exceção sw.js: ' + (e && e.stack ? e.stack.split('\n')[0] : e));
}

console.log(`== Falhas: ${falhas} ==`);
process.exit(falhas === 0 ? 0 : 1);
