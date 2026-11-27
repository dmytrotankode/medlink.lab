/**
 * Реєстрація PWA (FR-TND-006, FR-GAP-071): service worker кешує оболонку застосунку, тож сторінки «Простій» і «Сканування кур'єра»
 * відкриваються без зв'язку; офлайн-черги подій зберігаються в localStorage браузера.
 */
import { API_BASE } from '../services/http';

export function registerPwa () {
  try {
    const origin = API_BASE.replace(/\/api\/.*$/, '');
    if (!document.querySelector('link[rel="manifest"]')) {
      const link = document.createElement('link');
      link.rel = 'manifest';
      link.href = `${origin}/pwa.webmanifest`;
      document.head.appendChild(link);
    }
    if ('serviceWorker' in navigator) navigator.serviceWorker.register(`${origin}/pwa-sw.js`).catch(() => {});
  } catch (e) { /* PWA — необов'язкове покращення */ }
}
