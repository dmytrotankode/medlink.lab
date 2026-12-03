import { tr as _tr } from '@/i18n';
export const ACTION_LABELS = {
  CREATE: _tr('Створення'), UPDATE: _tr('Зміна'), DELETE: _tr('Видалення'), SOFT_DELETE: _tr('Деактивація'), UPSERT: _tr('Створення або зміна'),
  ACCEPT: _tr('Прийом'), ADD_ISOLATE: _tr('Додано ізолят'), ADD_SAMPLE: _tr('Додано пробірку'), ADD_TESTS: _tr('Додано показники'), ANALYZER_SERVICES: _tr('Послуги аналізатора'),
  ASSIGN_ANALYZER: _tr('Призначено аналізатор'), ATTACH: _tr('Додано вкладення'), AUTOVERIFY_BATCH: _tr('Автоверифікація пачки'), CANCEL: _tr('Скасування'),
  CANCEL_INVOICE: _tr('Анулювання рахунку'), CLIENT_REGISTRY_IMPORT: _tr('Імпорт реєстру клініки'), COLLECT: _tr('Забір'), COMMAND: _tr('Команда коннектору'),
  CONSUME: _tr('Списання'), CYTO_PREPARE: _tr('Приготування препаратів'), CYTO_SCREEN: _tr('Скринінг препаратів'), DISPATCH: _tr('Відправлення'),
  DISTRIBUTION_CONFIRM: _tr('Підтверджено розподіл'), EHEALTH_ANNUL_QUEUED: _tr('Анулювання звіту в ЄСОЗ (у черзі)'), EHEALTH_CONFIRM: _tr('Підтвердження особи в ЄСОЗ'),
  EHEALTH_LOGIN: _tr('Вхід в ЄСОЗ'), EHEALTH_REFERRAL_RELEASE: _tr('Погашення е-направлення'), EHEALTH_REFERRAL_USE: _tr('Використання е-направлення'),
  EHEALTH_SIGN: _tr('Підпис звіту для ЄСОЗ'), EHEALTH_SUBMIT_QUEUED: _tr('Відправка звіту в ЄСОЗ (у черзі)'), IMPORT: _tr('Імпорт'), INTERVENTIONS_SYNC: _tr('Оновлення довідника інтервенцій'),
  INVOICE: _tr('Виставлення рахунку'), INVOICE_PAID: _tr('Оплата рахунку'), ITEM_INDICATORS: _tr('Вибір показників'), JOURNAL_REGISTER: _tr('Реєстрація в журналі'),
  LINK: _tr('Зв’язування'), LOCKOUT: _tr('Блокування аналізатора'), LOCKOUT_MANUAL: _tr('Ручне блокування аналізатора'), LOCKOUT_RESOLVE: _tr('Розблокування аналізатора'),
  LOST: _tr('Позначено втраченим'), MAPPING_TASK: _tr('Задача співставлення'), MIS_REFERRAL: _tr('Направлення з МІС'), PACK: _tr('Пакування'), PATH_ACCEPT: _tr('Прийом матеріалу ПГД'),
  PATH_ADDENDUM: _tr('Доповнення до висновку'), PATH_ADDITIONAL: _tr('Дозамовлення забарвлень'), PATH_BLOCK_ISSUE: _tr('Видача блоків і скелець'), PATH_BLOCK_RETURN: _tr('Повернення блоків і скелець'),
  PATH_BLOCK_STORAGE: _tr('Зберігання блоків'), PATH_CITO_NOTICE: _tr('Повідомлення в операційну'), PATH_DISPATCH: _tr('Відправка висновку'), PATH_GROSS: _tr('Вирізка'), PATH_PRELIMINARY: _tr('Попередній висновок'),
  PATH_REFERRAL: _tr('Направлення на ПГД'), PATH_REJECT: _tr('Відмова в прийомі ПГД'), PATH_SIGN: _tr('Підпис висновку'), PATH_SLIDE_DISPOSE: _tr('Утилізація скелець'),
  PATIENT_CHOICE: _tr('Пацієнт сплачує сам'), PAYMENT: _tr('Оплата'), PERIOD_INVOICE: _tr('Рахунок за період'), PLACE: _tr('Розміщення'), RECEIVE: _tr('Приймання'), REFLEX_CREATED: _tr('Додано повторний тест'),
  REJECT: _tr('Відхилення'), RELEASE: _tr('Видача результату'), REMOVE: _tr('Вилучення'), REMOVE_ITEM: _tr('Видалено позицію'), REMOVE_TEST: _tr('Видалено показник'), REOPEN: _tr('Повторне відкриття'),
  REPLACE: _tr('Заміна'), REPORT_ACCESS: _tr('Перегляд бланка'), REROUTE: _tr('Зміна маршруту'), RERUN: _tr('Повторне виконання'), RESULT_DELETED: _tr('Видалено результат'),
  RETURN: _tr('Повернення'), ROTATE_KEY: _tr('Перевипуск ключа'), ROUTE_TEST: _tr('Маршрут показника'), SAVE_FAVORITES: _tr('Збереження обраного'), SEAL: _tr('Опломбування'), SPLIT: _tr('Розділення проби'),
  STAGE: _tr('Етап обробки'), STAIN_PRICE: _tr('Зміна ціни фарбування'), START_ANALYSIS: _tr('Початок аналізу'), CALIBRATION_WARNING: _tr('Попередження про калібрування'), SUSCEPTIBILITY: _tr('Антибіотикограма'), TEST_RELEASED: _tr('Показник видано'),
  CITO_SLA_BREACH: _tr('Порушення терміну CITO'), DUPLICATE_WARNING: _tr('Попередження про дублікат'), CONSENT_GRANTED: _tr('Згоду надано'), CONSENT_REVOKED: _tr('Згоду відкликано'), PORTAL_LOGIN: _tr('Вхід у кабінет пацієнта'),
  AUTO_VERIFIED: _tr('Автоматична верифікація'), CONSENT_GRANT: _tr('Згоду надано'), CONSENT_REVOKE: _tr('Згоду відкликано'), CALL: _tr('Дзвінок'), SIGN: _tr('Підпис'), EXPORT: _tr('Експорт'), ARCHIVE: _tr('Архівування'), RESTORE: _tr('Відновлення'),
  UNCOLLECT: _tr('Скасовано забір'), UNPACK: _tr('Розпакування'), VERIFY: _tr('Верифікація')
};

