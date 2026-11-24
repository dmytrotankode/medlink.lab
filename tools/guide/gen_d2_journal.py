import json, os

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT = os.path.join(ROOT, 'src', 'MedLink.Guide', 'Seed', 'lab_d2_journal.json')


def step(title, body, route, anchor_code, anchor_caption, guide_id, testid=None, expect='next'):
    strategies = [{'type': 'guide', 'value': '[data-guide-id="%s"]' % guide_id, 'weight': 100}]
    if testid:
        strategies.append({'type': 'testid', 'value': '[data-testid="%s"]' % testid, 'weight': 90})
    return {
        'stepType': 'info' if expect == 'next' else 'click', 'title': title, 'body': body, 'transcript': title + '. ' + body, 'route': route,
        'highlight': 'element', 'parentLevels': 0, 'placement': 'auto', 'expect': expect, 'inputValue': '', 'inputMode': 'show', 'optional': False,
        'anchor': {'code': anchor_code, 'caption': anchor_caption, 'routePattern': route, 'strategies': strategies}
    }


JOURNAL = '/laboratory/reports/blood-group-journal'
SETTINGS = '/laboratory/admin/settings'
ALL_READERS = ['LAB_ADMIN', 'LAB_DOCTOR', 'LAB_TECHNICIAN', 'REGISTRAR']

