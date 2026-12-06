import { tr as _tr } from '@/i18n';
import { Notify } from 'quasar';
import axios from 'axios';
import { http, httpRoot, describeApiError, getAccessToken, openApiFile } from '../services/http';
import labApi from '../services/labApiService';
import Oidc from './security-oidc';
import { isIdentityServerResponse } from '../utils/identity-server-response';
import NotificationService from '../services/notificationService';
import { acceptLanguage } from '../i18n';

// Сеанс користувача втрачено (API відповів 401 без власного коду помилки): опитування зупиняються, один перехід на вхід.
let sessionLost = false;

const isPublicPage = () => {
  const where = `${window.location.pathname || ''}${window.location.hash || ''}`;
  return /\/(portal|partner)(\/|$|\?)/.test(where);
};

/** 401 від фільтра автентифікації API (а не доменна 401 на кшталт входу в ЄСОЗ чи коду доступу кабінету). */
export const isSessionExpired = error => {
  const response = error && error.response;
  if (!response || response.status !== 401 || isIdentityServerResponse(error)) return false;
  if (error.config && error.config.skipSessionCheck) return false;
  const data = response.data && typeof response.data === 'object' ? response.data : {};
  if (data.code || (data.type && data.type !== 'about:blank')) return false;
  return !isPublicPage();
};

export const isSessionLost = () => sessionLost;

export default ({ store, Vue }) => {
  const onRequest = config => {
    if (sessionLost && !config.skipSessionCheck) {
      return Promise.reject(new axios.Cancel('session-lost'));
    }
    const token = getAccessToken();
    if (token) {
      config.headers.Authorization = `Bearer ${token}`;
    }
    if (!config.headers['Accept-Language']) {
      config.headers['Accept-Language'] = acceptLanguage(); // мова повідомлень API = мова інтерфейсу (FR-TND-011)
    }
    return config;
  };

  const onResponse = response => {
    if (store.state.laboratory.apiOffline) {
      store.commit('laboratory/SET_API_OFFLINE', false);
    }
    return response;
  };

  const notifyHttpError = error => {
    const response = error && error.response;
    const responseData = response && response.data;
    const dataStatus = responseData && responseData.status;
    const errorResponseStatus = dataStatus !== undefined && dataStatus !== null ? dataStatus : (response && response.status);
    const rateLimitResponseStatus = errorResponseStatus === 429;
    const isCustomError = errorResponseStatus === 409;

    if (/^[4-5]/.test(errorResponseStatus) && !isCustomError) {
      if (errorResponseStatus === 401 && isIdentityServerResponse(error)) {
        new Oidc().forceReauthenticate('identity_server_401');
      }

      let errorData = responseData !== undefined ? responseData : null;

      if (errorData instanceof ArrayBuffer) {
        const decodedErrorData = new TextDecoder('utf-8').decode(new Uint8Array(errorData));
        if (decodedErrorData) {
          errorData = JSON.parse(decodedErrorData);
        }
      }

      const message = [];
      let errorResponseTitle = '';
      let errorResponseStatusText = '';
      const field = name => (errorData && errorData[name]) || '';

      if (typeof errorData === 'string' && errorData.trim()) {
        message.push(errorData);
      } else {
        const errorResponseDetail = field('detail');
        const errorResponseMessage = field('message');
        const errorResponseErrors = (errorData && errorData.errors) || null;
        errorResponseTitle = field('title');
        errorResponseStatusText = field('statusText');

        if (errorResponseDetail) {
          message.push(errorResponseDetail);
        } else if (errorResponseMessage) {
          message.push(errorResponseMessage);
        } else if (errorResponseErrors) {
          message.push(JSON.stringify(errorResponseErrors));
        } else if (rateLimitResponseStatus) {
          const maxCalls = errorData.limit || 0;
          const durationInSeconds = errorData.windowSeconds || 0;

          const customMessage = _tr('Ви досягли максимальну кількість запитів за {0}s, максимально - {1} (трохи зачекайте)', [durationInSeconds, maxCalls]);
          message.push(customMessage);
        } else {
          message.push(_tr('Невідома помилка'));
        }
      }

      const title = errorResponseTitle || errorResponseStatusText;
      if (errorResponseStatus === 403) {
        new NotificationService().notify('warningExclamation', message, errorResponseTitle);
      } else {
        new NotificationService().notify('warning', message, title);
      }
    }
  };

  // Повільний або перевантажений сервер: GET-запити повторюються (до двох разів із паузою), лише потім показується помилка.
  const RETRY_PAUSES = [700, 1800];
  const retryable = error => {
    const config = error && error.config;
    if (!config || String(config.method).toLowerCase() !== 'get' || config.noRetry || config.responseType === 'blob') return false;
    if ((config.__retry || 0) >= RETRY_PAUSES.length) return false;
    if (error.response) return [502, 503, 504].includes(error.response.status);
    return !!error.request || error.code === 'ECONNABORTED';
  };

  const onError = error => {
    if (!axios.isCancel(error) && retryable(error)) {
      const config = error.config;
      config.__retry = (config.__retry || 0) + 1;
      const instance = config.baseURL === '' ? httpRoot : http;
      return new Promise(resolve => setTimeout(resolve, RETRY_PAUSES[config.__retry - 1])).then(() => instance.request(config));
    }
    if (axios.isCancel(error)) {
      error.isSessionLost = true;
      return Promise.reject(error);
    }
    if (isSessionExpired(error)) {
      error.isSessionLost = true;
      if (!sessionLost) {
        sessionLost = true;
        new Oidc().forceReauthenticate('api_401');
      }
      return Promise.reject(error);
    }
    const info = describeApiError(error);
    error.userMessage = info.message;
    error.apiStatus = info.status;
    error.fieldErrors = info.fields;
    error.isOffline = info.offline;
    // 422 REASON_REQUIRED обробляє withReason (діалог причини) — окреме сповіщення не показуємо.
    const reasonRequired = error.response && error.response.status === 422 && error.response.data && error.response.data.code === 'REASON_REQUIRED';
    if (!reasonRequired) notifyHttpError(error);
    if (info.offline) {
      store.commit('laboratory/SET_API_OFFLINE', true);
    }
    store.commit('laboratory/SET_LAST_ERROR', { message: info.message, at: new Date().toISOString(), status: info.status });
    return Promise.reject(error);
  };

  [http, httpRoot].forEach(instance => {
    instance.interceptors.request.use(onRequest);
    instance.interceptors.response.use(onResponse, onError);
  });

  Vue.prototype.$http = http;
  Vue.prototype.$api = labApi;
  Vue.prototype.$apiError = describeApiError;
  Vue.prototype.$openApiFile = (url, options) => openApiFile(url, options).catch(e => {
    Notify.create({ type: 'negative', message: e.userMessage || _tr('Помилка завантаження файлу') });
  });
};

export { http };
