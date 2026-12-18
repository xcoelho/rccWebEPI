'use strict';
/* Service worker do Ponto de Entrega: cacheia APENAS estáticos.
   Nunca cacheia HTML autenticado, APIs, /entrega, /biometria ou qualquer resposta dinâmica.
   A versão do cache vem do query string ?v=<app-version> usado no registro; cada deploy
   renova o cache e descarta os anteriores. Estratégia: stale-while-revalidate. */
const VERSAO = (function () {
  try { return new URL(self.location.href).searchParams.get('v') || 'v1'; }
  catch (_) { return 'v1'; }
})();
const CACHE = 'newwebepi-ponto-' + VERSAO;
const PRECACHE = ['/img/pwa-icon.svg', '/manifest.webmanifest'];

self.addEventListener('install', function (event) {
  event.waitUntil(
    caches.open(CACHE)
      .then(function (cache) { return cache.addAll(PRECACHE); })
      .catch(function () { })
  );
});

self.addEventListener('activate', function (event) {
  event.waitUntil(
    caches.keys()
      .then(function (keys) {
        return Promise.all(keys
          .filter(function (k) { return k.indexOf('newwebepi-ponto-') === 0 && k !== CACHE; })
          .map(function (k) { return caches.delete(k); }));
      })
      .then(function () { return self.clients.claim(); })
  );
});

self.addEventListener('fetch', function (event) {
  const req = event.request;
  if (req.method !== 'GET') return;
  const url = new URL(req.url);
  if (url.origin !== self.location.origin) return;
  const path = url.pathname;
  const ehEstatico = path.indexOf('/css/') === 0 || path.indexOf('/js/') === 0 || path.indexOf('/img/') === 0 || path === '/manifest.webmanifest';
  if (!ehEstatico) return;
  event.respondWith((async function () {
    const cache = await caches.open(CACHE);
    const cacheado = await cache.match(req);
    const rede = fetch(req).then(function (res) {
      if (res && res.ok && res.type === 'basic') {
        const copia = res.clone();
        return cache.put(req, copia).catch(function () { }).then(function () { return res; });
      }
      return res;
    }).catch(function () { return null; });
    if (cacheado) {
      event.waitUntil(rede);
      return cacheado;
    }
    const resposta = await rede;
    return resposta || Response.error();
  })());
});
