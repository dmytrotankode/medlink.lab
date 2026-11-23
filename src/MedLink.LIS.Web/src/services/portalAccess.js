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
