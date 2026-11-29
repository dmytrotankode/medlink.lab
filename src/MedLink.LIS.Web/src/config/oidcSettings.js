import { oidcEnv } from '../boot/stand-auth';

// Параметри сервера ідентифікації можуть прийти від сервера під час роботи (window.LAB_AUTH.medlink), інакше — зі збірки.
const env = oidcEnv(process.env);

export const LAB_CLIENT_ID = 'LabFront';

export const loginPath = '/account/login';

const trimSlash = value => (value || '').trim().replace(/\/$/, '');

export const authority = () => trimSlash(env.OIDC_AUTHORITY);

export const clientId = () => {
  const configured = (env.OIDC_CLIENTID || '').trim();
  if (!configured || configured === 'MisFront' || configured === 'MisFrontImplicit') return LAB_CLIENT_ID;
  return configured;
};

export const redirectUri = () => (env.OIDC_REDIRECT_URI || '').trim();

export const postLogoutRedirectUri = () => (env.OIDC_POST_LOGOUT_REDIRECT_URI || '').trim();

export const silentRedirectUri = () => window.location.origin + env.OIDC_SILENT_REDIREC_URI;

export const tokenEndpoint = () => {
  const explicit = (env.OIDC_TOKEN_ENDPOINT || '').trim();
  if (explicit) return explicit;
  const root = authority();
  return root ? `${root}/connect/token` : undefined;
};

export const laboratoryLoginUrl = () => `${authority()}${loginPath}`;

export const normalizeResponseType = responseType => {
  const raw = (responseType || '').trim();
  if (!raw) return 'code';
  const lower = raw.toLowerCase();
  if (lower.includes(' ')) return 'code';
  return lower;
};

export const buildSettings = Oidc => ({
  userStore: new Oidc.WebStorageStateStore({ store: window.localStorage }),
  monitorSession: false,
  authority: authority(),
  client_id: clientId(),
  redirect_uri: redirectUri(),
  post_logout_redirect_uri: postLogoutRedirectUri(),
  response_type: normalizeResponseType(env.OIDC_RESPONSE_TYPE || 'id_token token'),
  scope: env.OIDC_SCOPE,
  silent_redirect_uri: silentRedirectUri(),
  accessTokenExpiringNotificationTime: 2,
  automaticSilentRenew: true,
  filterProtocolClaims: true,
  loadUserInfo: true,
  clockSkew: 900,
  silentRequestTimeout: 2,
  metadata: {
    issuer: env.OIDC_ISSUER,
    authorization_endpoint: env.OIDC_AUTH_ENDPOINT,
    token_endpoint: tokenEndpoint(),
    userinfo_endpoint: env.OIDC_USERINFO_ENDPOINT,
    end_session_endpoint: env.OIDC_END_SESSION_ENDPOINT,
    jwks_uri: env.OIDC_JWKS_URI
  },
  revokeAccessTokenOnSignout: true
});
