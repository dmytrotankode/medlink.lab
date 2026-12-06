// Дії рядка показника на робочому столі й екрані «Верифікація» (fix/hokl-defaults-ui):
//  • запис сповіщення про критичне значення — рядок із критичним прапорцем, для якого сповіщення ще не записано (criticalNoticePending);
//  • зміна приладу показника, уже переданого на прилад без результату (E1, API_CONTRACT §35.3).
import { allows, CALL_OPERATION } from './resultRules';
import { hasRowValue } from './worklistView';

export const CRITICAL_FLAGS = ['CRIT_LOW', 'CRIT_HIGH'];
export const CHANGE_ANALYZER_OPERATION = 'OrderTestReroute';

export function canRecordCriticalNotice (row, rights) {
  return !!(row && row.resultId && CRITICAL_FLAGS.includes(row.flag) && row.criticalNoticePending && row.status !== 'REJECTED' && allows(rights, CALL_OPERATION));
}

export function canChangeAnalyzerInWork (row, rights) {
  return !!(row && row.status === 'IN_ANALYSIS' && !hasRowValue(row) && allows(rights, CHANGE_ANALYZER_OPERATION));
}
