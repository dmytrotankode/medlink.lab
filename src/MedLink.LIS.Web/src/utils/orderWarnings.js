/** Попередження відповіді створення / доповнення замовлення (FR-GAP-054 стабільність і об'єм, FR-GAP-055 дублікати). */
export function orderWarningMessages (order) {
  if (!order) return [];
  const list = [];
  (order.duplicateWarnings || []).forEach(d => {
    list.push(d.message || `Дублікат: ${d.testCode} уже є в замовленні ${d.orderNumber || ''}`);
  });
  (order.warnings || []).forEach(w => list.push(w));
  return list;
}

export function notifyOrderWarnings (q, order) {
  orderWarningMessages(order).forEach(message => q.notify({ type: 'warning', message, timeout: 8000, multiLine: true }));
}
