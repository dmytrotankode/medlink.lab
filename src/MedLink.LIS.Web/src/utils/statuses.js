import { tr as _tr } from '@/i18n';
/**
 * Словники статусів, прапорців та ролей (docs/API_CONTRACT.md розділ 1, ТЗ розділ 8).
 * Кожен запис: { label, color, icon?, textColor? } — color у термінах Quasar.
 */

export const ORDER_STATUS = {
  NEW: { label: _tr('Нове'), color: 'blue-7', icon: 'fiber_new' },
  COLLECTED: { label: _tr('Забрано'), color: 'teal-6', icon: 'colorize' },
  IN_TRANSIT: { label: _tr('У дорозі'), color: 'indigo-5', icon: 'local_shipping' },
  RECEIVED: { label: _tr('Прийнято'), color: 'cyan-7', icon: 'inbox' },
  IN_PROGRESS: { label: _tr('У роботі'), color: 'orange-7', icon: 'science' },
  PARTIALLY_COMPLETED: { label: _tr('Частково видано'), color: 'lime-8', icon: 'donut_large' },
  COMPLETED: { label: _tr('Виконано'), color: 'light-green-7', icon: 'task_alt' },
  RELEASED: { label: _tr('Видано'), color: 'positive', icon: 'verified' },
  CANCELLED: { label: _tr('Скасовано'), color: 'grey-6', icon: 'cancel' },
  REJECTED: { label: _tr('Відхилено'), color: 'negative', icon: 'block' }
};

export const ORDER_STATUS_FLOW = ['NEW', 'COLLECTED', 'IN_TRANSIT', 'RECEIVED', 'IN_PROGRESS', 'COMPLETED', 'RELEASED'];

export const LAB_SECTIONS = [_tr('Біохімія'), _tr('Гематологія'), _tr('Імунохімія'), _tr('Коагулологія'), _tr('Сеча'), _tr('Мікробіологія'), _tr('Патогістологія'), _tr('Цитологія')];

export const DERIVATION_TYPES = [
  { value: 'ALIQUOT', label: _tr('Аліквота'), icon: 'water_drop' },
  { value: 'CASSETTE', label: _tr('Касета'), icon: 'inventory_2' },
  { value: 'BLOCK', label: _tr('Блок'), icon: 'view_in_ar' },
  { value: 'SLIDE', label: _tr('Скло'), icon: 'crop_7_5' },
  { value: 'PLATE', label: _tr('Чашка'), icon: 'album' }
];

export const SAMPLE_STATUS = {
  PENDING: { label: _tr('Очікує забору'), color: 'grey-6', icon: 'hourglass_empty' },
  COLLECTED: { label: _tr('Забрано'), color: 'teal-6', icon: 'colorize' },
  IN_TRANSIT: { label: _tr('У дорозі'), color: 'indigo-5', icon: 'local_shipping' },
  RECEIVED: { label: _tr('Прийнято'), color: 'cyan-7', icon: 'inbox' },
  PROCESSING: { label: _tr('В обробці'), color: 'orange-7', icon: 'science' },
  STORED: { label: _tr('В архіві'), color: 'blue-grey-6', icon: 'ac_unit' },
  DISPOSED: { label: _tr('Утилізовано'), color: 'grey-8', icon: 'delete' },
  REJECTED: { label: _tr('Відбраковано'), color: 'negative', icon: 'block' }
};

export const TEST_STATUS = {
  PENDING: { label: _tr('Очікує'), color: 'grey-6', icon: 'hourglass_empty' },
  IN_ANALYSIS: { label: _tr('В аналізі'), color: 'orange-7', icon: 'science' },
  RESULTED: { label: _tr('Є результат'), color: 'blue-7', icon: 'edit_note' },
  NEEDS_REVIEW: { label: _tr('Очікує лікаря'), color: 'warning', textColor: 'dark', icon: 'rate_review' },
  AUTO_VERIFIED: { label: _tr('Автоверифіковано'), color: 'positive', icon: 'verified' },
  VERIFIED: { label: _tr('Верифіковано'), color: 'green-9', icon: 'how_to_reg' },
  REJECTED: { label: _tr('Відхилено'), color: 'negative', icon: 'block' },
  RERUN: { label: _tr('Повтор'), color: 'purple-6', icon: 'replay' }
};

