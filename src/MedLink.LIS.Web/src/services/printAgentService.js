import { tr as _tr } from '@/i18n';
/**
 * Локальний агент друку етикеток (вбудований у MedLink LabConnector на ПК лабораторії).
 * POST http://localhost:5088/print/zpl { zpl, printer: null | {host, port} | {name} }
 * POST http://localhost:5088/print/test
 * Налаштування принтера — з GET /settings/lab (labelPrinterHost / labelPrinterPort / labelPrinterName).
 */
import axios from 'axios';

export const PRINT_AGENT_URL = process.env.PRINT_AGENT_URL || 'http://localhost:5088';
export const AGENT_UNREACHABLE_MESSAGE = _tr('Агент друку не запущено на цьому ПК — встановіть MedLink LabConnector або надрукуйте SVG');

const agent = axios.create({ baseURL: PRINT_AGENT_URL, timeout: 4000, headers: { 'Content-Type': 'application/json' } });

export function printerFromSettings (lab) {
  if (!lab) return null;
  if (lab.labelPrinterHost) return { host: lab.labelPrinterHost, port: Number(lab.labelPrinterPort) || 9100 };
  if (lab.labelPrinterName) return { name: lab.labelPrinterName };
  return null;
}

export async function printZpl (zpl, printer = null) {
  try {
    const res = await agent.post('/print/zpl', { zpl, printer: printer || null });
    return res.data || { ok: true };
  } catch (e) {
    const err = new Error(e.response ? (e.response.data && (e.response.data.detail || e.response.data.title)) || _tr('Агент друку: HTTP {0}', [e.response.status]) : AGENT_UNREACHABLE_MESSAGE);
    err.agentUnreachable = !e.response;
    throw err;
  }
}

export async function printTest (printer = null) {
  try {
    const res = await agent.post('/print/test', { printer: printer || null });
    return res.data || { ok: true };
  } catch (e) {
    const err = new Error(e.response ? _tr('Агент друку: HTTP {0}', [e.response.status]) : AGENT_UNREACHABLE_MESSAGE);
    err.agentUnreachable = !e.response;
    throw err;
  }
}

export async function agentStatus () {
  try {
    const res = await agent.get('/status.json', { timeout: 2500 });
    return { online: true, data: res.data };
  } catch (e) {
    return { online: false };
  }
}

/** Екранування тексту для вставки в HTML. */
export function escapeHtml (v) {
  return String(v === null || v === undefined ? '' : v)
    .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');
}

/** SVG штрихкоду/QR від сервера: лише елемент <svg> без скриптів і обробників подій. */
export function safeSvg (svg) {
  const s = String(svg || '').trim();
  if (!/^<svg[\s>]/i.test(s) || /<script|on\w+\s*=|javascript:|<foreignObject/i.test(s)) return '';
  return s;
}

/** Друк листа направлення (Code128 + QR) з GET orders/{id}/referral-sheet. */
export function printReferralSheet (sheet) {
  const w = window.open('', '_blank', 'width=820,height=900');
  if (!w || !sheet) return false;
  const tubes = (sheet.tubes || []).map(t => `
    <tr><td><span class="dot" style="background:${/^#[0-9a-f]{3,8}$/i.test(t.tubeColor || '') ? t.tubeColor : '#ccc'}"></span>${escapeHtml(t.tube)}</td>
      <td>${escapeHtml((t.testCodes || []).join(', '))}</td><td class="bc">${safeSvg(t.svg)}<div class="code">${escapeHtml(t.printedCode)}</div></td></tr>`).join('');
  w.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>${escapeHtml(_tr('Лист направлення'))} ${escapeHtml(sheet.orderNumber)}</title>
    <style>
      body { font-family: Arial, sans-serif; font-size: 12px; margin: 16mm; }
      .head { display: flex; justify-content: space-between; align-items: flex-start; }
      .head h2 { margin: 0 0 4px; }
      table { border-collapse: collapse; width: 100%; margin-top: 12px; }
      td, th { border: 1px solid #999; padding: 6px; vertical-align: middle; text-align: left; }
      .bc svg { height: 12mm; max-width: 60mm; }
      .code { font-family: Consolas, monospace; letter-spacing: .08em; }
      .dot { display: inline-block; width: 10px; height: 10px; border-radius: 50%; margin-right: 6px; border: 1px solid #666; }
      .cito { color: #c62828; font-weight: 700; }
    </style></head><body>
    <div class="head">
      <div>
        <h2>${escapeHtml(_tr('Лист направлення'))} № ${escapeHtml(sheet.orderNumber)}${sheet.isUrgentCito ? ' <span class="cito">CITO</span>' : ''}</h2>
        <div>${escapeHtml(sheet.patientName)}</div>
        <div>${sheet.orderDatetime ? escapeHtml(new Date(sheet.orderDatetime).toLocaleString('uk-UA')) : ''}</div>
        <div class="bc" style="margin-top:8px">${safeSvg(sheet.orderBarcodeSvg)}</div>
      </div>
      <div>${safeSvg(sheet.qrSvg)}</div>
    </div>
    <table><tr><th>${escapeHtml(_tr('Пробірка'))}</th><th>${escapeHtml(_tr('Показники'))}</th><th>${escapeHtml(_tr('Штрихкод'))}</th></tr>${tubes}</table>
    <script>window.onload=function(){window.print();}<\/script></body></html>`);
  w.document.close();
  return true;
}

/** Друк SVG-етикетки через вікно браузера (fallback) */
export function printLabelsSvg (labels) {
  const w = window.open('', '_blank', 'width=420,height=600');
  if (!w) return false;
  // Текстові поля екрануються; SVG штрихкоду формує сервер ЛІС (Code128), тому вставляється як розмітка
  const items = labels.map(l => `
    <div class="sticker">
      <div class="row"><b>${escapeHtml(l.patientName)}</b><span>${l.collectedAt ? escapeHtml(new Date(l.collectedAt).toLocaleString('uk-UA')) : ''}</span></div>
      <div class="row small"><span>${l.orderNumber ? '№ ' + escapeHtml(l.orderNumber) : ''}</span><span>${escapeHtml((l.tube && (l.tube.name || l.tube)) || l.tubeName)}</span></div>
      <div class="bc">${safeSvg(l.svg)}</div>
      <div class="row"><span class="code">${escapeHtml(l.barcode)}</span><span class="small">MedLink LIS</span></div>
    </div>`).join('');
  w.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>Етикетки</title>
    <style>
      @page { size: 40mm 25mm; margin: 0; }
      body { margin: 0; font-family: Consolas, monospace; }
      .sticker { width: 40mm; height: 25mm; padding: 1.5mm 2mm; box-sizing: border-box; page-break-after: always; display: flex; flex-direction: column; justify-content: space-between; }
      .row { display: flex; justify-content: space-between; font-size: 8pt; }
      .small { font-size: 7pt; }
      .code { font-size: 12pt; font-weight: 700; letter-spacing: .1em; }
      .bc svg { width: 100%; height: 9mm; }
    </style></head><body>${items}<script>window.onload=function(){window.print();}<\/script></body></html>`);
  w.document.close();
  return true;
}
