import { tr as _tr } from '@/i18n';
import Oidc from 'oidc-client';
import { Dialog } from 'quasar';
import { standUser, isStandSession, useStandLoginPage, toStandLoginPage, clearStandSession } from './stand-auth';
import { buildSettings, clientId, laboratoryLoginUrl, postLogoutRedirectUri, redirectUri } from '../config/oidcSettings';

const mgr = new Oidc.UserManager(buildSettings(Oidc));

Oidc.Log.logger = console;
Oidc.Log.level = Oidc.Log.WARN;

/* Laboratory identity is its own page with client LabFront; MIS keeps the generic identity page. */
const laboratoryAuthorizeUrl = () => {
  const authorizationEndpoint = (process.env.OIDC_AUTH_ENDPOINT || '').trim();
  if (!authorizationEndpoint) return undefined;
  if (!/\/account\/login\/?$/i.test(authorizationEndpoint)) return undefined;
  return laboratoryLoginUrl();
};

mgr.events.addAccessTokenExpired(function () {
  localStorage.setItem('marvel.authenticated', false);

  Dialog.create({
    title: _tr('Сеанс завершено'),
    message: _tr('Перенаправлення для аутентифікації')
  })
    .onOk(() => {
      mgr.signoutRedirect().catch(() => {});
    })
    .onDismiss(() => {
      mgr.signoutRedirect();
    });
});

mgr.events.addSilentRenewError(function () {
  console.error('Silent Renew Error：', arguments);
});

mgr.events.addUserSignedOut(function () {
  mgr.removeUser().then(function () {
    mgr.clearStaleState().then(() => {
      if (useStandLoginPage()) return toStandLoginPage();
      mgr.signinRedirect();
    });
  });
});

export default class SecurityService {
  getUser () {
    const self = this;
    const stand = standUser();
    if (stand) return Promise.resolve(stand);
    return new Promise((resolve, reject) => {
      mgr.getUser()
        .then(user => {
          if (!user) {
            self.signIn();
            return resolve(null);
          }
          return resolve(user);
        })
        .catch(err => {
          return reject(err);
        });
    });
  }

  getSignedIn () {
    if (isStandSession()) return Promise.resolve(true);
    return new Promise((resolve, reject) => {
      mgr.getUser()
        .then(user => resolve(!!user))
        .catch(err => reject(err));
    });
  }

  signIn () {
    if (useStandLoginPage()) return toStandLoginPage();
    mgr.signinRedirect().catch(function () {});
  }

  signOut () {
    const self = this;
    if (isStandSession()) {
      clearStandSession();
      return toStandLoginPage();
    }
    this.getSignedIn().then(isSignedIn => {
      // Після виходу — знову вибір способу входу, якщо сторінку стенду увімкнено.
      localStorage.removeItem('lab.auth.mode');
      if (!isSignedIn) {
        window.location.replace(postLogoutRedirectUri() || '/');
        return;
      }
      mgr.signoutRedirect({ post_logout_redirect_uri: postLogoutRedirectUri() }).catch(() => {
        self.clearOidcState();
        window.location.replace(postLogoutRedirectUri() || '/');
      });
    });
  }

  getToken () {
    const self = this;
    const stand = standUser();
    if (stand) return Promise.resolve(stand);
    return new Promise((resolve, reject) => {
      mgr.getUser()
        .then(user => {
          if (user == null) {
            self.signIn();
            return resolve(false);
          }
          return resolve(user);
        })
        .catch(err => {
          return reject(err);
        });
    });
  }

  getProfile () {
    return this.getToken().then(user => (user ? user.profile : false));
  }

  getIdToken () {
    return this.getToken().then(user => (user ? user.id_token : false));
  }

  getSessionState () {
    return this.getToken().then(user => (user ? user.session_state : false));
  }

  getAcessToken () {
    return this.getToken().then(user => (user ? user.access_token : false));
  }

  getScopes () {
    return this.getToken().then(user => (user ? user.scopes : false));
  }

  getRole () {
    return this.getToken().then(user => (user ? user.profile.role : false));
  }

  signinRedirectCallback () {
    return mgr.signinRedirectCallback();
  }

  clearOidcState () {
    const oidcKeyWord = 'oidc';
    Object.keys(window.localStorage).forEach(key => {
      if (key.includes(oidcKeyWord)) {
        localStorage.removeItem(key);
      }
    });
  }

  forceReauthenticate (reason = 'session_expired') {
    localStorage.setItem('marvel.authenticated', false);
    localStorage.setItem('LOG_OUT_CALLBACK', window.location.pathname + window.location.search);

    return mgr.removeUser()
      .catch(() => null)
      .then(() => mgr.clearStaleState().catch(() => null))
      .then(() => {
        this.clearOidcState();
        if (useStandLoginPage()) {
          clearStandSession();
          return toStandLoginPage();
        }
        return mgr.signinRedirect({ state: { reason } });
      });
  }
}

export { clientId, redirectUri, laboratoryLoginUrl, laboratoryAuthorizeUrl };
