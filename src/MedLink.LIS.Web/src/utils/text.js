/** Підстановка параметрів {0}, {1} у шаблон рядка інтерфейсу (сторінки зайнятості ресурсів, маршрутів). */
export function tr (template, args) {
  return (args || []).reduce((text, value, i) => text.split('{' + i + '}').join(value), template);
}
