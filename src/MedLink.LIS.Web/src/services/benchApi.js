// Черга направлень робочого столу й верифікації (рішення 4.8, WS1). Окремий файл, щоб не змінювати labApiService.js.
import { http } from './http';

const data = p => p.then(r => r.data);
const clean = params => {
  const out = {};
  Object.keys(params || {}).forEach(k => { const v = params[k]; if (v !== null && v !== undefined && v !== '' && !(Array.isArray(v) && !v.length)) out[k] = Array.isArray(v) ? v.join(',') : v; });
  return out;
};

export const benchApi = {
  ordersQueue: params => data(http.get('/worklist/orders', { params: clean(params) })),
  orderDetail: orderId => data(http.get(`/worklist/orders/${encodeURIComponent(orderId)}`)),
  byBarcode: barcode => data(http.get(`/worklist/by-barcode/${encodeURIComponent(barcode)}`))
};

export default benchApi;
