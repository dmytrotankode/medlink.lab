/**
 * Політика верифікації й автоверифікації (рішення 1 наради з ХОКЛ, docs/API_CONTRACT.md «Політика верифікації»).
 */
import { http } from './http';

const data = p => p.then(r => r.data);

export default {
  getVerificationSettings: () => data(http.get('/settings/verification')),
  saveVerificationSettings: body => data(http.put('/settings/verification', body)),
  /** Верифікувати направлення однією дією: items — [{ orderTestId, reviewed, comment }]. */
  verifyOrder: (orderId, body) => data(http.post(`/orders/${orderId}/verify`, body)),
  recheck: orderTestIds => data(http.post('/worklist/autoverify', { orderTestIds }))
};
