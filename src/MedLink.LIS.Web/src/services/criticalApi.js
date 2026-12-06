/**
 * Критичні значення: налаштування сповіщення, запис сповіщення лікаря, журнал (рішення 2 наради з ХОКЛ).
 */
import { http } from './http';

const data = p => p.then(r => r.data);
const clean = params => {
  const out = {};
  Object.keys(params || {}).forEach(k => { const v = params[k]; if (v !== null && v !== undefined && v !== '') out[k] = v; });
  return out;
};

export default {
  getCriticalSettings: () => data(http.get('/settings/critical')),
  saveCriticalSettings: body => data(http.put('/settings/critical', body)),
  recordNotice: body => data(http.post('/critical-notifications', body)),
  journal: params => data(http.get('/critical-notifications/journal', { params: clean(params) }))
};
