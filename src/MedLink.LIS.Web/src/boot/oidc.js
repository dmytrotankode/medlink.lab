import Oidc from 'oidc-client';
import { buildSettings } from '../config/oidcSettings';

export default ({ Vue }) => {
  const oidc = new Oidc.UserManager(buildSettings(Oidc));
  Vue.prototype.$oidc = oidc;
};
