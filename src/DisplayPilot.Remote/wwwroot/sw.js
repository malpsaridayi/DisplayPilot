// Uygulama kabuğunu önbelleğe alır (ağ öncelikli); /api/ çağrıları asla önbelleğe alınmaz.
const CACHE = 'dp-shell-1';
const SHELL = ['/', '/app.css', '/app.js', '/logo.png', '/icon-192.png', '/manifest.webmanifest'];
self.addEventListener('install', e => {
  e.waitUntil(caches.open(CACHE).then(c => c.addAll(SHELL)).then(() => self.skipWaiting()));
});
self.addEventListener('activate', e => {
  e.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k !== CACHE).map(k => caches.delete(k))))
    .then(() => self.clients.claim()));
});
self.addEventListener('fetch', e => {
  const url = new URL(e.request.url);
  if (e.request.method !== 'GET' || url.pathname.startsWith('/api/') || url.pathname === '/cert.cer') return;
  e.respondWith(fetch(e.request).catch(() => caches.match(e.request)));
});