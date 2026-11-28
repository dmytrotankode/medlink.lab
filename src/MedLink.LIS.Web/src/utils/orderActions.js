import { tr as _tr } from '@/i18n';
/**
 * Дії (переходи статусів) замовлення. Бекенд повертає `allowedActions: string[]` у DTO замовлення /
 * рядках worklist та `GET /orders/{id}/transitions`. Кнопки рендеряться для дій, на операцію яких профіль
 * має право (`rights.operationRights`); недозволені за статусом — вимкнені з підказкою. 403 ProblemDetails (українською) показується у сповіщенні.
 */
export const ORDER_ACTIONS = {
  COLLECT: { label: _tr('Забрати матеріал'), icon: 'colorize', color: 'teal-6', operation: 'OrderCollect', hint: _tr('Забір проб із чек-листом (медсестра пункту забору)') },
  RECEIVE: { label: _tr('Прийняти в лабораторії'), icon: 'inbox', color: 'cyan-7', operation: 'OrderReceive', hint: _tr('Прийом проб у лабораторії (бракераж)') },
  ENTER_RESULT: { label: _tr('Ввести результати'), icon: 'edit_note', color: 'primary', operation: 'OrderEnterResult', hint: _tr('Ручне введення результатів на робочому столі') },
  VERIFY: { label: _tr('Верифікувати'), icon: 'how_to_reg', color: 'green-8', operation: 'OrderVerify', hint: _tr('Медична верифікація результатів (лікар-лаборант)') },
  REJECT: { label: _tr('Відхилити пробу'), icon: 'block', color: 'negative', operation: 'OrderReject', hint: _tr('Бракераж проби з причиною та повторним замовленням') },
  RERUN: { label: _tr('Повторити тест'), icon: 'replay', color: 'purple-6', operation: 'OrderTestRerun', hint: _tr('Поставити тест у чергу повтору') },
  RELEASE: { label: _tr('Видати результати'), icon: 'verified', color: 'positive', operation: 'OrderRelease', hint: _tr('Видача бланка та сповіщення пацієнта') },
  CANCEL: { label: _tr('Скасувати замовлення'), icon: 'cancel', color: 'grey-7', operation: 'OrderCancel', hint: _tr('Скасування з причиною') },
  REOPEN: { label: _tr('Повернути в роботу'), icon: 'undo', color: 'orange-8', operation: 'OrderReopen', hint: _tr('Повторне відкриття з аудитом') }
};

export const ACTION_ORDER = ['COLLECT', 'RECEIVE', 'ENTER_RESULT', 'VERIFY', 'RERUN', 'REJECT', 'RELEASE', 'REOPEN', 'CANCEL'];

/** Витягує список дозволених дій із DTO або відповіді /transitions */
export function allowedActionsOf (dto) {
  if (!dto) return [];
  if (Array.isArray(dto)) return dto.map(a => (typeof a === 'string' ? a : a.action || a.code)).filter(Boolean);
  if (Array.isArray(dto.allowedActions)) return dto.allowedActions.map(a => (typeof a === 'string' ? a : a.action || a.code)).filter(Boolean);
  if (Array.isArray(dto.transitions)) return dto.transitions.map(t => (typeof t === 'string' ? t : t.action || t.code)).filter(Boolean);
  if (Array.isArray(dto.actions)) return dto.actions.map(a => (typeof a === 'string' ? a : a.action || a.code)).filter(Boolean);
  return null; // бекенд не повернув — визначаємо локально за статусом
}

/** Локальний fallback, якщо API не надає allowedActions (за статусами з контракту) */
export function fallbackActions (order) {
  if (!order) return [];
  const s = order.status;
  const map = {
    NEW: ['COLLECT', 'CANCEL'],
    COLLECTED: ['RECEIVE', 'REJECT', 'CANCEL'],
    IN_TRANSIT: ['RECEIVE', 'REJECT', 'CANCEL'],
    RECEIVED: ['ENTER_RESULT', 'REJECT', 'RERUN', 'CANCEL'],
    IN_PROGRESS: ['ENTER_RESULT', 'VERIFY', 'RERUN', 'REJECT', 'CANCEL'],
    COMPLETED: ['VERIFY', 'RELEASE', 'RERUN', 'REOPEN'],
    RELEASED: ['REOPEN'],
    CANCELLED: ['REOPEN'],
    REJECTED: ['REOPEN']
  };
  return map[s] || [];
}

export function resolveActions (order, transitions) {
  const fromTransitions = allowedActionsOf(transitions);
  if (fromTransitions && fromTransitions.length) return { actions: fromTransitions, source: 'api' };
  const fromDto = allowedActionsOf(order);
  if (fromDto) return { actions: fromDto, source: 'api' };
  return { actions: fallbackActions(order), source: 'local' };
}

/** Діалог обов'язкової причини (повернення в роботу тощо). Повертає текст причини або null, якщо користувач скасував. */
export function askReason ($q, title, message) {
  return new Promise(resolve => {
    $q.dialog({
      title,
      message,
      prompt: { model: '', type: 'textarea', label: _tr('Причина'), isValid: v => !!(v && v.trim()) },
      ok: { label: _tr('Підтвердити') },
      cancel: { label: _tr('Скасувати'), flat: true },
      persistent: true
    }).onOk(v => resolve((v || '').trim())).onCancel(() => resolve(null));
  });
}