export const FLAG = {
  NORMAL: { label: _tr('Норма'), color: 'positive', short: 'N', css: 'val-normal' },
  LOW: { label: _tr('Нижче норми'), color: 'warning', textColor: 'dark', short: 'L', css: 'val-abnormal' },
  HIGH: { label: _tr('Вище норми'), color: 'warning', textColor: 'dark', short: 'H', css: 'val-abnormal' },
  CRIT_LOW: { label: _tr('Критично низько'), color: 'negative', short: 'LL', css: 'val-critical' },
  CRIT_HIGH: { label: _tr('Критично високо'), color: 'negative', short: 'HH', css: 'val-critical' },
  ABNORMAL: { label: _tr('Патологія'), color: 'orange-8', short: 'A', css: 'val-abnormal' },
  NONE: { label: _tr('Не введено'), color: 'grey-5', short: '—', css: 'val-empty' }
};

export const MANIFEST_STATUS = {
  DISPATCHED: { label: _tr('Відправлено'), color: 'indigo-5', icon: 'local_shipping' },
  RECEIVED: { label: _tr('Прийнято'), color: 'positive', icon: 'inbox' },
  PARTIAL: { label: _tr('Частково'), color: 'warning', textColor: 'dark', icon: 'rule' },
  CANCELLED: { label: _tr('Скасовано'), color: 'grey-6', icon: 'cancel' }
};

export const CONTAINER_STATUS = {
  FREE: { label: _tr('Порожній'), color: 'grey-6', icon: 'inventory_2' },
  PACKING: { label: _tr('Укладається'), color: 'blue-7', icon: 'move_to_inbox' },
  SEALED: { label: _tr('Запечатано'), color: 'deep-purple-5', icon: 'lock' },
  IN_TRANSIT: { label: _tr('У дорозі'), color: 'indigo-5', icon: 'local_shipping' },
  RECEIVED: { label: _tr('Прийнято'), color: 'positive', icon: 'inbox' },
  RETURNED: { label: _tr('Повернуто'), color: 'blue-grey-6', icon: 'keyboard_return' },
  LOST: { label: _tr('Втрачено'), color: 'negative', icon: 'report' }
};

export const CONNECTOR_STATUS = {
  PENDING: { label: _tr('Очікує реєстрації'), color: 'grey-6', icon: 'hourglass_empty' },
  ACTIVE: { label: _tr('Активний'), color: 'positive', icon: 'wifi' },
  OFFLINE: { label: _tr('Офлайн'), color: 'negative', icon: 'wifi_off' },
  DISABLED: { label: _tr('Вимкнено'), color: 'grey-8', icon: 'power_off' }
};

export const BATCH_STATUS = {
  OPEN: { label: _tr('Відкритий'), color: 'blue-7' },
  SENT: { label: _tr('Надіслано'), color: 'orange-7' },
  COMPLETED: { label: _tr('Завершено'), color: 'positive' }
};

export const QC_STATUS = {
  OK: { label: _tr('У контролі'), color: 'positive' },
  WARNING: { label: _tr('Попередження'), color: 'warning', textColor: 'dark' },
  LOCKOUT: { label: _tr('Блокування ВКЯ'), color: 'negative' }
};

// статуси посіву — як у машині станів сервера (LisStateMachine.CultureRules)
export const CULTURE_STATUS = {
  INCUBATING: { label: _tr('Інкубація'), color: 'orange-7' },
  PRELIMINARY: { label: _tr('Попередній результат'), color: 'deep-orange-6' },
  ISOLATED: { label: _tr('Ізоляти виділено'), color: 'purple-6' },
  COMPLETED: { label: _tr('Завершено'), color: 'green-9' }
};

export const ROLE = {
  LAB_ADMIN: _tr('Адміністратор лабораторії'),
  LAB_DOCTOR: _tr('Лікар-лаборант'),
  PATHOLOGIST: _tr('Лікар-патологоанатом'),
  LAB_TECHNICIAN: _tr('Лаборант'),
  HISTOTECHNICIAN: _tr('Лаборант-гістолог'),
  PHLEBOTOMIST: _tr('Медсестра пункту забору'),
  SENIOR_NURSE: _tr('Старша медсестра'),
  COURIER: _tr('Кур\'єр'),
  LOGISTICS_MAN: _tr('Логіст'),
  REGISTRAR: _tr('Реєстратор'),
  PATHOLOGY_REGISTRAR: _tr('Реєстратор прийому патоморфології'),
  FINANCIER: _tr('Фінансист'),
  LAB_HEAD: _tr('Завідувач лабораторії'),
  QUALITY_MANAGER: _tr('Менеджер якості'),
  BACTERIOLOGIST: _tr('Лікар-бактеріолог'),
  AUDITOR: _tr('Аудитор')
};

export function roleLabels (roles) {
  return (roles || []).map(r => ROLE[r] || r).join(', ');
}

