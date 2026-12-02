/**
 * Офлайн-сховище браузера на IndexedDB: черги подій (реєстрація пункту забору, скани кур'єра), довідковий кеш (пацієнти, дослідження)
 * і постійний ідентифікатор пристрою. Якщо IndexedDB недоступна (приватний режим), дані лишаються в пам'яті сторінки.
 */
const DB_NAME = 'lis-offline';
const STORES = ['queue', 'cache', 'meta'];
const memory = { queue: new Map(), cache: new Map(), meta: new Map() };
let dbPromise = null;

function open () {
  if (dbPromise) return dbPromise;
  dbPromise = new Promise(resolve => {
    try {
      const req = window.indexedDB.open(DB_NAME, 1);
      req.onupgradeneeded = () => STORES.forEach(s => { if (!req.result.objectStoreNames.contains(s)) req.result.createObjectStore(s); });
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => resolve(null);
      req.onblocked = () => resolve(null);
    } catch (e) { resolve(null); }
  });
  return dbPromise;
}

async function run (store, mode, fn) {
  const db = await open();
  if (!db) return null;
  return new Promise(resolve => {
    try {
      const tx = db.transaction(store, mode);
      const os = tx.objectStore(store);
      const req = fn(os);
      tx.oncomplete = () => resolve(req ? req.result : null);
      tx.onerror = () => resolve(null);
      tx.onabort = () => resolve(null);
    } catch (e) { resolve(null); }
  });
}

export async function idbGet (store, key) {
  const db = await open();
  if (!db) return memory[store].has(key) ? memory[store].get(key) : undefined;
  const v = await run(store, 'readonly', os => os.get(key));
  return v === null ? undefined : v;
}

export async function idbSet (store, key, value) {
  const db = await open();
  if (!db) { memory[store].set(key, value); return; }
  await run(store, 'readwrite', os => os.put(value, key));
}

export async function idbDelete (store, key) {
  const db = await open();
  if (!db) { memory[store].delete(key); return; }
  await run(store, 'readwrite', os => os.delete(key));
}

export async function idbAll (store) {
  const db = await open();
  if (!db) return Array.from(memory[store].values());
  return (await run(store, 'readonly', os => os.getAll())) || [];
}

export async function idbClear (store) {
  const db = await open();
  if (!db) { memory[store].clear(); return; }
  await run(store, 'readwrite', os => os.clear());
}

/** Ідентифікатор пристрою: створюється один раз і зберігається між сеансами (потрібен серверу для звірки пакетів синхронізації). */
export async function deviceId () {
  let id = await idbGet('meta', 'deviceId');
  if (!id) {
    try { id = window.localStorage.getItem('lis.deviceId'); } catch (e) { id = null; }
  }
  if (!id) {
    id = 'dev-' + (window.crypto && window.crypto.randomUUID ? window.crypto.randomUUID() : (Date.now().toString(16) + Math.random().toString(16).slice(2, 12)));
  }
  await idbSet('meta', 'deviceId', id);
  try { window.localStorage.setItem('lis.deviceId', id); } catch (e) { /* сховище недоступне */ }
  return id;
}

/** Одноразовий перенос старої черги з localStorage в IndexedDB. */
export async function migrateLocalQueue (legacyKey) {
  try {
    const raw = window.localStorage.getItem(legacyKey);
    if (!raw) return;
    const items = JSON.parse(raw) || [];
    for (const it of items) await idbSet('queue', it.clientId, it);
    window.localStorage.removeItem(legacyKey);
  } catch (e) { /* стара черга пошкоджена — ігноруємо */ }
}
