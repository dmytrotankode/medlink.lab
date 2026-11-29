const AUTHORITY = (process.env.OIDC_AUTHORITY || 'https://id-test.medlink.healthcare').replace(/\/$/, '');
const CLIENT_ID = process.env.OIDC_CLIENTID || (/localhost:5001/i.test(AUTHORITY) ? 'MisFront' : 'LabFront');
const PROFILE_ID = '0c5d0000-0000-4000-8000-000000000001';
const USER_ID = '0e5d0000-0000-4000-8000-000000000001';

const OIDC_USER = {
  id_token: 'e2e', access_token: 'e2e', token_type: 'Bearer', scope: 'openid', profile: { sub: 'e2e-user' },
  expires_at: Math.floor(Date.now() / 1000) + 24 * 3600
};

function userInfo (rights, isGlobalAdmin) {
  return { id: 'e2e-user', userId: USER_ID, profileId: PROFILE_ID, employeeId: USER_ID, employeeCaption: 'Тестовий співробітник', profileCaption: 'Тестовий профіль', isGlobalAdmin: isGlobalAdmin === true, rights };
}

async function signedIn (page, { rights, labRole, clinic, api = {}, passThrough = false, organization = { name: 'Тестовий тенант' }, isGlobalAdmin = false }) {
  await page.addInitScript(([authority, clientId, user]) => {
    window.localStorage.setItem(`oidc.user:${authority}:${clientId}`, JSON.stringify(user));
    window.localStorage.setItem('marvel.authenticated', 'true');
  }, [AUTHORITY, CLIENT_ID, OIDC_USER]);
  await page.route('**/api/**', route => {
    const path = new URL(route.request().url()).pathname;
    if (path === '/api/account/info') return route.fulfill({ json: userInfo(rights, isGlobalAdmin) });
    if (path === '/api/v1/lab/context/me') {
      return route.fulfill({ json: { employee: { id: USER_ID, fullName: 'Тестовий співробітник', labRoles: labRole ? [labRole] : [] }, organization, clinic, shellHints: true, roles: [], assignableRoles: [] } });
    }
    if (Object.prototype.hasOwnProperty.call(api, path)) return route.fulfill({ json: api[path] });
    if (passThrough) return route.continue();
    return route.fulfill({ json: { items: [], total: 0 } });
  });
  await page.route(`${AUTHORITY}/**`, route => route.fulfill({ status: 204, body: '' }));
}

module.exports = { signedIn };