export const LAYER_TYPE = {
  BASELINE: { label: _tr('Базова'), color: 'grey-7', priority: 10 },
  DEMOGRAPHIC: { label: _tr('Демографічна (стать/вік)'), color: 'blue-7', priority: 40 },
  CLINICAL_ICD10: { label: _tr('Клінічна (МКХ-10)'), color: 'purple-6', priority: 60 },
  MENSTRUAL_PHASE: { label: _tr('Фаза циклу'), color: 'pink-5', priority: 80 },
  PREGNANCY: { label: _tr('Вагітність'), color: 'deep-orange-6', priority: 100 }
};

export const MENSTRUAL_PHASES = [
  { value: 'FOLLICULAR', label: _tr('Фолікулярна') },
  { value: 'OVULATION', label: _tr('Овуляторна') },
  { value: 'LUTEAL', label: _tr('Лютеїнова') },
  { value: 'MENOPAUSE', label: _tr('Менопауза') }
];

export const AGE_UNITS = [
  { value: 'DAYS', label: _tr('днів') },
  { value: 'MONTHS', label: _tr('місяців') },
  { value: 'YEARS', label: _tr('років') }
];

// Категорія показника в довіднику — код (BIOCHEM, HEMATOLOGY…); на екрані — назва. Профілі МІС мають категорію текстом — вона лишається як є.
export const TEST_CATEGORY = {
  BIOCHEM: _tr('Біохімія'),
  CLINICAL_BIOCHEM: _tr('Біохімія'),
  HEMATOLOGY: _tr('Гематологія'),
  IMMUNO: _tr('Імунологія'),
  COAG: _tr('Коагулологія'),
  URINE: _tr('Аналіз сечі'),
  URINALYSIS: _tr('Аналіз сечі'),
  MICROBIOLOGY: _tr('Мікробіологія'),
  MICRO: _tr('Мікробіологія'),
  CYTOLOGY: _tr('Цитологія'),
  PATHOLOGY: _tr('Патоморфологія'),
  BLOODGAS: _tr('Гази крові'),
  GENETICS: _tr('Генетика'),
  OTHER: _tr('Інше')
};

export function categoryLabel (category) {
  return (category && TEST_CATEGORY[category]) || category || '';
}

export const EXCH_TYPES = ['ASTM', 'ASTM_ASK', 'ASTM2', 'HL7', 'TEXT', 'HUMA5L', 'UC1000', 'CYAN', 'JUNIOR', 'IRIS', 'RAPID', 'FUJI', 'TXT'];
export const ANALYZER_CATEGORIES = [
  { value: 'HEMATOLOGY', label: _tr('Гематологія') },
  { value: 'BIOCHEM', label: _tr('Біохімія') },
  { value: 'IMMUNO', label: _tr('Імунологія') },
  { value: 'COAG', label: _tr('Коагулологія') },
  { value: 'URINE', label: _tr('Аналіз сечі') },
  { value: 'BLOODGAS', label: _tr('Гази крові') },
  { value: 'OTHER', label: _tr('Інше') }
];

export const WESTGARD_RULES = [
  { code: '1_2s', label: '1₂s', kind: 'warning', description: _tr('Одна точка за межами ±2SD — попередження') },
  { code: '1_3s', label: '1₃s', kind: 'rejection', description: _tr('Одна точка за межами ±3SD — випадкова помилка') },
  { code: '2_2s', label: '2₂s', kind: 'rejection', description: _tr('Дві поспіль за межами 2SD по один бік — систематична помилка') },
  { code: 'R_4s', label: 'R₄s', kind: 'rejection', description: _tr('Різниця двох поспіль понад 4SD — випадкова помилка') },
  { code: '4_1s', label: '4₁s', kind: 'rejection', description: _tr('Чотири поспіль за межами 1SD по один бік — зсув тренду') },
  { code: '10_x', label: '10ₓ', kind: 'rejection', description: _tr('Десять поспіль по один бік від середнього — зсув середнього') }
];

export const QC_LEVELS = [
  { value: 'LEVEL_1_LOW', label: _tr('Рівень 1 (Low)') },
  { value: 'LEVEL_2_NORMAL', label: _tr('Рівень 2 (Normal)') },
  { value: 'LEVEL_3_HIGH', label: _tr('Рівень 3 (High)') }
];

/** Статуси е-направлення в ЕСОЗ (значення як у ЦБД, нижній регістр). */
export const REFERRAL_EHEALTH_STATUS = {
  new: _tr('Нове'),
  active: _tr('Активне'),
  completed: _tr('Погашене'),
  used: _tr('Використане'),
  cancelled: _tr('Скасоване'),
  expired: _tr('Прострочене'),
  entered_in_error: _tr('Внесене помилково'),
  suspended: _tr('Призупинене')
};

