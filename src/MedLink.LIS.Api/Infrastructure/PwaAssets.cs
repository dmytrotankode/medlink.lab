// Вміст service worker і маніфесту PWA для офлайн-пункту забору й кур'єра (FR-TND-006, FR-GAP-071).
namespace MedLink.LIS.Api.Infrastructure;

public static class PwaAssets
{
    /// <summary>
    /// Стратегії: навігація — мережа, інакше збережена оболонка (index); статичні файли застосунку (js, css, шрифти, зображення) — кеш, що оновлюється у фоні;
    /// /api, /hubs та інші запити — тільки мережа (дані не кешуються: офлайн-черга живе в браузері, а не в кеші).
    /// </summary>
    public const string ServiceWorker = @"
const CACHE = 'lis-shell-v1';
const BASE = self.registration.scope;
self.addEventListener('install', e => { e.waitUntil(caches.open(CACHE).then(c => c.add(BASE).catch(() => {})).then(() => self.skipWaiting())); });
self.addEventListener('activate', e => { e.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k !== CACHE).map(k => caches.delete(k)))).then(() => self.clients.claim())); });
// клік по системному сповіщенню про критичне значення (StaffAlertsListener): повертає у вікно ЛІС і відкриває замовлення
self.addEventListener('notificationclick', e => {
  e.notification.close();
  const url = (e.notification.data && e.notification.data.url) || BASE;
  e.waitUntil(self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(list => {
    const c = list.find(x => 'focus' in x);
    if (c) return c.focus().then(w => (w && 'navigate' in w ? w.navigate(url) : undefined));
    return self.clients.openWindow(url);
  }));
});
self.addEventListener('fetch', e => {
  const req = e.request;
  if (req.method !== 'GET') return;
  const url = new URL(req.url);
  if (url.origin !== location.origin || url.pathname.includes('/api/') || url.pathname.includes('/hubs/') || url.pathname.endsWith('pwa-sw.js')) return;
  if (req.mode === 'navigate') {
    e.respondWith(fetch(req).then(r => { const copy = r.clone(); caches.open(CACHE).then(c => c.put(BASE, copy)); return r; }).catch(() => caches.match(BASE)));
    return;
  }
  if (/\.(js|css|woff2?|ttf|png|svg|ico|jpg|webp)$/.test(url.pathname)) {
    e.respondWith(caches.open(CACHE).then(c => c.match(req).then(hit => {
      const net = fetch(req).then(r => { if (r.ok) c.put(req, r.clone()); return r; }).catch(() => hit);
      return hit || net;
    })));
  }
});
";

    public static string Manifest(string pathBase) => System.Text.Json.JsonSerializer.Serialize(new
    {
        name = "MedLink ЛІС: пункт забору й кур'єр",
        short_name = "MedLink ЛІС",
        start_url = pathBase + "/laboratory/downtime",
        scope = pathBase + "/",
        display = "standalone",
        background_color = "#ffffff",
        theme_color = "#4274a7",
        lang = "uk"
    });
}
