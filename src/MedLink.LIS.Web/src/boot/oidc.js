import Oidc from 'oidc-client';
import { oidcEnv } from './stand-auth';

export default ({ Vue }) => {
  const env = oidcEnv(process.env);
  const oidc = new Oidc.UserManager({
    userStore: new Oidc.WebStorageStateStore({ store: window.localStorage }),
    authority: env.OIDC_AUTHORITY,
    client_id: env.OIDC_CLIENTID
  });
  Vue.prototype.$oidc = oidc;
};
