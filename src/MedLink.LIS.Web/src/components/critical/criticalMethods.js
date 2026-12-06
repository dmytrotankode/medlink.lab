/** Способи сповіщення про критичне значення (lab_panic_call.method). */
import { tr as _tr } from '@/i18n';

export const CRITICAL_METHODS = ['PHONE', 'IN_PERSON', 'MIS', 'LIS', 'SMS', 'MESSENGER', 'OTHER'];

export function criticalMethodLabel (code) {
  return {
    PHONE: _tr('Телефон'),
    IN_PERSON: _tr('Особисто'),
    MIS: _tr('МІС'),
    LIS: _tr('У ЛІС'),
    SMS: 'SMS',
    MESSENGER: _tr('Telegram / Viber'),
    OTHER: _tr('Інше')
  }[code] || code;
}

export function criticalMethodOptions (allowed) {
  return CRITICAL_METHODS.filter(m => !allowed || allowed.includes(m)).map(m => ({ value: m, label: criticalMethodLabel(m) }));
}

export function recipientRoleOptions () {
  return [
    { value: 'ORDERING_DOCTOR', label: _tr('Лікар-ініціатор') },
    { value: 'DUTY_DOCTOR', label: _tr('Черговий лікар') },
    { value: 'DEPT_HEAD', label: _tr('Завідувач відділення') },
    { value: 'NURSE', label: _tr('Медсестра') },
    { value: 'OTHER', label: _tr('Інше') }
  ];
}