scenarios = [
    {
        'code': 'lab.rp.blood-group-journal', 'folderCode': 'rp-reports', 'caption': 'Журнал групи крові і резус за період',
        'description': 'Контрольний журнал реєстрації групи крові і резус приналежності: оберіть період, сформуйте журнал, завантажте CSV або роздрукуйте форму.',
        'icon': 'water_drop', 'startRoute': JOURNAL, 'requiredRoles': ALL_READERS, 'requiredModule': 'blood_group_journal',
        'tags': ['журнал', 'група крові', 'резус', 'звіти'], 'estMinutes': 2, 'sortOrder': 300, 'publish': True, 'variables': [],
        'steps': [
            step('Період', 'Вкажіть дати «З» і «По». Кінцева дата включається повністю — весь день.', JOURNAL, 'lab.x.bgj.from', 'Поле «З»', 'bgj-from', 'bgjFrom'),
            step('Кінець періоду', 'Дата «По» входить у журнал разом з усіма записами цього дня.', JOURNAL, 'lab.x.bgj.to', 'Поле «По»', 'bgj-to', 'bgjTo'),
            step('Сформувати', 'Натисніть «Сформувати»: журнал збирається за результатами показників групи крові та резусу.', JOURNAL, 'lab.x.bgj.run', 'Кнопка «Сформувати»', 'bgj-run', 'bgjRun'),
            step('Записи журналу', 'У кожному рядку — дата, пацієнт, номер замовлення, група крові, резус, виконавець і прилад або методика. Номер замовлення відкриває його картку.', JOURNAL, 'lab.x.bgj.table', 'Таблиця журналу', 'bgj-table', 'bgjTable'),
            step('Вивантаження CSV', 'CSV відкривається в Excel (роздільник «;», кодування UTF-8).', JOURNAL, 'lab.x.bgj.csv', 'Кнопка «Завантажити CSV»', 'bgj-csv', 'bgjCsv'),
            step('Друкована форма', 'PDF — друкована форма журналу з полем підпису відповідальної особи.', JOURNAL, 'lab.x.bgj.print', 'Кнопка «Друк (PDF)»', 'bgj-print', 'bgjPdf'),
        ]
    },
    {
        'code': 'lab.settings.blood-group-journal', 'folderCode': 'clinic-settings', 'caption': 'Журнал групи крові: модуль і коди показників',
        'description': 'Увімкніть або вимкніть журнал групи крові і резус та вкажіть коди показників, з яких він збирається.',
        'icon': 'water_drop', 'startRoute': SETTINGS, 'requiredRoles': ['LAB_ADMIN'],
        'tags': ['налаштування', 'журнал', 'група крові'], 'estMinutes': 2, 'sortOrder': 40, 'publish': True, 'variables': [],
        'steps': [
            step('Модуль журналу', 'Вимкнений модуль зникає з меню, а його API повертає «Модуль вимкнено». Типово модуль увімкнено.', SETTINGS, 'lab.x.settings.module-blood-group', 'Перемикач «Журнал групи крові і резус»', 'settings-module-blood-group-toggle', 'settingsModuleBloodGroup'),
            step('Коди групи крові', 'Через кому вкажіть коди показників групи крові. Типово BLOOD_ABO; порожнє поле поверне типове значення.', SETTINGS, 'lab.x.settings.blood-group-codes', 'Поле «Коди показників групи крові»', 'settings-blood-group-codes', 'settingsBloodGroupCodes'),
            step('Коди резусу', 'Так само — коди показників резус-приналежності. Типово RH_FACTOR.', SETTINGS, 'lab.x.settings.rh-codes', 'Поле «Коди показників резусу»', 'settings-rh-codes', 'settingsRhCodes'),
            step('Лише підтверджені', 'Типово в журнал потрапляють усі введені результати. Увімкніть, щоб брати лише підтверджені лікарем.', SETTINGS, 'lab.x.settings.blood-group-verified', 'Перемикач «Лише підтверджені лікарем»', 'settings-blood-group-verified', 'settingsBloodGroupOnlyVerified'),
        ]
    },
    {
        'code': 'lab.settings.mis-open-link', 'folderCode': 'clinic-settings', 'caption': 'Кнопка «Відкрити в МІС»: шаблон посилання',
        'description': 'Задайте адресу МІС з підстановками, і в картці замовлення з’явиться кнопка «Відкрити в МІС». Порожній шаблон ховає кнопку.',
        'icon': 'open_in_new', 'startRoute': SETTINGS, 'requiredRoles': ['LAB_ADMIN'],
        'tags': ['налаштування', 'МІС', 'посилання'], 'estMinutes': 2, 'sortOrder': 50, 'publish': True, 'variables': [],
        'steps': [
            step('Шаблон посилання', 'Вкажіть адресу http:// або https:// із підстановками {patientId}, {orderId}, {visitId}. Значення кодуються автоматично; посилання відкривається в новій вкладці. Порожнє поле ховає кнопку.', SETTINGS, 'lab.x.settings.mis-open-url', 'Поле «Посилання „Відкрити в МІС“»', 'settings-mis-open-url', 'settingsMisOpenUrl'),
        ]
    },
    {
        'code': 'lab.orders.open-in-mis', 'folderCode': 'ord-registry', 'caption': 'Відкрити замовлення в МІС',
        'description': 'Кнопка в картці замовлення відкриває відповідну сторінку МІС у новій вкладці (з’являється, якщо адміністратор задав шаблон посилання).',
        'icon': 'open_in_new', 'startRoute': '/laboratory/orders', 'requiredRoles': ['LAB_ADMIN', 'LAB_DOCTOR', 'LAB_TECHNICIAN', 'PHLEBOTOMIST', 'REGISTRAR'],
        'tags': ['замовлення', 'МІС'], 'estMinutes': 1, 'sortOrder': 200, 'publish': True, 'variables': [],
        'steps': [
            {
                'stepType': 'click', 'title': 'Відкриття направлення', 'body': 'У списку відкрийте будь-яке направлення.', 'transcript': 'Відкриття направлення. У списку відкрийте будь-яке направлення.', 'route': '/laboratory/orders',
                'highlight': 'element', 'parentLevels': 0, 'placement': 'auto', 'expect': 'route', 'waitRoute': '/laboratory/orders/:id', 'inputValue': '', 'inputMode': 'show', 'optional': False,
                'anchor': {'code': 'lab.ol.ord-row', 'caption': 'Рядок черги направлень', 'routePattern': '/laboratory/orders', 'strategies': [{'type': 'guide', 'value': '[data-guide-id="orders-row"]', 'weight': 100}]}
            },
            step('Кнопка «Відкрити в МІС»', 'Кнопка відкриває сторінку цього пацієнта чи візиту в МІС у новій вкладці. Якщо в замовленні немає потрібного ідентифікатора, кнопка неактивна, а підказка пояснює чому.', '/laboratory/orders/:id', 'lab.x.order-card.open-mis', 'Кнопка «Відкрити в МІС»', 'order-card-open-mis', 'orderOpenMis'),
        ]
    },
]

bundle = {
    'format': 'medlink-guide-bundle', 'version': 1, 'app': {'code': 'lab', 'caption': 'MedLink LIS'},
    'folders': [
        {'code': 'rp-reports', 'caption': 'Звіти лабораторії', 'icon': 'description', 'sortOrder': 190},
        {'code': 'clinic-settings', 'caption': 'Правила клініки та модулі', 'icon': 'rule', 'sortOrder': 426},
        {'code': 'ord-registry', 'caption': 'Реєстрація направлень', 'icon': 'assignment', 'sortOrder': 120}
    ],
    'scenarios': scenarios
}

with open(OUT, 'w', encoding='utf-8', newline='\n') as f:
    json.dump(bundle, f, ensure_ascii=False, indent=2)
    f.write('\n')
print('written', OUT)
