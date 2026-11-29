/* Service worker do PDV (docs/10 §11).
 * - Páginas (app shell): rede primeiro, cache como reserva — sem internet o caixa abre a última versão;
 *   com internet, uma versão nova chega na próxima abertura (cache-first aqui prendia o caixa no build antigo).
 * - Arquivos do Next com hash no nome (/_next/static): cache-first (nunca mudam).
 * - Chamadas à API: sempre rede (dados offline ficam no IndexedDB, não no cache HTTP).
 * Substituível por Serwist quando houver necessidade de precache por build. */
const CACHE = 'orbe-pos-shell-v2';
const SHELL = ['/', '/manifest.webmanifest', '/icon.svg'];

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(CACHE).then((cache) => cache.addAll(SHELL)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys().then((keys) => Promise.all(keys.filter((k) => k !== CACHE).map((k) => caches.delete(k)))).then(() => self.clients.claim()),
  );
});

const networkFirst = (request) =>
  fetch(request)
    .then((res) => {
      if (res.ok) {
        const copy = res.clone();
        caches.open(CACHE).then((cache) => cache.put(request, copy));
      }
      return res;
    })
    .catch(() => caches.match(request).then((hit) => hit ?? caches.match('/')));

self.addEventListener('fetch', (event) => {
  const url = new URL(event.request.url);
  if (event.request.method !== 'GET' || url.origin !== self.location.origin || url.pathname.startsWith('/api/')) return;

  if (url.pathname.startsWith('/_next/static/')) {
    event.respondWith(
      caches.match(event.request).then(
        (hit) =>
          hit ||
          fetch(event.request).then((res) => {
            const copy = res.clone();
            caches.open(CACHE).then((cache) => cache.put(event.request, copy));
            return res;
          }),
      ),
    );
    return;
  }

  if (event.request.mode === 'navigate' || SHELL.includes(url.pathname)) {
    event.respondWith(networkFirst(event.request));
  }
});
