import Vue from 'vue';
import VueRouter from 'vue-router';
import { tr } from '../i18n';

import routes from './routes';

Vue.use(VueRouter);

export default function (/* { store, ssrContext } */) {
  const Router = new VueRouter({
    scrollBehavior: () => ({ x: 0, y: 0 }),
    routes,
    mode: process.env.VUE_ROUTER_MODE,
    base: process.env.VUE_ROUTER_BASE
  });

  Router.afterEach(to => {
    const title = to.meta && to.meta.title;
    document.title = title ? `${tr(title)} — MedLink LIS` : 'MedLink LIS';
  });

  return Router;
}
