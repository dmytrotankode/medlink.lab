import uk from './locales/uk.json';

const catalogs = { uk };

let locale = 'uk';

export function t (key, params) {
  const catalog = catalogs[locale];
  const text = catalog && Object.prototype.hasOwnProperty.call(catalog, key) ? catalog[key] : null;
  if (text === null) {
    throw new Error(`Missing translation key: ${key}`);
  }
  if (!params) return text;
  return text.replace(/\{(\w+)\}/g, (match, name) => {
    const value = params[name];
    return value === undefined || value === null ? match : String(value);
  });
}

export function setLocale (next) {
  if (!catalogs[next]) throw new Error(`Unknown locale: ${next}`);
  locale = next;
}

export function getLocale () {
  return locale;
}
