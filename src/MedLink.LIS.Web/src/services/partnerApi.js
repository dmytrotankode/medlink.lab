import axios from 'axios';
import { API_BASE } from './http';

const http = axios.create({ baseURL: API_BASE, timeout: 30000, headers: { Accept: 'application/json' } });

const KEY = 'medlink.lis.partnerKey';
export const PARTNER_HEADER = 'X-MedLink-Partner-Key';

export function partnerKey () {
  try { return window.sessionStorage.getItem(KEY) || null; } catch (e) { return null; }
}
export function rememberPartnerKey (key) {
  try { if (key) window.sessionStorage.setItem(KEY, key.trim()); else window.sessionStorage.removeItem(KEY); } catch (e) { return; }
}

const cfg = (extra = {}) => ({ ...extra, headers: { ...(extra.headers || {}), [PARTNER_HEADER]: partnerKey() || '' } });
const data = p => p.then(r => r.data);

async function openBlob (url, fileName) {
  const r = await http.get(url, cfg({ responseType: 'blob' }));
  const blobUrl = window.URL.createObjectURL(r.data);
  const w = window.open(blobUrl, '_blank');
  if (!w) { const a = document.createElement('a'); a.href = blobUrl; a.download = fileName; a.click(); }
  setTimeout(() => window.URL.revokeObjectURL(blobUrl), 60000);
}

export default {
  me: () => data(http.get('/partner/me', cfg())),
  orders: (params = {}) => data(http.get('/partner/orders', cfg({ params }))),
  order: id => data(http.get(`/partner/orders/${id}`, cfg())),
  critical: (days = 7) => data(http.get('/partner/critical', cfg({ params: { days } }))),
  catalog: () => data(http.get('/partner/catalog', cfg())),
  createOrder: body => data(http.post('/partner/orders', body, cfg())),
  labels: id => data(http.get(`/partner/orders/${id}/labels`, cfg())),
  invoices: () => data(http.get('/partner/invoices', cfg())),
  openReport: (id, number) => openBlob(`/partner/orders/${id}/report.pdf`, `results-${number || id}.pdf`),
  openInvoice: (id, number) => openBlob(`/partner/invoices/${id}/print`, `act-${number || id}.html`)
};
