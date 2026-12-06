/**
 * Реєстраційні номери (RN1/RN2): ручний номер, зміна номера з історією, анулювання, «почати з номера»,
 * наступний і останні номери журналів; E1 — перенесення черги приладу.
 */
import { http } from './http';
import { absoluteUrl } from './labApiService';

const data = p => p.then(r => r.data);

export default {
  reasons: () => data(http.get('/reg-number-reasons')),
  createEntry: body => data(http.post('/reg-entries', body)),
  changeNumber: (id, body) => data(http.put(`/reg-entries/${id}/number`, body)),
  history: id => data(http.get(`/reg-entries/${id}/number-history`)),
  annul: (id, reason) => data(http.post(`/reg-entries/${id}/annul`, { reason })),
  checkNumber: (journalId, params) => data(http.get(`/registration-journals/${journalId}/check-number`, { params })),
  nextNumber: journalId => data(http.get(`/registration-journals/${journalId}/next-number`)),
  startValue: (journalId, body) => data(http.post(`/registration-journals/${journalId}/start-value`, body)),
  lastNumbers: () => data(http.get('/registration-journals/last-numbers')),
  freedNumbers: (journalId, periodKey) => data(http.get(`/registration-journals/${journalId}/freed-numbers`, { params: { periodKey } })),
  orderRegistrations: orderId => data(http.get(`/orders/${orderId}/registrations`)),
  printUrl: (journalId, params) => absoluteUrl(`/registration-journals/${journalId}/print?${new URLSearchParams(params || {}).toString()}`),
  // E1: перенесення черги приладу, зміна приладу показника (зокрема в роботі й поза відповідністю)
  moveQueue: (analyzerId, body) => data(http.post(`/analyzers/${analyzerId}/move-queue`, body)),
  reassignTest: (orderTestId, body) => data(http.put(`/order-tests/${orderTestId}/analyzer`, body)),
  testCandidates: orderTestId => data(http.get(`/order-tests/${orderTestId}/analyzer-candidates`))
};