export function referralEhealthStatusLabel (code) {
  if (!code) return '—';
  return REFERRAL_EHEALTH_STATUS[String(code).toLowerCase()] || codeLabel(code);
}

/**
 * Загальний словник службових кодів статусів, що можуть прийти з API без людської назви.
 * Використовується як запасний варіант: спершу — словник конкретної сутності.
 */
export const CODE_LABELS = {
  NEW: _tr('Нове'),
  DRAFT: _tr('Чернетка'),
  REGISTERED: _tr('Зареєстровано'),
  ACCEPTED: _tr('Прийнято'),
  RECEIVED: _tr('Прийнято'),
  IN_PROGRESS: _tr('У роботі'),
  IN_WORK: _tr('У роботі'),
  PROCESSING: _tr('В обробці'),
  PENDING: _tr('Очікує'),
  WAITING: _tr('Очікує'),
  OPEN: _tr('Відкрито'),
  CLOSED: _tr('Закрито'),
  DONE: _tr('Виконано'),
  COMPLETED: _tr('Виконано'),
  FINISHED: _tr('Завершено'),
  RELEASED: _tr('Видано'),
  APPROVED: _tr('Затверджено'),
  VERIFIED: _tr('Верифіковано'),
  SIGNED: _tr('Підписано'),
  SENT: _tr('Надіслано'),
  DELIVERED: _tr('Доставлено'),
  FAILED: _tr('Помилка'),
  ERROR: _tr('Помилка'),
  CANCELLED: _tr('Скасовано'),
  CANCELED: _tr('Скасовано'),
  REJECTED: _tr('Відхилено'),
  ACTIVE: _tr('Активний'),
  INACTIVE: _tr('Неактивний'),
  ARCHIVED: _tr('В архіві'),
  EXPIRED: _tr('Прострочено'),
  ISOLATED: _tr('Виділено'),
  IDENTIFIED: _tr('Ідентифіковано'),
  INCUBATING: _tr('Інкубація'),
  GROWTH: _tr('Є ріст'),
  NO_GROWTH: _tr('Росту немає'),
  RESOLVED: _tr('Вирішено'),
  LOCKOUT: _tr('Блокування ВКЯ'),
  ONLINE: _tr('На зв\'язку'),
  OFFLINE: _tr('Немає зв\'язку'),
  OK: _tr('Норма'),
  WARNING: _tr('Попередження'),
  CRITICAL: _tr('Критично')
};

/** Людська назва службового коду статусу; невідомий код показується як є. */
export function codeLabel (code, map) {
  if (code == null || code === '') return '—';
  if (map && map[code]) return map[code].label || map[code];
  return CODE_LABELS[String(code).toUpperCase()] || code;
}

export function statusMeta (map, value) {
  return (map && map[value]) || { label: value ? codeLabel(value) : '—', color: 'grey-6' };
}

/** Клас рядка черги за ТЗ 8.1 */
export function orderRowClass (order) {
  if (!order) return '';
  const cls = [];
  if (order.isUrgentCito) cls.push('row-status--cito');
  if (order.status === 'RELEASED' || order.status === 'COMPLETED') cls.push('row-status--closed');
  else if (order.status === 'REJECTED') cls.push('row-status--rejected');
  else if (order.status === 'CANCELLED') cls.push('row-status--cancelled');
  else if (order.dueAt && new Date(order.dueAt) < new Date()) cls.push('row-status--overdue');
  return cls.join(' ');
}

export function flagMeta (flag) {
  return FLAG[flag] || FLAG.NONE;
}

export function isCritical (flag) {
  return flag === 'CRIT_LOW' || flag === 'CRIT_HIGH';
}

export function toOptions (map) {
  return Object.keys(map).map(k => ({ value: k, label: map[k].label }));
}

// Причини окремої пробірки (FR-PRE-004, коди TubePlanReasons API)
export const TUBE_PLAN_REASONS = {
  SEPARATE_REQUIRED: _tr('Тест потребує окремої пробірки'),
  VOLUME_SPLIT: _tr('Розділено: перевищено корисний об’єм пробірки'),
  TEST_LIMIT_SPLIT: _tr('Розділено: перевищено ліміт тестів на пробірку'),
  COMPATIBILITY_GROUP: _tr('Окрема група сумісності тестів'),
  OVER_CAPACITY: _tr('Тест потребує більше матеріалу, ніж вміщує тара')
};
