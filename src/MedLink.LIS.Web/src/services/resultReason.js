/**
 * Причина виправлення/видалення результату (B3) і безпечна групова верифікація (A2).
 * Сервер вимагає причину сам (422 REASON_REQUIRED); тут лише питаємо користувача і повторюємо запит.
 */
import { Dialog, Notify } from 'quasar';
import { t } from '../i18n';
import ResultReasonDialog from '../components/results/ResultReasonDialog.vue';

export function isReasonRequired (e) {
  return !!(e && e.response && e.response.status === 422 && e.response.data && e.response.data.code === 'REASON_REQUIRED');
}

function cancelled () {
  const e = new Error(t('Results.Reason.Cancelled'));
  e.userMessage = e.message;
  e.cancelled = true;
  return e;
}

export function askReason (kind) {
  return new Promise(resolve => {
    let done = false;
    Dialog.create({ component: ResultReasonDialog, kind })
      .onOk(r => { done = true; resolve(r); })
      .onDismiss(() => { if (!done) resolve(null); });
  });
}

/** call(reason|null) → promise; при 422 REASON_REQUIRED питає причину і повторює. */
export async function withReason (call, kind) {
  try {
    return await call(null);
  } catch (e) {
    if (!isReasonRequired(e)) throw e;
    const reason = await askReason(kind);
    if (!reason) throw cancelled();
    return call(reason);
  }
}

/** Видалення: причину питаємо одразу (діалог причини є і підтвердженням). */
export async function requireReason (kind) {
  const reason = await askReason(kind);
  if (!reason) throw cancelled();
  return reason;
}

const ABNORMAL = ['LOW', 'HIGH', 'ABNORMAL'];

function describe (item) {
  return `${item.label || item.testCode}${item.value ? ' ' + item.value : ''} (${item.flag})`;
}

function confirmAbnormal (list) {
  return new Promise(resolve => {
    let done = false;
    Dialog.create({
      title: t('Results.Batch.ConfirmTitle'),
      message: t('Results.Batch.ConfirmMessage', { count: list.length, list: list.map(describe).join('; ') }),
      ok: { label: t('Results.Batch.ConfirmOk'), color: 'primary' },
      cancel: { label: t('common.cancel'), flat: true },
      persistent: true
    }).onOk(() => { done = true; resolve(true); }).onDismiss(() => { if (!done) resolve(false); });
  });
}

/**
 * Групова верифікація: відхилення L/H — лише після явного підтвердження переліку, критичні та виправлені — поштучно (сервер пропускає їх з причиною).
 * items: [{ id, label, value, flag }]. Повертає відповідь сервера або null, якщо лікар не підтвердив.
 */
export async function verifyGroup (api, items, comment) {
  const ids = items.map(i => i.id);
  const deviating = items.filter(i => ABNORMAL.includes(i.flag));
  let confirmed = [];
  if (deviating.length) {
    if (!(await confirmAbnormal(deviating))) return null;
    confirmed = deviating.map(i => i.id);
  }
  let res;
  try {
    res = await api.verifyBatch(ids, confirmed, comment);
  } catch (e) {
    const data = e && e.response && e.response.data;
    if (!(e.response && e.response.status === 409 && data && data.code === 'ABNORMAL_CONFIRM_REQUIRED')) throw e;
    const serverIds = (data.errors && data.errors.abnormalIds) || [];
    const list = items.filter(i => serverIds.includes(i.id));
    if (!(await confirmAbnormal(list.length ? list : items))) return null;
    res = await api.verifyBatch(ids, serverIds, comment);
  }
  const skipped = (res && res.skipped) || [];
  if (skipped.length) {
    const names = {};
    items.forEach(i => { names[i.id] = i.label || i.testCode; });
    Dialog.create({
      title: t('Results.Batch.ResultTitle', { verified: (res && res.verified) || 0, skipped: skipped.length }),
      message: skipped.map(s => `${names[s.id] || s.testCode || ''}: ${s.reason}`).join('\n'),
      style: 'white-space: pre-line',
      ok: { label: t('Common.Close'), flat: true }
    });
  } else {
    Notify.create({ type: 'positive', message: t('Results.Batch.Done', { verified: (res && res.verified) || ids.length }), timeout: 4000 });
  }
  return res;
}
