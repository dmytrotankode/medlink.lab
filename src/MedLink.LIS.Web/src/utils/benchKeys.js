// Карта клавіш робочого столу й верифікації (рішення 4.6). Дії визначаються за event.code,
// тому однаково працюють в українській і англійській розкладці.
// zone: 'queue' | 'grid' | 'input' (фокус у полі вводу) ; role: 'tech' | 'doctor'.

export function benchKeyAction (e, zone, role) {
  const c = e.code;
  const ctrl = e.ctrlKey || e.metaKey;
  const alt = e.altKey;
  const shift = e.shiftKey;
  // глобальні
  if (c === 'F1') return 'help';
  if (c === 'F6') return shift ? 'focusQueue' : (zone === 'queue' ? 'focusGrid' : 'focusQueue');
  if (ctrl && c === 'KeyK') return 'search';
  if (alt && c === 'ArrowDown') return 'nextOrder';
  if (alt && c === 'ArrowUp') return 'prevOrder';
  if (ctrl && c === 'ArrowDown') return 'nextActionOrder';
  if (alt && c === 'KeyC') return 'oldestCito';
  if (ctrl && (c === 'Enter' || c === 'NumpadEnter')) return role === 'doctor' ? 'verifyOrder' : 'handoff';
  if (zone === 'input') return null; // у полі решту клавіш обробляє саме поле
  if (c === 'Slash' && !ctrl && !alt) return 'search';
  if (zone === 'queue') {
    if (c === 'ArrowDown') return 'queueDown';
    if (c === 'ArrowUp') return 'queueUp';
    if (c === 'Home') return 'queueFirst';
    if (c === 'End') return 'queueLast';
    if (c === 'Enter' || c === 'NumpadEnter' || c === 'ArrowRight') return 'focusGrid';
    return null;
  }
  if (zone === 'grid') {
    if (alt && c === 'KeyR') return 'rerun';
    if (alt && c === 'KeyH') return 'history';
    if (alt && c === 'KeyM') return 'comment';
    if (alt && c === 'KeyN' && role === 'doctor') return 'nextUnreviewed';
    if (alt && c === 'KeyB' && role === 'doctor') return 'returnToBench';
    if (ctrl && c === 'KeyO') return 'openOrder';
    if (alt || ctrl) return null;
    if (c === 'ArrowDown') return 'rowDown';
    if (c === 'ArrowUp') return 'rowUp';
    if (c === 'ArrowRight') return 'expand';
    if (c === 'ArrowLeft') return 'collapse';
    if (c === 'Enter' || c === 'NumpadEnter' || c === 'F2') return 'edit';
    if (c === 'Escape') return 'escape';
    if (c === 'Space') return role === 'doctor' ? 'review' : 'select';
    if (c === 'F9' && role === 'doctor') return 'verifyRow';
    if (c === 'Delete' && role !== 'doctor') return 'delete';
    if (role !== 'doctor' && (/^Digit\d$/.test(c) || /^Numpad\d$/.test(c) || c === 'Minus' || c === 'NumpadSubtract' || c === 'Comma' || c === 'Period' || c === 'NumpadDecimal')) return 'typeStart';
  }
  return null;
}

/** Довідка F1: зона, клавіші, дія — для оверлею */
export const KEYMAP = [
  { zone: 'Глобально', keys: 'Скан штрихкоду', action: 'Знайти направлення пробірки, курсор у перше порожнє поле' },
  { zone: 'Глобально', keys: 'Ctrl+K або /', action: 'Пошук' },
  { zone: 'Глобально', keys: 'F6', action: 'Черга ↔ таблиця' },
  { zone: 'Глобально', keys: 'Alt+↓ / Alt+↑', action: 'Наступне / попереднє направлення' },
  { zone: 'Глобально', keys: 'Ctrl+↓', action: 'Наступне направлення, що потребує дії' },
  { zone: 'Глобально', keys: 'Alt+C', action: 'Найстаріше CITO' },
  { zone: 'Черга', keys: '↑ / ↓, Home / End', action: 'Вибір направлення' },
  { zone: 'Черга', keys: 'Enter або →', action: 'До таблиці показників' },
  { zone: 'Таблиця', keys: '↑ / ↓', action: 'Рядок' },
  { zone: 'Таблиця', keys: 'Цифра, мінус, кома', action: 'Почати введення значення' },
  { zone: 'Таблиця', keys: 'Enter або F2', action: 'Редагувати значення' },
  { zone: 'Таблиця', keys: 'Enter (у полі)', action: 'Зберегти й до наступного порожнього' },
  { zone: 'Таблиця', keys: 'Tab / Shift+Tab (у полі)', action: 'Зберегти й до наступного / попереднього рядка' },
  { zone: 'Таблиця', keys: 'Esc', action: 'Скасувати введення; ще раз — до черги' },
  { zone: 'Таблиця', keys: '→ / ←', action: 'Розгорнути / згорнути деталі й історію' },
  { zone: 'Таблиця', keys: 'Пробіл', action: 'Лаборант — вибрати рядок; лікар — «Переглянуто»' },
  { zone: 'Таблиця', keys: 'F9', action: 'Лікар — верифікувати показник' },
  { zone: 'Таблиця', keys: 'Alt+R', action: 'Повтор' },
  { zone: 'Таблиця', keys: 'Alt+H', action: 'Історія показника' },
  { zone: 'Таблиця', keys: 'Alt+N', action: 'Лікар — наступний непереглянутий' },
  { zone: 'Таблиця', keys: 'Ctrl+O', action: 'Картка направлення' },
  { zone: 'Таблиця', keys: 'Delete', action: 'Видалити результат (з причиною)' },
  { zone: 'Таблиця', keys: 'Ctrl+Enter', action: 'Лікар — верифікувати направлення' }
];
