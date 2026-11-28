import { tr as _tr } from '@/i18n';
import { getOperationAccessLevel } from '../services/securityService';

export const RIGHT_HINT = _tr('Недоступно для вашого профілю');
export const VERIFY_HINT = _tr('Верифікує лише лікар-лаборант (або адміністратор лабораторії)');

export const ENTER_OPERATION = 'OrderTestEnterResult';
export const EDIT_OPERATION = 'OrderTestEditResult';
export const VERIFY_OPERATION = 'OrderTestVerify';
export const REJECT_OPERATION = 'OrderTestReject';
export const RERUN_OPERATION = 'OrderTestRerun';
export const DELETE_OPERATION = 'OrderTestDeleteResult';
export const CALL_OPERATION = 'PanicCallCreate';
export const CALL_EDIT_OPERATION = 'PanicCallUpdate';
export const CALL_DELETE_OPERATION = 'PanicCallDelete';
export const AUTOVERIFY_OPERATION = 'ResultsAutoVerify';

const ENTER_ORDER_STATUSES = ['RECEIVED', 'IN_PROGRESS', 'PARTIALLY_COMPLETED'];
const NOT_RECEIVED = ['NEW', 'COLLECTED', 'IN_TRANSIT'];

export function allows (rights, operation) {
  return !rights || getOperationAccessLevel(rights, operation) > 0;
}

export function rightBlockReason (rights, operation) {
  return allows(rights, operation) ? '' : RIGHT_HINT;
}

export function canVerify (rights, roles, clinic) {
  if (allows(rights, VERIFY_OPERATION)) return true;
  return (roles || []).includes('LAB_TECHNICIAN') && !!clinic && clinic.requireDoctorVerification === false;
}

export function verifyBlockReason (rights, roles, clinic) {
  return canVerify(rights, roles, clinic) ? '' : VERIFY_HINT;
}

export function enterOperation (row) {
  return row && ['RESULTED', 'NEEDS_REVIEW'].includes(row.status) ? EDIT_OPERATION : ENTER_OPERATION;
}

export function enterBlockReason (row, rights) {
  const byRight = rightBlockReason(rights, enterOperation(row));
  if (byRight) return byRight;
  if (row && row.isCalculated) return _tr('Розрахунковий показник обчислюється автоматично за формулою — введіть вхідні показники');
  const st = row && row.orderStatus;
  if (!st || ENTER_ORDER_STATUSES.includes(st)) return '';
  if (NOT_RECEIVED.includes(st)) return _tr('Направлення {0} ще не прийнято в лабораторії. Спершу відмітьте забір і прийом проби, потім вводьте результат', [row.orderNumber || '']).replace('  ', ' ');
  if (st === 'COMPLETED' || st === 'RELEASED') return _tr('Направлення вже виконано. Для зміни поверніть його в роботу в картці направлення');
  return _tr('Для цього направлення введення результатів неможливе');
}

export function resultRulesContext (store) {
  return {
    rights: store.state.context.rights,
    roles: store.getters['context/currentRoles'],
    clinic: store.state.context.clinic
  };
}
