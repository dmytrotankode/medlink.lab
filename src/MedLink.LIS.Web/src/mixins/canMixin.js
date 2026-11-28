import { getOperationAccessLevel } from '../services/securityService';

/**
 * Міксин «Перевірка прав»: can('OrderCreate') — чи є в поточного профілю право на операцію (рівень > 0).
 * Кнопки змін на сторінках блокуються за правами профілю, сервер усе одно відмовляє кодом 403 (ТЗ 3.2).
 */
export default {
  methods: {
    can (operation) {
      const ops = Array.isArray(operation) ? operation : [operation];
      return ops.some(op => getOperationAccessLevel(this.$store.state.context.rights, op) > 0);
    }
  }
};
