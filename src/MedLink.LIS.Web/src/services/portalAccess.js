const KEY = 'medlink.lis.portalAccess.';
export const PORTAL_ACCESS_HEADER = 'X-MedLink-Portal-Access';

export function rememberPortalAccess (patientId, token) {
  if (!patientId || !token) return;
  try { window.sessionStorage.setItem(KEY + patientId, token); } catch (e) { return; }
}

export function portalAccessToken (patientId) {
  try { return (patientId && window.sessionStorage.getItem(KEY + patientId)) || null; } catch (e) { return null; }
}

export function portalRequestConfig (patientId) {
  const token = portalAccessToken(patientId);
  return token ? { headers: { [PORTAL_ACCESS_HEADER]: token } } : {};
}

export function portalAccessQuery (patientId) {
  const token = portalAccessToken(patientId);
  return token ? `?access=${encodeURIComponent(token)}` : '';
}

export function forgetPortalAccess () {
  try {
    const keys = [];
    for (let i = 0; i < window.sessionStorage.length; i++) {
      const k = window.sessionStorage.key(i);
      if (k && k.indexOf(KEY) === 0) keys.push(k);
    }
    keys.forEach(k => window.sessionStorage.removeItem(k));
  } catch (e) { return; }
}
