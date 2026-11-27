/**
 * Stand test sign-in (optional; off unless the server sets Stand:LoginEnabled=true).
 * The server describes the sign-in options in /api/auth/config.js (window.LAB_AUTH), loaded before the SPA starts.
 * Without that script, or with the stand sign-in off, nothing here changes the regular MedLink identity-server flow.
 * The stand page (statics/stand-login.html) stores its token under STAND_USER_KEY, not in the oidc-client store.
 */
export const STAND_USER_KEY = 'lab.auth.stand.user';
const MODE_KEY = 'lab.auth.mode';

export const runtimeAuth = () => window.LAB_AUTH || {};
export const appBase = () => runtimeAuth().basePath || '/';

/** The stand user ({ access_token, token_type, expires_at, profile: { sub } }) while its token is valid, otherwise null. */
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

/** The stand page is the entry point when the server enables it and the user has not chosen MedLink sign-in on it. */
export const useStandLoginPage = () => !!runtimeAuth().stubEnabled && window.localStorage.getItem(MODE_KEY) !== 'medlink';

export const toStandLoginPage = () => { window.location.href = `${appBase()}statics/stand-login.html`; };

export function clearStandSession () {
  window.localStorage.removeItem(STAND_USER_KEY);
  window.localStorage.removeItem(MODE_KEY);
}

/** Identity-server values from the server (Oidc:Authority, Oidc:ClientId, Oidc:Scope) override the build-time ones when set. */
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
