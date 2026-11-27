/**
 * Тестовий вхід стенду (необов'язковий; вимкнений, доки сервер не задасть Stand:LoginEnabled=true).
 * Сервер описує варіанти входу в /api/auth/config.js (window.LAB_AUTH), який завантажується до старту SPA.
 * Без цього скрипта або з вимкненим входом стенду звичайний вхід через сервер ідентифікації MedLink не змінюється.
 * Сторінка стенду (statics/stand-login.html) зберігає токен під STAND_USER_KEY, окремо від сховища oidc-client.
 */
export const STAND_USER_KEY = 'lab.auth.stand.user';
const MODE_KEY = 'lab.auth.mode';

export const runtimeAuth = () => window.LAB_AUTH || {};
export const appBase = () => runtimeAuth().basePath || '/';

/** Користувач стенду ({ access_token, token_type, expires_at, profile: { sub } }), поки токен дійсний, інакше null. */
export function standUser () {
  try {
    const raw = window.localStorage.getItem(STAND_USER_KEY);
    if (!raw) return null;
    const user = JSON.parse(raw);
    if (!user || !user.access_token || (user.expires_at && user.expires_at * 1000 <= Date.now())) {
      window.localStorage.removeItem(STAND_USER_KEY);
      return null;
    }
    return user;
  } catch (e) {
    return null;
  }
}

export const isStandSession = () => !!standUser();

/** Сторінка стенду — точка входу, якщо сервер її увімкнув і користувач не вибрав на ній вхід через MedLink. */
export const useStandLoginPage = () => !!runtimeAuth().stubEnabled && window.localStorage.getItem(MODE_KEY) !== 'medlink';

export const toStandLoginPage = () => { window.location.href = `${appBase()}statics/stand-login.html`; };

export function clearStandSession () {
  window.localStorage.removeItem(STAND_USER_KEY);
  window.localStorage.removeItem(MODE_KEY);
}

/** Параметри сервера ідентифікації з сервера (Oidc:Authority, Oidc:ClientId, Oidc:Scope), якщо задані, замінюють значення зі збірки. */
export function oidcEnv (env) {
  const medlink = runtimeAuth().medlink || {};
  const authority = (medlink.authority || '').replace(/\/$/, '');
  if (!authority) return env;
  return {
    ...env,
    OIDC_AUTHORITY: authority,
    OIDC_ISSUER: authority,
    OIDC_CLIENTID: medlink.clientId || env.OIDC_CLIENTID,
    OIDC_SCOPE: medlink.scope || env.OIDC_SCOPE,
    OIDC_AUTH_ENDPOINT: `${authority}/connect/authorize`,
    OIDC_TOKEN_ENDPOINT: `${authority}/connect/token`,
    OIDC_USERINFO_ENDPOINT: `${authority}/connect/userinfo`,
    OIDC_END_SESSION_ENDPOINT: `${authority}/connect/endsession`,
    OIDC_JWKS_URI: `${authority}/.well-known/openid-configuration/jwks`
  };
}