export const ENTITY_LABELS = {
  lab_order: _tr('Направлення'), LabOrder: _tr('Направлення'), lab_order_sample: _tr('Пробірка'), LabOrderSample: _tr('Пробірка'), lab_order_test: _tr('Показник направлення'), LabOrderTest: _tr('Показник направлення'),
  lab_order_item: _tr('Позиція направлення'), lab_order_charge: _tr('Нарахування'), lab_order_favorite: _tr('Обране'), lab_order_attachment: _tr('Вкладення направлення'),
  lab_test_result: _tr('Результат'), LabTestResult: _tr('Результат'), lab_panic_call: _tr('Дзвінок про критичне значення'), LabPanicCall: _tr('Дзвінок про критичне значення'),
  lab_calibration: _tr('Калібрування приладу'), LabCalibration: _tr('Калібрування приладу'),
  lab_qc_result: _tr('Результат ВКЯ'), LabQcResult: _tr('Результат ВКЯ'), lab_qc_material: _tr('Контрольний матеріал'), LabQcMaterial: _tr('Контрольний матеріал'), lab_qc_target: _tr('Цільове значення ВКЯ'),
  lab_analyzer_lockout: _tr('Блокування аналізатора'), LabAnalyzerLockout: _tr('Блокування аналізатора'), lab_analyzer: _tr('Аналізатор'), LabAnalyzer: _tr('Аналізатор'),
  lab_analyzer_service: _tr('Послуга аналізатора'), lab_connector_installation: _tr('Коннектор'), LabConnectorInstallation: _tr('Коннектор'),
  lab_reference_layer: _tr('Шар норм'), LabReferenceLayer: _tr('Шар норм'), lab_test_profile_items: _tr('Склад послуги'), lab_test_profile: _tr('Послуга'), LabTestProfile: _tr('Послуга'), lab_test_definition: _tr('Показник'), LabTestDefinition: _tr('Показник'),
  lab_payer: _tr('Платник'), lab_payment: _tr('Оплата'), lab_invoice: _tr('Рахунок'), lab_price_list: _tr('Прайс-лист'), lab_performer: _tr('Лабораторія-виконавець'),
  lab_send_out: _tr('Реєстр відправки'), lab_send_out_item: _tr('Позиція реєстру відправки'), lab_sample_logistics: _tr('Логістика проби'), lab_transport_container: _tr('Транспортний контейнер'),
  lab_transport_container_type: _tr('Тип транспортної тари'), lab_sample_stage_event: _tr('Етап обробки проби'), lab_workflow_template: _tr('Шаблон робочого процесу'),
  lab_archive_cell: _tr('Комірка біобанку'), lab_archive_rack: _tr('Штатив біобанку'), lab_reagent_lot: _tr('Лот реагенту'), lab_culture_order: _tr('Посів'), lab_isolate: _tr('Ізолят'),
  lab_susceptibility_result: _tr('Антибіотикограма'), lab_path_block: _tr('Блок ПГД'), lab_path_slide: _tr('Скельце ПГД'), lab_stain_method: _tr('Метод фарбування'),
  lab_section: _tr('Підрозділ лабораторії'), lab_section_journal_entry: _tr('Запис журналу відділення'), lab_settings: _tr('Налаштування'), lab_numerator: _tr('Нумератор'),
  lab_unmatched_result: _tr('Незв’язаний результат'), lab_worklist_batch: _tr('Робочий лист'), lab_ehealth_session: _tr('Сесія ЄСОЗ'), lab_ehealth_submission: _tr('Відправка в ЄСОЗ'),
  lab_ehealth_intervention: _tr('Інтервенція ЄСОЗ'), lab_intervention_map: _tr('Співставлення інтервенції'), ehe_incoming_medical_referral: _tr('Е-направлення'),
  mis_patient_card: _tr('Картка пацієнта'), ord_patient: _tr('Картка пацієнта'), mis_patient_insurance: _tr('Поліс пацієнта'), org_department: _tr('Відділення'), org_employee: _tr('Співробітник')
};

export function actionLabel (a) { const k = String(a || '').toUpperCase(); return ACTION_LABELS[k] || (/^[A-Z0-9_]+$/.test(k) ? _tr('Службова подія') : a) || '—'; }
export function entityLabel (e) { return ENTITY_LABELS[e] || e || '—'; }
