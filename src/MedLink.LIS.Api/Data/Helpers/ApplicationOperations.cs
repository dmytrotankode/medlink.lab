using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace MedLink.LIS.Api.Data.Helpers;

public static class ApplicationOperations
{
    private static readonly List<ApplicationOperationData> _operations = new();

    [Display(Name = "Перегляд замовлень", Description = "Перегляд замовлень")]
    public static readonly string OrdersRead = "Перегляд замовлень";

    [Display(Name = "Перегляд результатів", Description = "Перегляд результатів")]
    public static readonly string ResultsRead = "Перегляд результатів";

    [Display(Name = "Замовлення: Редагувати замовлення", Description = "Замовлення: Редагувати замовлення")]
    public static readonly string OrderEdit = "Замовлення: Редагувати замовлення";

    [Display(Name = "Замовлення: Додати тест", Description = "Замовлення: Додати тест")]
    public static readonly string OrderAddTest = "Замовлення: Додати тест";

    [Display(Name = "Замовлення: Прибрати тест", Description = "Замовлення: Прибрати тест")]
    public static readonly string OrderRemoveTest = "Замовлення: Прибрати тест";

    [Display(Name = "Замовлення: Додати пробірку", Description = "Замовлення: Додати пробірку")]
    public static readonly string OrderAddSample = "Замовлення: Додати пробірку";

    [Display(Name = "Замовлення: Забір біоматеріалу", Description = "Замовлення: Забір біоматеріалу")]
    public static readonly string OrderCollect = "Замовлення: Забір біоматеріалу";

    [Display(Name = "Замовлення: Відправити в лабораторію", Description = "Замовлення: Відправити в лабораторію")]
    public static readonly string OrderDispatch = "Замовлення: Відправити в лабораторію";

    [Display(Name = "Замовлення: Прийняти в лабораторії", Description = "Замовлення: Прийняти в лабораторії")]
    public static readonly string OrderReceive = "Замовлення: Прийняти в лабораторії";

    [Display(Name = "Замовлення: Ввести результат", Description = "Замовлення: Ввести результат")]
    public static readonly string OrderEnterResult = "Замовлення: Ввести результат";

    [Display(Name = "Замовлення: Верифікувати результати", Description = "Замовлення: Верифікувати результати")]
    public static readonly string OrderVerify = "Замовлення: Верифікувати результати";

    [Display(Name = "Замовлення: Завершити (усі тести верифіковано)", Description = "Замовлення: Завершити (усі тести верифіковано)")]
    public static readonly string OrderComplete = "Замовлення: Завершити (усі тести верифіковано)";

    [Display(Name = "Замовлення: Видати результати пацієнту", Description = "Замовлення: Видати результати пацієнту")]
    public static readonly string OrderRelease = "Замовлення: Видати результати пацієнту";

    [Display(Name = "Замовлення: Повернути в роботу", Description = "Замовлення: Повернути в роботу")]
    public static readonly string OrderReopen = "Замовлення: Повернути в роботу";

    [Display(Name = "Замовлення: Скасувати замовлення", Description = "Замовлення: Скасувати замовлення")]
    public static readonly string OrderCancel = "Замовлення: Скасувати замовлення";

    [Display(Name = "Замовлення: Відхилити (брак біоматеріалу)", Description = "Замовлення: Відхилити (брак біоматеріалу)")]
    public static readonly string OrderReject = "Замовлення: Відхилити (брак біоматеріалу)";

    [Display(Name = "Замовлення: Видалити замовлення", Description = "Замовлення: Видалити замовлення")]
    public static readonly string OrderDelete = "Замовлення: Видалити замовлення";

    [Display(Name = "Замовлення: Друк етикеток", Description = "Замовлення: Друк етикеток")]
    public static readonly string OrderPrintLabels = "Замовлення: Друк етикеток";

    [Display(Name = "Замовлення: Друк бланка", Description = "Замовлення: Друк бланка")]
    public static readonly string OrderPrintReport = "Замовлення: Друк бланка";

    [Display(Name = "Пробірка: Забір пробірки", Description = "Пробірка: Забір пробірки")]
    public static readonly string SampleCollect = "Пробірка: Забір пробірки";

    [Display(Name = "Пробірка: Скасувати відмітку забору", Description = "Пробірка: Скасувати відмітку забору")]
    public static readonly string SampleUncollect = "Пробірка: Скасувати відмітку забору";

    [Display(Name = "Пробірка: Відправити", Description = "Пробірка: Відправити")]
    public static readonly string SampleDispatch = "Пробірка: Відправити";

    [Display(Name = "Пробірка: Прийняти", Description = "Пробірка: Прийняти")]
    public static readonly string SampleReceive = "Пробірка: Прийняти";

    [Display(Name = "Пробірка: В обробці (центрифугування/аналіз)", Description = "Пробірка: В обробці (центрифугування/аналіз)")]
    public static readonly string SampleProcess = "Пробірка: В обробці (центрифугування/аналіз)";

    [Display(Name = "Пробірка: Розмістити в біобанку", Description = "Пробірка: Розмістити в біобанку")]
    public static readonly string SampleStore = "Пробірка: Розмістити в біобанку";

    [Display(Name = "Пробірка: Утилізувати", Description = "Пробірка: Утилізувати")]
    public static readonly string SampleDispose = "Пробірка: Утилізувати";

    [Display(Name = "Пробірка: Відбракувати пробірку", Description = "Пробірка: Відбракувати пробірку")]
    public static readonly string SampleReject = "Пробірка: Відбракувати пробірку";

    [Display(Name = "Пробірка: Відмітки гемоліз/ліпемія/іктеричність", Description = "Пробірка: Відмітки гемоліз/ліпемія/іктеричність")]
    public static readonly string SampleEditFlags = "Пробірка: Відмітки гемоліз/ліпемія/іктеричність";

    [Display(Name = "Пробірка: Замінити пробірку (новий штрихкод)", Description = "Пробірка: Замінити пробірку (новий штрихкод)")]
    public static readonly string SampleReplace = "Пробірка: Замінити пробірку (новий штрихкод)";

    [Display(Name = "Пробірка: Видалити пробірку", Description = "Пробірка: Видалити пробірку")]
    public static readonly string SampleDelete = "Пробірка: Видалити пробірку";

    [Display(Name = "Тест: Передати на аналізатор", Description = "Тест: Передати на аналізатор")]
    public static readonly string OrderTestStartAnalysis = "Тест: Передати на аналізатор";

    [Display(Name = "Тест: Призначити аналізатор", Description = "Тест: Призначити аналізатор")]
    public static readonly string OrderTestAssignAnalyzer = "Тест: Призначити аналізатор";

    [Display(Name = "Тест: Ввести результат", Description = "Тест: Ввести результат")]
    public static readonly string OrderTestEnterResult = "Тест: Ввести результат";

    [Display(Name = "Тест: Відправити в зовнішню лабораторію", Description = "Тест: Відправити в зовнішню лабораторію")]
    public static readonly string OrderTestSendOut = "Тест: Відправити в зовнішню лабораторію";

    [Display(Name = "Тест: Відкликати з зовнішньої лабораторії", Description = "Тест: Відкликати з зовнішньої лабораторії")]
    public static readonly string OrderTestRecallSendOut = "Тест: Відкликати з зовнішньої лабораторії";

    [Display(Name = "Тест: Виправити результат (нова версія)", Description = "Тест: Виправити результат (нова версія)")]
    public static readonly string OrderTestEditResult = "Тест: Виправити результат (нова версія)";

    [Display(Name = "Тест: Видалити результат", Description = "Тест: Видалити результат")]
    public static readonly string OrderTestDeleteResult = "Тест: Видалити результат";

    [Display(Name = "Тест: Верифікувати", Description = "Тест: Верифікувати")]
    public static readonly string OrderTestVerify = "Тест: Верифікувати";

    [Display(Name = "Тест: Відхилити тест", Description = "Тест: Відхилити тест")]
    public static readonly string OrderTestReject = "Тест: Відхилити тест";

    [Display(Name = "Тест: Повторити дослідження", Description = "Тест: Повторити дослідження")]
    public static readonly string OrderTestRerun = "Тест: Повторити дослідження";

    [Display(Name = "Тест: Відкрити повторно", Description = "Тест: Відкрити повторно")]
    public static readonly string OrderTestReopen = "Тест: Відкрити повторно";

    [Display(Name = "Тест: Прибрати тест із замовлення", Description = "Тест: Прибрати тест із замовлення")]
    public static readonly string OrderTestRemove = "Тест: Прибрати тест із замовлення";

    [Display(Name = "Маніфест: Редагувати маніфест", Description = "Маніфест: Редагувати маніфест")]
    public static readonly string ManifestEdit = "Маніфест: Редагувати маніфест";

    [Display(Name = "Маніфест: Відправити", Description = "Маніфест: Відправити")]
    public static readonly string ManifestDispatch = "Маніфест: Відправити";

    [Display(Name = "Маніфест: Прийняти в лабораторії", Description = "Маніфест: Прийняти в лабораторії")]
    public static readonly string ManifestReceive = "Маніфест: Прийняти в лабораторії";

    [Display(Name = "Маніфест: Відхилити (порушення холодового ланцюга)", Description = "Маніфест: Відхилити (порушення холодового ланцюга)")]
    public static readonly string ManifestReject = "Маніфест: Відхилити (порушення холодового ланцюга)";

    [Display(Name = "Маніфест: Видалити маніфест", Description = "Маніфест: Видалити маніфест")]
    public static readonly string ManifestDelete = "Маніфест: Видалити маніфест";

    [Display(Name = "Посів: Редагувати посів", Description = "Посів: Редагувати посів")]
    public static readonly string CultureEdit = "Посів: Редагувати посів";

    [Display(Name = "Посів: Попередній результат", Description = "Посів: Попередній результат")]
    public static readonly string CulturePreliminary = "Посів: Попередній результат";

    [Display(Name = "Посів: Додати ізолят", Description = "Посів: Додати ізолят")]
    public static readonly string CultureAddIsolate = "Посів: Додати ізолят";

    [Display(Name = "Посів: Ізоляти виділено", Description = "Посів: Ізоляти виділено")]
    public static readonly string CultureIsolate = "Посів: Ізоляти виділено";

    [Display(Name = "Посів: Антибіотикограма", Description = "Посів: Антибіотикограма")]
    public static readonly string CultureAddSusceptibility = "Посів: Антибіотикограма";

    [Display(Name = "Посів: Завершити посів", Description = "Посів: Завершити посів")]
    public static readonly string CultureComplete = "Посів: Завершити посів";

    [Display(Name = "Посів: Видалити посів", Description = "Посів: Видалити посів")]
    public static readonly string CultureDelete = "Посів: Видалити посів";

    [Display(Name = "Коннектор: Реєстрація інсталяції", Description = "Коннектор: Реєстрація інсталяції")]
    public static readonly string ConnectorRegister = "Коннектор: Реєстрація інсталяції";

    [Display(Name = "Коннектор: Heartbeat", Description = "Коннектор: Heartbeat")]
    public static readonly string ConnectorHeartbeat = "Коннектор: Heartbeat";

    [Display(Name = "Коннектор: Позначити офлайн", Description = "Коннектор: Позначити офлайн")]
    public static readonly string ConnectorMarkOffline = "Коннектор: Позначити офлайн";

    [Display(Name = "Коннектор: Вимкнути", Description = "Коннектор: Вимкнути")]
    public static readonly string ConnectorDisable = "Коннектор: Вимкнути";

    [Display(Name = "Коннектор: Увімкнути (повторна реєстрація)", Description = "Коннектор: Увімкнути (повторна реєстрація)")]
    public static readonly string ConnectorEnable = "Коннектор: Увімкнути (повторна реєстрація)";

    [Display(Name = "Коннектор: Перевипустити ключ", Description = "Коннектор: Перевипустити ключ")]
    public static readonly string ConnectorRotateKey = "Коннектор: Перевипустити ключ";

    [Display(Name = "Коннектор: Редагувати", Description = "Коннектор: Редагувати")]
    public static readonly string ConnectorEdit = "Коннектор: Редагувати";

    [Display(Name = "Коннектор: Видалити", Description = "Коннектор: Видалити")]
    public static readonly string ConnectorDelete = "Коннектор: Видалити";

    [Display(Name = "Створення замовлення", Description = "Створення замовлення")]
    public static readonly string OrderCreate = "Створення замовлення";

    [Display(Name = "Створення замовлень", Description = "Створення замовлень (пакетно)")]
    public static readonly string OrderCreateBatch = "Створення замовлень";

    [Display(Name = "Створення маніфесту", Description = "Створення маніфесту")]
    public static readonly string ManifestCreate = "Створення маніфесту";

    [Display(Name = "Імпорт реєстру клініки", Description = "Імпорт реєстру клініки")]
    public static readonly string ClientRegistryImport = "Імпорт реєстру клініки";

    [Display(Name = "Рахунок/акт за період", Description = "Рахунок/акт за період")]
    public static readonly string PayerPeriodInvoice = "Рахунок/акт за період";

    [Display(Name = "Створення підрозділу лабораторії", Description = "Створення підрозділу лабораторії")]
    public static readonly string SectionCreate = "Створення підрозділу лабораторії";

    [Display(Name = "Редагування підрозділу лабораторії", Description = "Редагування підрозділу лабораторії")]
    public static readonly string SectionUpdate = "Редагування підрозділу лабораторії";

    [Display(Name = "Видалення підрозділу лабораторії", Description = "Видалення підрозділу лабораторії")]
    public static readonly string SectionDelete = "Видалення підрозділу лабораторії";

    [Display(Name = "Зміна статусу позиції журналу", Description = "Зміна статусу позиції журналу")]
    public static readonly string JournalEntryStatusChange = "Зміна статусу позиції журналу";

    [Display(Name = "Створення інсталяції коннектора", Description = "Створення інсталяції коннектора")]
    public static readonly string ConnectorCreate = "Створення інсталяції коннектора";

    [Display(Name = "Команда коннектору", Description = "Команда коннектору")]
    public static readonly string ConnectorCommand = "Команда коннектору";

    [Display(Name = "Зміна платника замовлення", Description = "Зміна платника замовлення")]
    public static readonly string OrderPayerChange = "Зміна платника замовлення";

    [Display(Name = "Зміна оплати позиції", Description = "Зміна оплати позиції")]
    public static readonly string ChargePatientChoiceChange = "Зміна оплати позиції";

    [Display(Name = "Прийом оплати", Description = "Прийом оплати")]
    public static readonly string PaymentAdd = "Прийом оплати";

    [Display(Name = "Виставлення рахунку платнику", Description = "Виставлення рахунку платнику")]
    public static readonly string InvoiceIssue = "Виставлення рахунку платнику";

    [Display(Name = "Анулювання рахунку", Description = "Анулювання рахунку")]
    public static readonly string InvoiceCancel = "Анулювання рахунку";

    [Display(Name = "Оплата рахунку платником", Description = "Оплата рахунку платником")]
    public static readonly string InvoiceMarkPaid = "Оплата рахунку платником";

    [Display(Name = "Довідник платників", Description = "Довідник платників")]
    public static readonly string PayersEdit = "Довідник платників";

    [Display(Name = "Прайс-листи", Description = "Прайс-листи")]
    public static readonly string PriceListsEdit = "Прайс-листи";

    [Display(Name = "Поліси пацієнта", Description = "Поліси пацієнта")]
    public static readonly string PatientInsurancesEdit = "Поліси пацієнта";

    [Display(Name = "Імпорт результатів", Description = "Імпорт результатів")]
    public static readonly string ResultsImport = "Імпорт результатів";

    [Display(Name = "Редагування обраних іншого співробітника", Description = "Редагування обраних іншого співробітника")]
    public static readonly string FavoritesEditOther = "Редагування обраних іншого співробітника";

    [Display(Name = "Збереження обраних наборів", Description = "Збереження обраних наборів")]
    public static readonly string FavoritesSave = "Збереження обраних наборів";

    [Display(Name = "Видалення обраних іншого співробітника", Description = "Видалення обраних іншого співробітника")]
    public static readonly string FavoritesDeleteOther = "Видалення обраних іншого співробітника";

    [Display(Name = "Створення аналізатора", Description = "Створення аналізатора")]
    public static readonly string AnalyzerCreate = "Створення аналізатора";

    [Display(Name = "Редагування аналізатора", Description = "Редагування аналізатора")]
    public static readonly string AnalyzerUpdate = "Редагування аналізатора";

    [Display(Name = "Видалення аналізатора", Description = "Видалення аналізатора")]
    public static readonly string AnalyzerDelete = "Видалення аналізатора";

    [Display(Name = "Аналізатори та коннектори: перегляд", Description = "Сторінка «Аналізатори та коннектори» без змін: картка й журнал коннектора, симулятор повідомлення, попередній перегляд замовлення для приладу (T-542)")]
    public static readonly string AnalyzersRead = "Аналізатори та коннектори: перегляд";

    [Display(Name = "Видалення запису журналу", Description = "Видалення запису журналу обміну аналізатора")]
    public static readonly string AnalyzerMessageDelete = "Видалення запису журналу";

    [Display(Name = "Створення запису довідника", Description = "Створення запису довідника")]
    public static readonly string DictionaryEntryCreate = "Створення запису довідника";

    [Display(Name = "Редагування запису довідника", Description = "Редагування запису довідника")]
    public static readonly string DictionaryEntryUpdate = "Редагування запису довідника";

    [Display(Name = "Видалення запису довідника", Description = "Видалення запису довідника")]
    public static readonly string DictionaryEntryDelete = "Видалення запису довідника";

    [Display(Name = "Імпорт довідника", Description = "Імпорт довідника")]
    public static readonly string DictionaryImport = "Імпорт довідника";

    [Display(Name = "Перегляд довідників: експорт, перерахунок одиниць, перевірка формул", Description = "Перегляд довідників: експорт, перерахунок одиниць, перевірка формул")]
    public static readonly string DictionariesRead = "Перегляд довідників: експорт, перерахунок одиниць, перевірка формул";

    [Display(Name = "Створення запису спільного системного довідника", Description = "Створення запису спільного системного довідника")]
    public static readonly string SharedDictionaryEntryCreate = "Створення запису спільного системного довідника";

    [Display(Name = "Редагування запису спільного системного довідника", Description = "Редагування запису спільного системного довідника")]
    public static readonly string SharedDictionaryEntryUpdate = "Редагування запису спільного системного довідника";

    [Display(Name = "Збереження співробітника", Description = "Збереження співробітника")]
    public static readonly string EmployeeSave = "Збереження співробітника";

    [Display(Name = "Алікотування / розділення проби", Description = "Алікотування / розділення проби")]
    public static readonly string SampleSplit = "Алікотування / розділення проби";

    [Display(Name = "Фіксація етапу обробки проби", Description = "Фіксація етапу обробки проби")]
    public static readonly string SampleStageAdd = "Фіксація етапу обробки проби";

    [Display(Name = "Видалення події етапу", Description = "Видалення події етапу")]
    public static readonly string SampleStageEventDelete = "Видалення події етапу";

    [Display(Name = "Редагування шаблону робочого процесу", Description = "Редагування шаблону робочого процесу")]
    public static readonly string WorkflowTemplateEdit = "Редагування шаблону робочого процесу";

    [Display(Name = "Створення контрольного матеріалу", Description = "Створення контрольного матеріалу")]
    public static readonly string QcMaterialCreate = "Створення контрольного матеріалу";

    [Display(Name = "Редагування контрольного матеріалу", Description = "Редагування контрольного матеріалу")]
    public static readonly string QcMaterialUpdate = "Редагування контрольного матеріалу";

    [Display(Name = "Видалення контрольного матеріалу", Description = "Видалення контрольного матеріалу")]
    public static readonly string QcMaterialDelete = "Видалення контрольного матеріалу";

    [Display(Name = "Видалення цільового значення", Description = "Видалення цільового значення")]
    public static readonly string QcTargetDelete = "Видалення цільового значення";

    [Display(Name = "Внесення результату ВКЯ", Description = "Внесення результату ВКЯ")]
    public static readonly string QcResultAdd = "Внесення результату ВКЯ";

    [Display(Name = "Редагування результату ВКЯ", Description = "Редагування результату ВКЯ")]
    public static readonly string QcResultUpdate = "Редагування результату ВКЯ";

    [Display(Name = "Видалення результату ВКЯ", Description = "Видалення результату ВКЯ")]
    public static readonly string QcResultDelete = "Видалення результату ВКЯ";

    [Display(Name = "Ручне блокування аналізатора", Description = "Ручне блокування аналізатора")]
    public static readonly string LockoutCreate = "Ручне блокування аналізатора";

    [Display(Name = "Розблокування аналізатора", Description = "Розблокування аналізатора")]
    public static readonly string LockoutResolve = "Розблокування аналізатора";

    [Display(Name = "Видалення lockout", Description = "Видалення lockout")]
    public static readonly string LockoutDelete = "Видалення lockout";

    [Display(Name = "Автоверифікація", Description = "Автоверифікація")]
    public static readonly string ResultsAutoVerify = "Автоверифікація";

    [Display(Name = "Реєстрація панічного дзвінка", Description = "Реєстрація панічного дзвінка")]
    public static readonly string PanicCallCreate = "Реєстрація панічного дзвінка";

    [Display(Name = "Редагування панічного дзвінка", Description = "Редагування панічного дзвінка")]
    public static readonly string PanicCallUpdate = "Редагування панічного дзвінка";

    [Display(Name = "Видалення панічного дзвінка", Description = "Видалення панічного дзвінка")]
    public static readonly string PanicCallDelete = "Видалення панічного дзвінка";

    [Display(Name = "Створення робочого листа", Description = "Створення робочого листа")]
    public static readonly string WorklistBatchCreate = "Створення робочого листа";

    [Display(Name = "Редагування робочого листа", Description = "Редагування робочого листа")]
    public static readonly string WorklistBatchUpdate = "Редагування робочого листа";

    [Display(Name = "Видалення робочого листа", Description = "Видалення робочого листа")]
    public static readonly string WorklistBatchDelete = "Видалення робочого листа";

    [Display(Name = "Зв'язування результату", Description = "Зв'язування результату")]
    public static readonly string UnmatchedResultLink = "Зв'язування результату";

    [Display(Name = "Видалення незв'язаного результату", Description = "Видалення незв'язаного результату")]
    public static readonly string UnmatchedResultDelete = "Видалення незв'язаного результату";

    [Display(Name = "Довідник лабораторій-виконавців", Description = "Довідник лабораторій-виконавців")]
    public static readonly string PerformersEdit = "Довідник лабораторій-виконавців";

    [Display(Name = "Видалення лабораторії-виконавця", Description = "Видалення лабораторії-виконавця")]
    public static readonly string PerformerDelete = "Видалення лабораторії-виконавця";

    [Display(Name = "Прайс зовнішньої лабораторії", Description = "Прайс зовнішньої лабораторії")]
    public static readonly string PerformerTestsEdit = "Прайс зовнішньої лабораторії";

    [Display(Name = "Зміна виконавця дослідження", Description = "Зміна виконавця дослідження")]
    public static readonly string OrderTestPerformerChange = "Зміна виконавця дослідження";

    [Display(Name = "Формування реєстру відправки", Description = "Формування реєстру відправки")]
    public static readonly string SendOutCreate = "Формування реєстру відправки";

    [Display(Name = "Відправка проб у зовнішню лабораторію", Description = "Відправка проб у зовнішню лабораторію")]
    public static readonly string SendOutDispatch = "Відправка проб у зовнішню лабораторію";

    [Display(Name = "Підтвердження приймання зовнішньою лабораторією", Description = "Підтвердження приймання зовнішньою лабораторією")]
    public static readonly string SendOutAccept = "Підтвердження приймання зовнішньою лабораторією";

    [Display(Name = "Скасування реєстру відправки", Description = "Скасування реєстру відправки")]
    public static readonly string SendOutCancel = "Скасування реєстру відправки";

    [Display(Name = "Відмова/відкликання позиції реєстру", Description = "Відмова/відкликання позиції реєстру")]
    public static readonly string SendOutItemReject = "Відмова/відкликання позиції реєстру";

    [Display(Name = "Внесення результату зовнішньої лабораторії", Description = "Внесення результату зовнішньої лабораторії")]
    public static readonly string SendOutResultEnter = "Внесення результату зовнішньої лабораторії";

    [Display(Name = "Імпорт результатів зовнішньої лабораторії", Description = "Імпорт результатів зовнішньої лабораторії")]
    public static readonly string SendOutResultsImport = "Імпорт результатів зовнішньої лабораторії";

    [Display(Name = "Завантаження бланка результатів", Description = "Завантаження бланка результатів")]
    public static readonly string OrderAttachmentAdd = "Завантаження бланка результатів";

    [Display(Name = "Створення картки пацієнта", Description = "Створення картки пацієнта")]
    public static readonly string PatientCreate = "Створення картки пацієнта";

    [Display(Name = "Редагування картки пацієнта", Description = "Редагування картки пацієнта")]
    public static readonly string PatientUpdate = "Редагування картки пацієнта";

    [Display(Name = "Видалення картки пацієнта", Description = "Видалення картки пацієнта")]
    public static readonly string PatientDelete = "Видалення картки пацієнта";

    [Display(Name = "Зміна налаштувань лабораторії", Description = "Зміна налаштувань лабораторії")]
    public static readonly string LabSettingsUpdate = "Зміна налаштувань лабораторії";

    [Display(Name = "Налаштування лабораторії: перегляд", Description = "Сторінка «Налаштування лабораторії» без змін: нумератори, профілі налаштувань клініки (T-542)")]
    public static readonly string LabSettingsRead = "Налаштування лабораторії: перегляд";

    [Display(Name = "Перегляд профілів налаштувань клініки", Description = "Перегляд профілів налаштувань клініки")]
    public static readonly string ClinicProfilesRead = "Перегляд профілів налаштувань клініки";

    [Display(Name = "Налаштування клініки: Застосувати профіль", Description = "Налаштування клініки: Застосувати профіль")]
    public static readonly string ClinicProfileApply = "Налаштування клініки: Застосувати профіль";

    [Display(Name = "Перегляд поточного тенанта", Description = "Перегляд поточного тенанта")]
    public static readonly string TenantContextRead = "Перегляд поточного тенанта";

    [Display(Name = "Зміна нумератора", Description = "Зміна нумератора")]
    public static readonly string NumeratorUpdate = "Зміна нумератора";

    [Display(Name = "Створення посіву", Description = "Створення посіву")]
    public static readonly string CultureCreate = "Створення посіву";

    [Display(Name = "Створення штатива", Description = "Створення штатива")]
    public static readonly string RackCreate = "Створення штатива";

    [Display(Name = "Редагування штатива", Description = "Редагування штатива")]
    public static readonly string RackUpdate = "Редагування штатива";

    [Display(Name = "Видалення штатива", Description = "Видалення штатива")]
    public static readonly string RackDelete = "Видалення штатива";

    [Display(Name = "Розміщення зразка в біобанку", Description = "Розміщення зразка в біобанку")]
    public static readonly string BiobankPlace = "Розміщення зразка в біобанку";

    [Display(Name = "Вилучення зразка з біобанку", Description = "Вилучення зразка з біобанку")]
    public static readonly string BiobankRemove = "Вилучення зразка з біобанку";

    [Display(Name = "Редагування комірки", Description = "Редагування комірки")]
    public static readonly string BiobankCellUpdate = "Редагування комірки";

    [Display(Name = "Видалення комірки", Description = "Видалення комірки")]
    public static readonly string BiobankCellDelete = "Видалення комірки";

    [Display(Name = "Створення лоту реагенту", Description = "Створення лоту реагенту")]
    public static readonly string ReagentLotCreate = "Створення лоту реагенту";

    [Display(Name = "Редагування лоту реагенту", Description = "Редагування лоту реагенту")]
    public static readonly string ReagentLotUpdate = "Редагування лоту реагенту";

    [Display(Name = "Видалення лоту реагенту", Description = "Видалення лоту реагенту")]
    public static readonly string ReagentLotDelete = "Видалення лоту реагенту";

    [Display(Name = "Списання реагенту", Description = "Списання реагенту")]
    public static readonly string ReagentConsume = "Списання реагенту";

    [Display(Name = "Очищення журналів", Description = "Очищення журналів")]
    public static readonly string LogsRetentionRun = "Очищення журналів";

    [Display(Name = "Редагування норм", Description = "Редагування норм")]
    public static readonly string NormsEdit = "Редагування норм";

    [Display(Name = "Видалення норм", Description = "Видалення норм")]
    public static readonly string NormsDelete = "Видалення норм";

    [Display(Name = "Перегляд звітів", Description = "Перегляд звітів")]
    public static readonly string ReportsRead = "Перегляд звітів";

    [Display(Name = "Перегляд інтервенцій, співставлень і послуг обладнання", Description = "Перегляд інтервенцій, співставлень і послуг обладнання")]
    public static readonly string MisCatalogRead = "Перегляд інтервенцій, співставлень і послуг обладнання";

    [Display(Name = "Інтервенції ЕСОЗ: Синхронізувати", Description = "Інтервенції ЕСОЗ: Синхронізувати")]
    public static readonly string InterventionsSync = "Інтервенції ЕСОЗ: Синхронізувати";

    [Display(Name = "Співставлення інтервенції: Зберегти", Description = "Співставлення інтервенції: Зберегти")]
    public static readonly string InterventionMapEdit = "Співставлення інтервенції: Зберегти";

    [Display(Name = "Співставлення інтервенції: Видалити", Description = "Співставлення інтервенції: Видалити")]
    public static readonly string InterventionMapDelete = "Співставлення інтервенції: Видалити";

    [Display(Name = "Послуги обладнання: Зберегти", Description = "Послуги обладнання: Зберегти")]
    public static readonly string AnalyzerServicesEdit = "Послуги обладнання: Зберегти";

    [Display(Name = "Послуги обладнання: Заповнити з показників", Description = "Послуги обладнання: Заповнити з показників")]
    public static readonly string AnalyzerServicesPrefill = "Послуги обладнання: Заповнити з показників";

    [Display(Name = "Послуга ЕСОЗ × аналізатори: Імпорт CSV", Description = "Послуга ЕСОЗ × аналізатори: Імпорт CSV")]
    public static readonly string AnalyzerServicesImport = "Послуга ЕСОЗ × аналізатори: Імпорт CSV";

    [Display(Name = "Картка послуги: Зберегти", Description = "Картка послуги: Зберегти")]
    public static readonly string AnalyzerServiceCardEdit = "Картка послуги: Зберегти";

    [Display(Name = "Перегляд каталогу послуг для МІС", Description = "Перегляд каталогу послуг для МІС")]
    public static readonly string MisServiceCatalogRead = "Перегляд каталогу послуг для МІС";

    [Display(Name = "Направлення МІС: Прийняти", Description = "Направлення МІС: Прийняти")]
    public static readonly string MisReferralCreate = "Направлення МІС: Прийняти";

    [Display(Name = "Перегляд направлень МІС", Description = "Перегляд направлень МІС")]
    public static readonly string MisReferralsRead = "Перегляд направлень МІС";

    [Display(Name = "Направлення МІС: Скасувати", Description = "Направлення МІС: Скасувати")]
    public static readonly string MisReferralCancel = "Направлення МІС: Скасувати";

    [Display(Name = "Направлення МІС: Змінити обрані показники", Description = "Направлення МІС: Змінити обрані показники")]
    public static readonly string MisReferralIndicatorsSet = "Направлення МІС: Змінити обрані показники";

    [Display(Name = "Перегляд розподілу направлень", Description = "Перегляд розподілу направлень")]
    public static readonly string DistributionRead = "Перегляд розподілу направлень";

    [Display(Name = "Розподіл: Змінити прилади", Description = "Розподіл: Змінити прилади")]
    public static readonly string DistributionChange = "Розподіл: Змінити прилади";

    [Display(Name = "Розподіл: Розподілити автоматично", Description = "Розподіл: Розподілити автоматично")]
    public static readonly string DistributionAuto = "Розподіл: Розподілити автоматично";

    [Display(Name = "Розподіл: Підтвердити", Description = "Розподіл: Підтвердити")]
    public static readonly string DistributionConfirm = "Розподіл: Підтвердити";

    [Display(Name = "Перегляд маршрутизації і черг приладів", Description = "Перегляд маршрутизації і черг приладів")]
    public static readonly string RoutingRead = "Перегляд маршрутизації і черг приладів";

    [Display(Name = "Замовлення: Перенаправити на інший прилад", Description = "Замовлення: Перенаправити на інший прилад")]
    public static readonly string OrderReroute = "Замовлення: Перенаправити на інший прилад";

    [Display(Name = "Маршрутизація: Попередній перегляд", Description = "Маршрутизація: Попередній перегляд")]
    public static readonly string RoutingPreview = "Маршрутизація: Попередній перегляд";

    [Display(Name = "Тест: Перенаправити на інший прилад", Description = "Тест: Перенаправити на інший прилад")]
    public static readonly string OrderTestReroute = "Тест: Перенаправити на інший прилад";

    [Display(Name = "Аналізатор: Переназначити чергу", Description = "Аналізатор: Переназначити чергу")]
    public static readonly string AnalyzerQueueReroute = "Аналізатор: Переназначити чергу";

    [Display(Name = "Перегляд подій для МІС", Description = "Перегляд подій для МІС")]
    public static readonly string MisEventsRead = "Перегляд подій для МІС";

    [Display(Name = "Подія для МІС: Повторити доставку", Description = "Подія для МІС: Повторити доставку")]
    public static readonly string MisEventRetry = "Подія для МІС: Повторити доставку";

    [Display(Name = "Перегляд ЕСОЗ: сесія, стан відправки, черга і способи підпису", Description = "Перегляд ЕСОЗ: сесія, стан відправки, черга і способи підпису")]
    public static readonly string EhealthRead = "Перегляд ЕСОЗ: сесія, стан відправки, черга і способи підпису";

    [Display(Name = "ЕСОЗ: Вхід, посилання на авторизацію", Description = "ЕСОЗ: Вхід, посилання на авторизацію")]
    public static readonly string EhealthSessionLink = "ЕСОЗ: Вхід, посилання на авторизацію";

    [Display(Name = "ЕСОЗ: Вхід, підтвердження коду", Description = "ЕСОЗ: Вхід, підтвердження коду")]
    public static readonly string EhealthSessionCallback = "ЕСОЗ: Вхід, підтвердження коду";

    [Display(Name = "ЕСОЗ: Оновити сесію", Description = "ЕСОЗ: Оновити сесію")]
    public static readonly string EhealthSessionRefresh = "ЕСОЗ: Оновити сесію";

    [Display(Name = "ЕСОЗ: Вихід", Description = "ЕСОЗ: Вихід")]
    public static readonly string EhealthSessionLogout = "ЕСОЗ: Вихід";

    [Display(Name = "ЕСОЗ: Пошук е-направлення", Description = "ЕСОЗ: Пошук е-направлення")]
    public static readonly string EhealthReferralFind = "ЕСОЗ: Пошук е-направлення";

    [Display(Name = "Перегляд направлень: пошук е-направлення і журнал", Description = "Перегляд направлень: пошук е-направлення і журнал")]
    public static readonly string ReferralsRead = "Перегляд направлень: пошук е-направлення і журнал";

    [Display(Name = "ЕСОЗ: Підготувати діагностичний звіт", Description = "ЕСОЗ: Підготувати діагностичний звіт")]
    public static readonly string EhealthReportPrepare = "ЕСОЗ: Підготувати діагностичний звіт";

    [Display(Name = "ЕСОЗ: Підписати і відправити діагностичний звіт", Description = "ЕСОЗ: Підписати і відправити діагностичний звіт")]
    public static readonly string EhealthReportSubmit = "ЕСОЗ: Підписати і відправити діагностичний звіт";

    [Display(Name = "ЕСОЗ: Повторити відправку звіту", Description = "ЕСОЗ: Повторити відправку звіту")]
    public static readonly string EhealthReportRetry = "ЕСОЗ: Повторити відправку звіту";

    [Display(Name = "ЕСОЗ: Анулювати звіт", Description = "ЕСОЗ: Анулювати звіт")]
    public static readonly string EhealthReportAnnul = "ЕСОЗ: Анулювати звіт";

    [Display(Name = "ЕСОЗ: Підготувати анулювання звіту", Description = "ЕСОЗ: Підготувати анулювання звіту")]
    public static readonly string EhealthReportAnnulPrepare = "ЕСОЗ: Підготувати анулювання звіту";

    [Display(Name = "ЕСОЗ: Тестовий підпис (Mock, Replay)", Description = "ЕСОЗ: Тестовий підпис (Mock, Replay)")]
    public static readonly string EhealthReportMockSign = "ЕСОЗ: Тестовий підпис (Mock, Replay)";

    [Display(Name = "Перегляд відправок у ЕСОЗ", Description = "Перегляд відправок у ЕСОЗ")]
    public static readonly string EhealthSubmissionsRead = "Перегляд відправок у ЕСОЗ";

    [Display(Name = "ЕСОЗ: Підготувати пачку до підпису", Description = "ЕСОЗ: Підготувати пачку до підпису")]
    public static readonly string EhealthSignQueuePrepare = "ЕСОЗ: Підготувати пачку до підпису";

    [Display(Name = "ЕСОЗ: Поставити пачку в чергу відправки", Description = "ЕСОЗ: Поставити пачку в чергу відправки")]
    public static readonly string EhealthSignQueueSubmit = "ЕСОЗ: Поставити пачку в чергу відправки";

    [Display(Name = "ЕСОЗ: Почати пакетний підпис", Description = "ЕСОЗ: Почати пакетний підпис")]
    public static readonly string EhealthSignSessionStart = "ЕСОЗ: Почати пакетний підпис";

    [Display(Name = "ЕСОЗ: Підготувати зразки до підпису", Description = "ЕСОЗ: Підготувати зразки до підпису")]
    public static readonly string EhealthSpecimensPrepare = "ЕСОЗ: Підготувати зразки до підпису";

    [Display(Name = "ЕСОЗ: Поставити реєстрацію зразків у чергу", Description = "ЕСОЗ: Поставити реєстрацію зразків у чергу")]
    public static readonly string EhealthSpecimensSubmit = "ЕСОЗ: Поставити реєстрацію зразків у чергу";

    [Display(Name = "ЕСОЗ: Обробити вихідну чергу зараз", Description = "ЕСОЗ: Обробити вихідну чергу зараз")]
    public static readonly string EhealthOutboxRun = "ЕСОЗ: Обробити вихідну чергу зараз";

    [Display(Name = "ЕСОЗ: Повторити задачу відправки", Description = "ЕСОЗ: Повторити задачу відправки")]
    public static readonly string EhealthOutboxTaskRetry = "ЕСОЗ: Повторити задачу відправки";

    [Display(Name = "ЕСОЗ: Скасувати задачу відправки", Description = "ЕСОЗ: Скасувати задачу відправки")]
    public static readonly string EhealthOutboxTaskCancel = "ЕСОЗ: Скасувати задачу відправки";

    [Display(Name = "Перегляд шаблонів висновку", Description = "Перегляд шаблонів висновку")]
    public static readonly string ConclusionTemplatesRead = "Перегляд шаблонів висновку";

    [Display(Name = "Шаблон висновку: Зберегти", Description = "Шаблон висновку: Зберегти")]
    public static readonly string ConclusionTemplateEdit = "Шаблон висновку: Зберегти";

    [Display(Name = "Шаблон висновку: Видалити", Description = "Шаблон висновку: Видалити")]
    public static readonly string ConclusionTemplateDelete = "Шаблон висновку: Видалити";

    [Display(Name = "Перегляд висновку замовлення", Description = "Перегляд висновку замовлення")]
    public static readonly string OrderConclusionRead = "Перегляд висновку замовлення";

    [Display(Name = "Висновок замовлення: Зберегти", Description = "Висновок замовлення: Зберегти")]
    public static readonly string OrderConclusionSave = "Висновок замовлення: Зберегти";

    [Display(Name = "Перегляд погоджень страхової", Description = "Перегляд погоджень страхової")]
    public static readonly string PreauthRead = "Перегляд погоджень страхової";

    [Display(Name = "Погодження страхової: Створити запит", Description = "Погодження страхової: Створити запит")]
    public static readonly string PreauthCreate = "Погодження страхової: Створити запит";

    [Display(Name = "Погодження страхової: Погодити", Description = "Погодження страхової: Погодити")]
    public static readonly string PreauthApprove = "Погодження страхової: Погодити";

    [Display(Name = "Погодження страхової: Відхилити", Description = "Погодження страхової: Відхилити")]
    public static readonly string PreauthReject = "Погодження страхової: Відхилити";

    [Display(Name = "Погодження страхової: Скасувати", Description = "Погодження страхової: Скасувати")]
    public static readonly string PreauthCancel = "Погодження страхової: Скасувати";

    [Display(Name = "Погодження страхової: Застосувати до замовлення", Description = "Погодження страхової: Застосувати до замовлення")]
    public static readonly string PreauthApply = "Погодження страхової: Застосувати до замовлення";

    [Display(Name = "Перегляд кас, змін, фіскальних чеків і передач у фінмодуль", Description = "Перегляд кас, змін, фіскальних чеків і передач у фінмодуль")]
    public static readonly string CashRead = "Перегляд кас, змін, фіскальних чеків і передач у фінмодуль";

    [Display(Name = "Каса: Зберегти касу", Description = "Каса: Зберегти касу")]
    public static readonly string CashRegisterEdit = "Каса: Зберегти касу";

    [Display(Name = "Каса: Відкрити зміну", Description = "Каса: Відкрити зміну")]
    public static readonly string CashShiftOpen = "Каса: Відкрити зміну";

    [Display(Name = "Каса: Закрити зміну", Description = "Каса: Закрити зміну")]
    public static readonly string CashShiftClose = "Каса: Закрити зміну";

    [Display(Name = "Фіскальний чек: Підтвердити номер", Description = "Фіскальний чек: Підтвердити номер")]
    public static readonly string FiscalReceiptConfirm = "Фіскальний чек: Підтвердити номер";

    [Display(Name = "Фіскальний чек: Позначити збій", Description = "Фіскальний чек: Позначити збій")]
    public static readonly string FiscalReceiptFail = "Фіскальний чек: Позначити збій";

    [Display(Name = "Фіскальний чек: Повторити", Description = "Фіскальний чек: Повторити")]
    public static readonly string FiscalReceiptRetry = "Фіскальний чек: Повторити";

    [Display(Name = "Передача у фінмодуль: Сформувати пакет", Description = "Передача у фінмодуль: Сформувати пакет")]
    public static readonly string FinanceExportCreate = "Передача у фінмодуль: Сформувати пакет";

    [Display(Name = "Передача у фінмодуль: Позначити відправленим", Description = "Передача у фінмодуль: Позначити відправленим")]
    public static readonly string FinanceExportMarkSent = "Передача у фінмодуль: Позначити відправленим";

    [Display(Name = "Передача у фінмодуль: Підтвердити", Description = "Передача у фінмодуль: Підтвердити")]
    public static readonly string FinanceExportConfirm = "Передача у фінмодуль: Підтвердити";

    [Display(Name = "Передача у фінмодуль: Скасувати", Description = "Передача у фінмодуль: Скасувати")]
    public static readonly string FinanceExportCancel = "Передача у фінмодуль: Скасувати";

    [Display(Name = "Перегляд фінансових звітів", Description = "Перегляд фінансових звітів")]
    public static readonly string FinanceReportsRead = "Перегляд фінансових звітів";

    [Display(Name = "Перегляд розрахунків і якості зовнішніх лабораторій", Description = "Перегляд розрахунків і якості зовнішніх лабораторій")]
    public static readonly string PerformerSettlementsRead = "Перегляд розрахунків і якості зовнішніх лабораторій";

    [Display(Name = "Рахунок виконавця: Зареєструвати", Description = "Рахунок виконавця: Зареєструвати")]
    public static readonly string PerformerInvoiceCreate = "Рахунок виконавця: Зареєструвати";

    [Display(Name = "Рахунок виконавця: Звірити", Description = "Рахунок виконавця: Звірити")]
    public static readonly string PerformerInvoiceReconcile = "Рахунок виконавця: Звірити";

    [Display(Name = "Рахунок виконавця: Прийняти розбіжність", Description = "Рахунок виконавця: Прийняти розбіжність")]
    public static readonly string PerformerInvoiceResolve = "Рахунок виконавця: Прийняти розбіжність";

    [Display(Name = "Рахунок виконавця: Оплатити", Description = "Рахунок виконавця: Оплатити")]
    public static readonly string PerformerInvoicePay = "Рахунок виконавця: Оплатити";

    [Display(Name = "Рахунок виконавця: Скасувати", Description = "Рахунок виконавця: Скасувати")]
    public static readonly string PerformerInvoiceCancel = "Рахунок виконавця: Скасувати";

    [Display(Name = "Оцінка виконавця: Зберегти", Description = "Оцінка виконавця: Зберегти")]
    public static readonly string PerformerEvaluationSave = "Оцінка виконавця: Зберегти";

    [Display(Name = "Довідник платників: Видалити або перенести в архів", Description = "Довідник платників: Видалити або перенести в архів")]
    public static readonly string PayerDelete = "Довідник платників: Видалити або перенести в архів";

    [Display(Name = "Прайс-листи: Видалити або перенести в архів", Description = "Прайс-листи: Видалити або перенести в архів")]
    public static readonly string PriceListDelete = "Прайс-листи: Видалити або перенести в архів";

    [Display(Name = "Прайс-листи: Зберегти пакет послуг", Description = "Прайс-листи: Зберегти пакет послуг")]
    public static readonly string PricePackageEdit = "Прайс-листи: Зберегти пакет послуг";

    [Display(Name = "Прайс-листи: Видалити пакет послуг", Description = "Прайс-листи: Видалити пакет послуг")]
    public static readonly string PricePackageDelete = "Прайс-листи: Видалити пакет послуг";

    [Display(Name = "Прайс-листи: Імпорт цін з CSV", Description = "Прайс-листи: Імпорт цін з CSV")]
    public static readonly string PriceListPricesImport = "Прайс-листи: Імпорт цін з CSV";

    [Display(Name = "Оплата: Попередній розрахунок вартості", Description = "Оплата: Попередній розрахунок вартості")]
    public static readonly string BillingQuote = "Оплата: Попередній розрахунок вартості";

    [Display(Name = "Замовлення: Перерахувати розрахункові показники", Description = "Замовлення: Перерахувати розрахункові показники")]
    public static readonly string OrderRecalculate = "Замовлення: Перерахувати розрахункові показники";

    [Display(Name = "Тест: Прийняти спробу вимірювання", Description = "Тест: Прийняти спробу вимірювання")]
    public static readonly string OrderTestAcceptAttempt = "Тест: Прийняти спробу вимірювання";

    [Display(Name = "Перегляд журналу калібрувань", Description = "Перегляд журналу калібрувань")]
    public static readonly string CalibrationsRead = "Перегляд журналу калібрувань";

    [Display(Name = "Калібрування: Додати запис", Description = "Калібрування: Додати запис")]
    public static readonly string CalibrationCreate = "Калібрування: Додати запис";

    [Display(Name = "Калібрування: Редагувати запис", Description = "Калібрування: Редагувати запис")]
    public static readonly string CalibrationUpdate = "Калібрування: Редагувати запис";

    [Display(Name = "Калібрування: Видалити запис", Description = "Калібрування: Видалити запис")]
    public static readonly string CalibrationDelete = "Калібрування: Видалити запис";

    [Display(Name = "Перегляд журналу критичних результатів", Description = "Перегляд журналу критичних результатів")]
    public static readonly string CriticalAlertsRead = "Перегляд журналу критичних результатів";

    [Display(Name = "Критичні результати: Обробити зараз", Description = "Критичні результати: Обробити зараз")]
    public static readonly string CriticalAlertsRun = "Критичні результати: Обробити зараз";

    // --- робоче місце лаборанта й лікаря (потік bench) ---
    [Display(Name = "Шаблони підрахунку формули: ведення", Description = "Довідник шаблонів лічильника формули і мієлограми (клітини, клавіші, ціль)")]
    public static readonly string CountingTemplateManage = "Шаблони підрахунку формули: ведення";

    [Display(Name = "Словник результатів: ведення", Description = "Словник значень якісних і текстових показників (короткі коди, позначка відхилення)")]
    public static readonly string ResultDictionaryManage = "Словник результатів: ведення";

    [Display(Name = "Масове введення результату", Description = "Встановлення одного значення для кількох рядків одного показника на робочому столі")]
    public static readonly string ResultsBulkEnter = "Масове введення результату";

    [Display(Name = "Інтерпретація лікаря до результату", Description = "Коментар-інтерпретація лікаря до показника і до замовлення (друкується на бланку)")]
    public static readonly string ResultInterpretationWrite = "Інтерпретація лікаря до результату";

    [Display(Name = "Шаблони інтерпретацій: ведення", Description = "Довідник текстових блоків інтерпретації з умовами (прапорець, діапазон, комбінація показників)")]
    public static readonly string InterpretationTemplateManage = "Шаблони інтерпретацій: ведення";

    [Display(Name = "Довідник критичних значень: ведення", Description = "Перелік панічних значень лабораторії (межі, джерело, дата перегляду)")]
    public static readonly string CriticalValueManage = "Довідник критичних значень: ведення";

    [Display(Name = "Довідник критичних значень: затвердження", Description = "Затвердження переліку критичних значень завідувачем КДЛ")]
    public static readonly string CriticalValueApprove = "Довідник критичних значень: затвердження";

    [Display(Name = "Ланцюг ескалації критичних результатів", Description = "Ланки ескалації (старша медсестра, завідувач КДЛ) і хвилини до кожної")]
    public static readonly string CriticalEscalationManage = "Ланцюг ескалації критичних результатів";

    [Display(Name = "Анулювання результату", Description = "Анулювання виданого результату (помилковий зразок) з відкликанням бланка і подією для ЕМК")]
    public static readonly string ResultAnnul = "Анулювання результату";

    [Display(Name = "Згоди пацієнта на передачу даних", Description = "Фіксація й відкликання згоди пацієнта на передачу даних замовлення клініці, страховій, зовнішній лабораторії")]
    public static readonly string OrderConsentManage = "Згоди пацієнта на передачу даних";

    [Display(Name = "Права доступу: підрозділи, звіти, довідники, групи функцій", Description = "Налаштування прав за підрозділами лабораторії, окремими звітами, діями з довідниками і групами функцій (FR-TND-014)")]
    public static readonly string AccessRulesManage = "Права доступу: підрозділи, звіти, довідники, групи функцій";

    [Display(Name = "Диспетчерський пост: перегляд табло", Description = "Перегляд табло диспетчерського посту і його налаштувань (ТЗ 4776: адміністратор, лікар-лаборант, фельдшер-лаборант, завідувач)")]
    public static readonly string DispatchRead = "Диспетчерський пост: перегляд табло";

    [Display(Name = "Диспетчерський пост: налаштування панелей і порогів", Description = "Склад панелей, пороги й інтервал автооновлення диспетчерського посту (FR-TND-015)")]
    public static readonly string DispatchConfigure = "Диспетчерський пост: налаштування панелей і порогів";

    [Display(Name = "Перегляд конфіденційних результатів і даних анонімних пацієнтів", Description = "Значення конфіденційних досліджень (ВІЛ, генетика тощо) і ПІБ пацієнта анонімного (кодованого) замовлення; кожен перегляд пишеться в журнал аудиту й журнал доступу (FR-GAP-004)")]
    public static readonly string ConfidentialResultsRead = "Перегляд конфіденційних результатів і даних анонімних пацієнтів";

    [Display(Name = "Видача кодованого результату за кодом і PIN", Description = "Видача результату анонімного (кодованого) замовлення за кодом пацієнта й одноразовим PIN (FR-GAP-004.5)")]
    public static readonly string ConfidentialResultsIssue = "Видача кодованого результату за кодом і PIN";

    [Display(Name = "Журнал доступу до результатів", Description = "Перегляд і експорт журналу доступу до результатів і конфіденційних результатів (FR-GAP-005, 004.6)")]
    public static readonly string ResultAccessLogRead = "Журнал доступу до результатів";

    [Display(Name = "Невідповідності: перегляд", Description = "Журнал невідповідностей (CAPA): перегляд записів, коригувальних дій, зведення і звіту для керівництва (FR-GAP-034)")]
    public static readonly string NonconformityRead = "Невідповідності: перегляд";

    [Display(Name = "Невідповідності: реєстрація", Description = "Журнал невідповідностей (CAPA): реєстрація невідповідності вручну")]
    public static readonly string NonconformityCreate = "Невідповідності: реєстрація";

    [Display(Name = "Невідповідності: аналіз причин і коригувальні дії", Description = "Журнал невідповідностей (CAPA): редагування причини, коригувальних дій, відповідального і строку")]
    public static readonly string NonconformityUpdate = "Невідповідності: аналіз причин і коригувальні дії";

    [Display(Name = "Невідповідності: зміна стану", Description = "Журнал невідповідностей (CAPA): переведення в роботу, виконання дії, перевірка результативності, скасування")]
    public static readonly string NonconformityTransition = "Невідповідності: зміна стану";

    [Display(Name = "Невідповідності: закриття", Description = "Журнал невідповідностей (CAPA): закриття запису після перевірки результативності, налаштування журналу (завідувач)")]
    public static readonly string NonconformityClose = "Невідповідності: закриття";

    [Display(Name = "ВКЯ: довідник TEa", Description = "Довідник допустимої загальної похибки (TEa): нові версії, завантаження CLIA 2024")]
    public static readonly string QcTeaManage = "ВКЯ: довідник TEa";

    [Display(Name = "ВКЯ: застосування правил Вестгарда", Description = "Застосування набору правил Вестгарда до матеріалу (за Sigma-метрикою) і запис CAPA для σ < 3")]
    public static readonly string QcRulesApply = "ВКЯ: застосування правил Вестгарда";

    [Display(Name = "ВКЯ: зміна лоту контролю", Description = "Реєстрація нового лоту контрольного матеріалу і прийняття його цілей за власними вимірюваннями")]
    public static readonly string QcLotAccept = "ВКЯ: зміна лоту контролю";

    [Display(Name = "ВКЯ: мітки подій на карті", Description = "Ручні мітки подій на карті ВКЯ (ТО, ремонт, оновлення ПЗ)")]
    public static readonly string QcEventManage = "ВКЯ: мітки подій на карті";

    [Display(Name = "ВКЯ: невизначеність вимірювань", Description = "Невизначеність калібраторів і звіт «Невизначеність вимірювань» з підписом")]
    public static readonly string QcUncertaintyManage = "ВКЯ: невизначеність вимірювань";

    [Display(Name = "Документи якості: електронний підпис", Description = "Електронний підпис співробітника в протоколах і журналах якості")]
    public static readonly string QcSign = "Документи якості: електронний підпис";

    [Display(Name = "ЗОЯ: програми й раунди", Description = "Програми зовнішньої оцінки якості, аналіти, раунди, зразки, альтернативна оцінка")]
    public static readonly string EqaManage = "ЗОЯ: програми й раунди";

    [Display(Name = "ЗОЯ: внесення результатів", Description = "Внесення результатів зразків ЗОЯ і позначка «подано провайдеру»")]
    public static readonly string EqaResultEnter = "ЗОЯ: внесення результатів";

    [Display(Name = "ЗОЯ: оцінка й закриття раунду", Description = "Внесення/імпорт звіту провайдера, оцінка, закриття раунду з обґрунтуванням")]
    public static readonly string EqaEvaluate = "ЗОЯ: оцінка й закриття раунду";

    [Display(Name = "Зіставність приладів", Description = "Дослідження зіставності результатів між приладами й методами, висновок")]
    public static readonly string ComparabilityManage = "Зіставність приладів";

    [Display(Name = "Верифікація/валідація методик", Description = "Записи верифікації/валідації методик і лотів реагентів перед введенням у роботу")]
    public static readonly string MethodValidationManage = "Верифікація/валідація методик";

    [Display(Name = "ВКЯ: реєстр ризиків методики", Description = "Реєстр ризиків методики ВКЯ: ризик, ймовірність, наслідки, заходи")]
    public static readonly string QcRiskManage = "ВКЯ: реєстр ризиків методики";

    [Display(Name = "Обладнання: паспорт, статус і план ТО", Description = "Паспорт і документи приладу, зміна статусу (ТО, ремонт, виведення, списання), регламенти ТО")]
    public static readonly string EquipmentManage = "Обладнання: паспорт, статус і план ТО";

    [Display(Name = "Обладнання: запис у журнал і відмітка ТО", Description = "Запис події в журнал приладу (ТО, ремонт, інцидент, ПЗ, повірка), виправлення з причиною, відмітка ТО за чек-листом, перегляд look-back")]
    public static readonly string EquipmentEventCreate = "Обладнання: запис у журнал і відмітка ТО";

    [Display(Name = "Обладнання: повернення в роботу без ВКЯ", Description = "Повернення приладу в роботу після ремонту без успішної серії ВКЯ — з обґрунтуванням лікаря-лаборанта")]
    public static readonly string EquipmentReturnOverride = "Обладнання: повернення в роботу без ВКЯ";

    [Display(Name = "Склад: номенклатура, мінімуми, норми витрат", Description = "Номенклатура витратних матеріалів, мінімальні залишки, норми витрат на тест, заявки на закупівлю")]
    public static readonly string StockManage = "Склад: номенклатура, мінімуми, норми витрат";

    [Display(Name = "Склад: рух і інвентаризація", Description = "Надходження, переміщення, списання, інвентаризація витратних матеріалів")]
    public static readonly string StockMovement = "Склад: рух і інвентаризація";

    [Display(Name = "Мікробіологія: довідники WHONET, експертні правила, профілі приладів", Description = "Зіставлення кодів WHONET, експертні правила EUCAST, локалізації інфекції, профілі імпорту мікробіологічних приладів")]
    public static readonly string MicrobiologySettings = "Мікробіологія: довідники WHONET, експертні правила, профілі приладів";

    [Display(Name = "Мікробіологія: експорт у WHONET", Description = "Вивантаження ізолятів і антибіотикограм у файл WHONET/BacLink (псевдонімізовано)")]
    public static readonly string MicrobiologyWhonetExport = "Мікробіологія: експорт у WHONET";

    [Display(Name = "Мікробіологія: імпорт з приладу", Description = "Імпорт ідентифікації, МІК і сигналів гемокультур із файлу мікробіологічного приладу")]
    public static readonly string MicrobiologyInstrumentImport = "Мікробіологія: імпорт з приладу";

    [Display(Name = "ПЛР/ІФА: протоколи", Description = "Налаштування протоколів ПЛР (Ct, внутрішній контроль, крива) та ІФА (cut-off, сіра зона, валідність)")]
    public static readonly string PlateAssaySettings = "ПЛР/ІФА: протоколи";

    [Display(Name = "ПЛР/ІФА: серії", Description = "Імпорт файлу ампліфікатора / рідера, розрахунок серії і перенесення результатів")]
    public static readonly string PlateAssayRun = "ПЛР/ІФА: серії";

    [Display(Name = "Видача бланків пакетом", Description = "Друк бланків пакетом за пунктом, лікарем, організацією; акти передачі бланків; журнал доставки")]
    public static readonly string ReportBatchIssue = "Видача бланків пакетом";

    [Display(Name = "Автоматична відправка бланків: налаштування", Description = "Канал, режим і формат автоматичної відправки бланків замовнику; ручний запуск проходу")]
    public static readonly string ReportDeliverySettings = "Автоматична відправка бланків: налаштування";

    [Display(Name = "Конструктор звітів", Description = "Створення й зміна звітів конструктора (набір даних, колонки, фільтри, групування, ролі)")]
    public static readonly string ReportDesigner = "Конструктор звітів";

    [Display(Name = "Збережені звіти й розсилка за розкладом", Description = "Збереження варіантів параметрів звітів і розсилка звіту на e-mail за розкладом")]
    public static readonly string ReportSchedules = "Збережені звіти й розсилка за розкладом";

    [Display(Name = "Шаблони етикеток", Description = "Конфігуратор етикеток: розмір, поля, штрихкод, прив'язка до пункту забору і принтера")]
    public static readonly string LabelTemplates = "Шаблони етикеток";

    [Display(Name = "Редактор документів", Description = "Створення й редагування документів лабораторії (шаблони бланків, СОП, акти) у вбудованому редакторі DOCX/RTF/XLSX")]
    public static readonly string DocumentsEdit = "Редактор документів";

    [Display(Name = "Експорт усіх даних пацієнта", Description = "Вивантаження всіх даних пацієнта в машиночитному форматі (портативність, FR-GAP-073)")]
    public static readonly string PatientDataExport = "Експорт усіх даних пацієнта";

    [Display(Name = "Перегляд дублікатів пацієнтів", Description = "Перегляд дублікатів пацієнтів")]
    public static readonly string PatientDuplicatesRead = "Перегляд дублікатів пацієнтів";

    [Display(Name = "Перегляд згод пацієнта", Description = "Перегляд згод пацієнта")]
    public static readonly string PatientConsentsRead = "Перегляд згод пацієнта";

    [Display(Name = "Пацієнт: Змінити згоду", Description = "Пацієнт: Змінити згоду")]
    public static readonly string PatientConsentSet = "Пацієнт: Змінити згоду";

    [Display(Name = "Перегляд реєстру СОП", Description = "Перегляд реєстру СОП")]
    public static readonly string SopsRead = "Перегляд реєстру СОП";

    [Display(Name = "СОП: Додати версію", Description = "СОП: Додати версію")]
    public static readonly string SopCreate = "СОП: Додати версію";

    [Display(Name = "СОП: Ввести в дію", Description = "СОП: Ввести в дію")]
    public static readonly string SopActivate = "СОП: Ввести в дію";

    [Display(Name = "Перегляд чинних СОП екрана", Description = "Перегляд чинних СОП екрана")]
    public static readonly string SopsForScreenRead = "Перегляд чинних СОП екрана";

    [Display(Name = "СОП: Ознайомитися", Description = "СОП: Ознайомитися")]
    public static readonly string SopAcknowledge = "СОП: Ознайомитися";

    [Display(Name = "Перегляд журналу ознайомлень із СОП", Description = "Перегляд журналу ознайомлень із СОП")]
    public static readonly string SopAcknowledgementsRead = "Перегляд журналу ознайомлень із СОП";

    [Display(Name = "Перегляд допусків персоналу", Description = "Перегляд допусків персоналу")]
    public static readonly string CompetenciesRead = "Перегляд допусків персоналу";

    [Display(Name = "Допуск персоналу: Надати", Description = "Допуск персоналу: Надати")]
    public static readonly string CompetencyGrant = "Допуск персоналу: Надати";

    [Display(Name = "Допуск персоналу: Відкликати", Description = "Допуск персоналу: Відкликати")]
    public static readonly string CompetencyRevoke = "Допуск персоналу: Відкликати";

    [Display(Name = "Перегляд попереднього об'єднання карток пацієнта", Description = "Перегляд попереднього об'єднання карток пацієнта")]
    public static readonly string PatientMergePreview = "Перегляд попереднього об'єднання карток пацієнта";

    [Display(Name = "Пацієнт: Об'єднати картки", Description = "Пацієнт: Об'єднати картки")]
    public static readonly string PatientMerge = "Пацієнт: Об'єднати картки";

    [Display(Name = "Перегляд журналу об'єднань карток пацієнтів", Description = "Перегляд журналу об'єднань карток пацієнтів")]
    public static readonly string PatientMergesRead = "Перегляд журналу об'єднань карток пацієнтів";

    [Display(Name = "Біобанк: Видати зразок на повторне дослідження", Description = "Біобанк: Видати зразок на повторне дослідження")]
    public static readonly string BiobankRetrieve = "Біобанк: Видати зразок на повторне дослідження";

    [Display(Name = "Перегляд акта списання зразка", Description = "Перегляд акта списання зразка")]
    public static readonly string BiobankDisposalActRead = "Перегляд акта списання зразка";

    [Display(Name = "Перегляд витрат реагентів", Description = "Перегляд витрат реагентів")]
    public static readonly string ReagentConsumptionRead = "Перегляд витрат реагентів";

    [Display(Name = "Пробірка: Прив'язати рулонний штрихкод", Description = "Пробірка: Прив'язати рулонний штрихкод")]
    public static readonly string SampleExternalBarcodeBind = "Пробірка: Прив'язати рулонний штрихкод";

    [Display(Name = "Пробірка: Зняти рулонний штрихкод", Description = "Пробірка: Зняти рулонний штрихкод")]
    public static readonly string SampleExternalBarcodeUnbind = "Пробірка: Зняти рулонний штрихкод";

    [Display(Name = "Перегляд преаналітики і маршрутів кур'єра", Description = "Перегляд преаналітики і маршрутів кур'єра")]
    public static readonly string PreanalyticsRead = "Перегляд преаналітики і маршрутів кур'єра";

    [Display(Name = "Маршрут кур'єра: Створити", Description = "Маршрут кур'єра: Створити")]
    public static readonly string CourierRouteCreate = "Маршрут кур'єра: Створити";

    [Display(Name = "Маршрут кур'єра: Редагувати", Description = "Маршрут кур'єра: Редагувати")]
    public static readonly string CourierRouteUpdate = "Маршрут кур'єра: Редагувати";

    [Display(Name = "Маршрут кур'єра: Видалити", Description = "Маршрут кур'єра: Видалити")]
    public static readonly string CourierRouteDelete = "Маршрут кур'єра: Видалити";

    [Display(Name = "Маніфест: Призначити маршрут", Description = "Маніфест: Призначити маршрут")]
    public static readonly string ManifestRouteAssign = "Маніфест: Призначити маршрут";

    [Display(Name = "Маршрут кур'єра: Сканувати контрольну точку", Description = "Маршрут кур'єра: Сканувати контрольну точку")]
    public static readonly string CourierCheckpointScan = "Маршрут кур'єра: Сканувати контрольну точку";

    [Display(Name = "Перегляд транспортних контейнерів", Description = "Перегляд транспортних контейнерів")]
    public static readonly string TransportContainersRead = "Перегляд транспортних контейнерів";

    [Display(Name = "Тип тари: Створити", Description = "Тип тари: Створити")]
    public static readonly string ContainerTypeCreate = "Тип тари: Створити";

    [Display(Name = "Тип тари: Редагувати", Description = "Тип тари: Редагувати")]
    public static readonly string ContainerTypeUpdate = "Тип тари: Редагувати";

    [Display(Name = "Тип тари: Видалити або перенести в архів", Description = "Тип тари: Видалити або перенести в архів")]
    public static readonly string ContainerTypeDelete = "Тип тари: Видалити або перенести в архів";

    [Display(Name = "Контейнер: Створити", Description = "Контейнер: Створити")]
    public static readonly string ContainerCreate = "Контейнер: Створити";

    [Display(Name = "Контейнер: Видалити", Description = "Контейнер: Видалити")]
    public static readonly string ContainerDelete = "Контейнер: Видалити";

    [Display(Name = "Контейнер: Укласти пробірку", Description = "Контейнер: Укласти пробірку")]
    public static readonly string ContainerPack = "Контейнер: Укласти пробірку";

    [Display(Name = "Контейнер: Зняти пробірку", Description = "Контейнер: Зняти пробірку")]
    public static readonly string ContainerUnpack = "Контейнер: Зняти пробірку";

    [Display(Name = "Контейнер: Запечатати", Description = "Контейнер: Запечатати")]
    public static readonly string ContainerSeal = "Контейнер: Запечатати";

    [Display(Name = "Контейнер: Відправити", Description = "Контейнер: Відправити")]
    public static readonly string ContainerDispatch = "Контейнер: Відправити";

    [Display(Name = "Контейнер: Прийняти", Description = "Контейнер: Прийняти")]
    public static readonly string ContainerReceive = "Контейнер: Прийняти";

    [Display(Name = "Контейнер: Повернути тару", Description = "Контейнер: Повернути тару")]
    public static readonly string ContainerReturn = "Контейнер: Повернути тару";

    [Display(Name = "Контейнер: Позначити втраченим", Description = "Контейнер: Позначити втраченим")]
    public static readonly string ContainerMarkLost = "Контейнер: Позначити втраченим";

    [Display(Name = "Бланк: Зафіксувати копію виданого бланка", Description = "Бланк: Зафіксувати копію виданого бланка")]
    public static readonly string ReportArchiveCreate = "Бланк: Зафіксувати копію виданого бланка";

    [Display(Name = "Перегляд шаблонів бланків", Description = "Перегляд шаблонів бланків")]
    public static readonly string ReportTemplatesRead = "Перегляд шаблонів бланків";

    [Display(Name = "Шаблон бланка: Створити версію", Description = "Шаблон бланка: Створити версію")]
    public static readonly string ReportTemplateCreate = "Шаблон бланка: Створити версію";

    [Display(Name = "Шаблон бланка: Редагувати версію", Description = "Шаблон бланка: Редагувати версію")]
    public static readonly string ReportTemplateUpdate = "Шаблон бланка: Редагувати версію";

    [Display(Name = "Шаблон бланка: Активувати версію", Description = "Шаблон бланка: Активувати версію")]
    public static readonly string ReportTemplateActivate = "Шаблон бланка: Активувати версію";

    [Display(Name = "Шаблон бланка: Видалити версію", Description = "Шаблон бланка: Видалити версію")]
    public static readonly string ReportTemplateDelete = "Шаблон бланка: Видалити версію";

    [Display(Name = "Перегляд журналу групи крові і резус-фактора", Description = "Перегляд журналу групи крові і резус-фактора")]
    public static readonly string BloodGroupJournalRead = "Перегляд журналу групи крові і резус-фактора";

    [Display(Name = "Журнал відділення: Експорт XLSX", Description = "Журнал відділення: Експорт XLSX")]
    public static readonly string SectionJournalExport = "Журнал відділення: Експорт XLSX";

    [Display(Name = "Звіти: Перерахувати добову статистику", Description = "Звіти: Перерахувати добову статистику")]
    public static readonly string StatDailyRebuild = "Звіти: Перерахувати добову статистику";

    [Display(Name = "Перегляд черги сповіщень", Description = "Перегляд черги сповіщень")]
    public static readonly string NotificationsRead = "Перегляд черги сповіщень";

    [Display(Name = "Сповіщення: Повторити відправку", Description = "Сповіщення: Повторити відправку")]
    public static readonly string NotificationRetry = "Сповіщення: Повторити відправку";

    [Display(Name = "Сповіщення: Обробити чергу зараз", Description = "Сповіщення: Обробити чергу зараз")]
    public static readonly string NotificationsRun = "Сповіщення: Обробити чергу зараз";

    [Display(Name = "Сповіщення: Увімкнути або вимкнути канал", Description = "Сповіщення: Увімкнути або вимкнути канал")]
    public static readonly string NotificationChannelSet = "Сповіщення: Увімкнути або вимкнути канал";

    [Display(Name = "Перегляд послуг, кабінетів і звіту електронної черги", Description = "Перегляд послуг, кабінетів і звіту електронної черги")]
    public static readonly string QueueSetupRead = "Перегляд послуг, кабінетів і звіту електронної черги";

    [Display(Name = "Перегляд талонів електронної черги", Description = "Перегляд талонів електронної черги")]
    public static readonly string QueueTicketsRead = "Перегляд талонів електронної черги";

    [Display(Name = "Електронна черга: Зберегти послугу", Description = "Електронна черга: Зберегти послугу")]
    public static readonly string QueueServiceEdit = "Електронна черга: Зберегти послугу";

    [Display(Name = "Електронна черга: Зберегти кабінет", Description = "Електронна черга: Зберегти кабінет")]
    public static readonly string QueueRoomEdit = "Електронна черга: Зберегти кабінет";

    [Display(Name = "Талон: Видати в реєстратурі", Description = "Талон: Видати в реєстратурі")]
    public static readonly string QueueTicketIssue = "Талон: Видати в реєстратурі";

    [Display(Name = "Електронна черга: Викликати наступного", Description = "Електронна черга: Викликати наступного")]
    public static readonly string QueueCallNext = "Електронна черга: Викликати наступного";

    [Display(Name = "Талон: Повторний виклик", Description = "Талон: Повторний виклик")]
    public static readonly string QueueTicketRecall = "Талон: Повторний виклик";

    [Display(Name = "Талон: Почати обслуговування", Description = "Талон: Почати обслуговування")]
    public static readonly string QueueTicketStart = "Талон: Почати обслуговування";

    [Display(Name = "Талон: Завершити обслуговування", Description = "Талон: Завершити обслуговування")]
    public static readonly string QueueTicketDone = "Талон: Завершити обслуговування";

    [Display(Name = "Талон: Пацієнт не з'явився", Description = "Талон: Пацієнт не з'явився")]
    public static readonly string QueueTicketNoShow = "Талон: Пацієнт не з'явився";

    [Display(Name = "Талон: Повернути в чергу", Description = "Талон: Повернути в чергу")]
    public static readonly string QueueTicketReturn = "Талон: Повернути в чергу";

    [Display(Name = "Талон: Скасувати", Description = "Талон: Скасувати")]
    public static readonly string QueueTicketCancel = "Талон: Скасувати";

    [Display(Name = "Талон: Прив'язати до замовлення", Description = "Талон: Прив'язати до замовлення")]
    public static readonly string QueueTicketLinkOrder = "Талон: Прив'язати до замовлення";

    [Display(Name = "Перегляд ключів доступу до порталів", Description = "Перегляд ключів доступу до порталів")]
    public static readonly string PartnerKeysRead = "Перегляд ключів доступу до порталів";

    [Display(Name = "Ключ порталу: Видати", Description = "Ключ порталу: Видати")]
    public static readonly string PartnerKeyIssue = "Ключ порталу: Видати";

    [Display(Name = "Ключ порталу: Відкликати", Description = "Ключ порталу: Відкликати")]
    public static readonly string PartnerKeyRevoke = "Ключ порталу: Відкликати";

    [Display(Name = "Кабінет пацієнта: Видати посилання", Description = "Кабінет пацієнта: Видати посилання")]
    public static readonly string PortalLinkIssue = "Кабінет пацієнта: Видати посилання";

    [Display(Name = "Перегляд ключів застосунку пацієнта", Description = "Перегляд ключів застосунку пацієнта")]
    public static readonly string PatientAppKeysRead = "Перегляд ключів застосунку пацієнта";

    [Display(Name = "Ключ застосунку пацієнта: Видати або замінити", Description = "Ключ застосунку пацієнта: Видати або замінити")]
    public static readonly string PatientAppKeyIssue = "Ключ застосунку пацієнта: Видати або замінити";

    [Display(Name = "Ключ застосунку пацієнта: Відкликати", Description = "Ключ застосунку пацієнта: Відкликати")]
    public static readonly string PatientAppKeyRevoke = "Ключ застосунку пацієнта: Відкликати";

    [Display(Name = "Застосунок пацієнта: Керувати прив'язками профілів", Description = "Застосунок пацієнта: Керувати прив'язками профілів")]
    public static readonly string PatientAppLinkManage = "Застосунок пацієнта: Керувати прив'язками профілів";

    [Display(Name = "Інтеграції: Перегляд клієнтів, підписок і журналу доставки", Description = "Інтеграції: Перегляд клієнтів, підписок і журналу доставки")]
    public static readonly string IntegrationsRead = "Інтеграції: Перегляд клієнтів, підписок і журналу доставки";

    [Display(Name = "Інтеграції: Керувати клієнтами, ключами й підписками", Description = "Інтеграції: Керувати клієнтами, ключами й підписками")]
    public static readonly string IntegrationsManage = "Інтеграції: Керувати клієнтами, ключами й підписками";

    [Display(Name = "Перегляд патоморфології: прийом, журнал, справа, архів, форма 014/о", Description = "Перегляд патоморфології: прийом, журнал, справа, архів, форма 014/о")]
    public static readonly string PathologyRead = "Перегляд патоморфології: прийом, журнал, справа, архів, форма 014/о";

    [Display(Name = "Патоморфологія: Створити направлення", Description = "Патоморфологія: Створити направлення")]
    public static readonly string PathologyReferralCreate = "Патоморфологія: Створити направлення";

    [Display(Name = "Патоморфологія: Прийняти матеріал", Description = "Патоморфологія: Прийняти матеріал")]
    public static readonly string PathologyIntakeAccept = "Патоморфологія: Прийняти матеріал";

    [Display(Name = "Патоморфологія: Відмовити в прийомі", Description = "Патоморфологія: Відмовити в прийомі")]
    public static readonly string PathologyIntakeReject = "Патоморфологія: Відмовити в прийомі";

    [Display(Name = "Патоморфологія: Запит лікарю-направнику", Description = "Патоморфологія: Запит лікарю-направнику")]
    public static readonly string PathologyIntakeQuery = "Патоморфологія: Запит лікарю-направнику";

    [Display(Name = "Патоморфологія: Вирізка", Description = "Патоморфологія: Вирізка")]
    public static readonly string PathologyGrossSave = "Патоморфологія: Вирізка";

    [Display(Name = "Патоморфологія: Етап обробки за штрихкодом", Description = "Патоморфологія: Етап обробки за штрихкодом")]
    public static readonly string PathologyStageScan = "Патоморфологія: Етап обробки за штрихкодом";

    [Display(Name = "Патоморфологія: Етап обробки справи", Description = "Патоморфологія: Етап обробки справи")]
    public static readonly string PathologyStageAdvance = "Патоморфологія: Етап обробки справи";

    [Display(Name = "Патоморфологія: Додаткове фарбування або ІГХ", Description = "Патоморфологія: Додаткове фарбування або ІГХ")]
    public static readonly string PathologyAdditionalStudy = "Патоморфологія: Додаткове фарбування або ІГХ";

    [Display(Name = "Патоморфологія: Скельце ІГХ готове", Description = "Патоморфологія: Скельце ІГХ готове")]
    public static readonly string PathologySlideReady = "Патоморфологія: Скельце ІГХ готове";

    [Display(Name = "Патоморфологія: Зберегти висновок", Description = "Патоморфологія: Зберегти висновок")]
    public static readonly string PathologyReportSave = "Патоморфологія: Зберегти висновок";

    [Display(Name = "Патоморфологія: Попередній висновок", Description = "Патоморфологія: Попередній висновок")]
    public static readonly string PathologyReportPreliminary = "Патоморфологія: Попередній висновок";

    [Display(Name = "Патоморфологія: Підписати висновок", Description = "Патоморфологія: Підписати висновок")]
    public static readonly string PathologyReportSign = "Патоморфологія: Підписати висновок";

    [Display(Name = "Патоморфологія: Доповнення до висновку", Description = "Патоморфологія: Доповнення до висновку")]
    public static readonly string PathologyAddendum = "Патоморфологія: Доповнення до висновку";

    [Display(Name = "Патоморфологія: Повідомлення CITO", Description = "Патоморфологія: Повідомлення CITO")]
    public static readonly string PathologyCitoNotice = "Патоморфологія: Повідомлення CITO";

    [Display(Name = "Перегляд аналітики і розширеного журналу патоморфології", Description = "Перегляд аналітики і розширеного журналу патоморфології")]
    public static readonly string PathologyJournalRead = "Перегляд аналітики і розширеного журналу патоморфології";

    [Display(Name = "Патоморфологія: Видати блоки або скельця", Description = "Патоморфологія: Видати блоки або скельця")]
    public static readonly string PathologyBlockIssue = "Патоморфологія: Видати блоки або скельця";

    [Display(Name = "Патоморфологія: Повернення блоків або скелець", Description = "Патоморфологія: Повернення блоків або скелець")]
    public static readonly string PathologyBlockReturn = "Патоморфологія: Повернення блоків або скелець";

    [Display(Name = "Патоморфологія: Списати скельце", Description = "Патоморфологія: Списати скельце")]
    public static readonly string PathologySlideDispose = "Патоморфологія: Списати скельце";

    [Display(Name = "Патоморфологія: Місце зберігання блока", Description = "Патоморфологія: Місце зберігання блока")]
    public static readonly string PathologyBlockStorageSet = "Патоморфологія: Місце зберігання блока";

    [Display(Name = "Патоморфологія: Додати приміщення архіву", Description = "Патоморфологія: Додати приміщення архіву")]
    public static readonly string PathologyRoomCreate = "Патоморфологія: Додати приміщення архіву";

    [Display(Name = "Патоморфологія: Ціна методу фарбування", Description = "Патоморфологія: Ціна методу фарбування")]
    public static readonly string PathologyMethodPriceSet = "Патоморфологія: Ціна методу фарбування";

    [Display(Name = "Патоморфологія: Надіслати висновок", Description = "Патоморфологія: Надіслати висновок")]
    public static readonly string PathologyReportDispatch = "Патоморфологія: Надіслати висновок";

    [Display(Name = "Цитологія: Приготувати препарати", Description = "Цитологія: Приготувати препарати")]
    public static readonly string CytologyPrepare = "Цитологія: Приготувати препарати";

    [Display(Name = "Цитологія: Повторне приготування", Description = "Цитологія: Повторне приготування")]
    public static readonly string CytologyPrepareRepeat = "Цитологія: Повторне приготування";

    [Display(Name = "Цитологія: Скринінг", Description = "Цитологія: Скринінг")]
    public static readonly string CytologyScreening = "Цитологія: Скринінг";

    [Display(Name = "Патоморфологія: Прикріпити цифрове скельце", Description = "Патоморфологія: Прикріпити цифрове скельце")]
    public static readonly string PathologyWsiAttach = "Патоморфологія: Прикріпити цифрове скельце";

    [Display(Name = "Патоморфологія: Відкріпити цифрове скельце", Description = "Патоморфологія: Відкріпити цифрове скельце")]
    public static readonly string PathologyWsiDetach = "Патоморфологія: Відкріпити цифрове скельце";

    [Display(Name = "Патоморфологія: Результат контролю ІГХ", Description = "Патоморфологія: Результат контролю ІГХ")]
    public static readonly string PathologyIhcControlSet = "Патоморфологія: Результат контролю ІГХ";

    [Display(Name = "Патоморфологія: Розбіжність термінового і планового висновку", Description = "Патоморфологія: Розбіжність термінового і планового висновку")]
    public static readonly string PathologyCitoDiscrepancySet = "Патоморфологія: Розбіжність термінового і планового висновку";

    [Display(Name = "Патоморфологія: Відправити блок у зовнішню лабораторію", Description = "Патоморфологія: Відправити блок у зовнішню лабораторію")]
    public static readonly string PathologyBlockSendOut = "Патоморфологія: Відправити блок у зовнішню лабораторію";

    [Display(Name = "Патоморфологія: Повернення блока із зовнішньої лабораторії", Description = "Патоморфологія: Повернення блока із зовнішньої лабораторії")]
    public static readonly string PathologySendOutReturn = "Патоморфологія: Повернення блока із зовнішньої лабораторії";

    [Display(Name = "Патоморфологія: Скасувати відправку блока", Description = "Патоморфологія: Скасувати відправку блока")]
    public static readonly string PathologySendOutCancel = "Патоморфологія: Скасувати відправку блока";

    [Display(Name = "Патоморфологія: Зберегти пристрій обробки", Description = "Патоморфологія: Зберегти пристрій обробки")]
    public static readonly string PathologyDeviceEdit = "Патоморфологія: Зберегти пристрій обробки";

    [Display(Name = "Патоморфологія: Записати відповідь направника на запит", Description = "Патоморфологія: Записати відповідь направника на запит (FR-PAT-002)")]
    public static readonly string PathologyQueryAnswer = "Патоморфологія: Записати відповідь направника на запит";

    [Display(Name = "Патоморфологія: Друк етикеток справи", Description = "Патоморфологія: Друк етикеток контейнерів, касет і скелець (FR-PAT-006)")]
    public static readonly string PathologyLabelsPrint = "Патоморфологія: Друк етикеток справи";

    [Display(Name = "Патоморфологія: Закрити задачу завідувача архіву", Description = "Патоморфологія: Закрити задачу завідувача за простроченим поверненням блока (FR-PAT-072)")]
    public static readonly string PathologyArchiveTaskClose = "Патоморфологія: Закрити задачу завідувача архіву";

    [Display(Name = "Патоморфологія: Списати антитіло або реагент на скельце", Description = "Патоморфологія: Списати антитіло або реагент зі складу на скельце з лотом і строком придатності (FR-PAT-027)")]
    public static readonly string PathologyReagentWriteOff = "Патоморфологія: Списати антитіло або реагент на скельце";

    [Display(Name = "Патоморфологія: Ведення довідника МКХ-О", Description = "Патоморфологія: Додати, змінити або видалити код МКХ-О (FR-PAT-101)")]
    public static readonly string PathologyIcdoEdit = "Патоморфологія: Ведення довідника МКХ-О";

    [Display(Name = "Перегляд і відтворення інструкцій", Description = "Перегляд і відтворення інструкцій")]
    public static readonly string GuideRead = "Перегляд і відтворення інструкцій";

    [Display(Name = "Інструкції: Зберегти прогрес", Description = "Інструкції: Зберегти прогрес")]
    public static readonly string GuideProgressSave = "Інструкції: Зберегти прогрес";

    [Display(Name = "Інструкції: Повідомити про якір", Description = "Інструкції: Повідомити про якір")]
    public static readonly string GuideAnchorReport = "Інструкції: Повідомити про якір";

    [Display(Name = "Перегляд конструктора інструкцій", Description = "Перегляд конструктора інструкцій")]
    public static readonly string GuideEditorRead = "Перегляд конструктора інструкцій";

    [Display(Name = "Конструктор інструкцій: Зберегти застосунок", Description = "Конструктор інструкцій: Зберегти застосунок")]
    public static readonly string GuideAppSave = "Конструктор інструкцій: Зберегти застосунок";

    [Display(Name = "Конструктор інструкцій: Створити папку", Description = "Конструктор інструкцій: Створити папку")]
    public static readonly string GuideFolderCreate = "Конструктор інструкцій: Створити папку";

    [Display(Name = "Конструктор інструкцій: Редагувати папку", Description = "Конструктор інструкцій: Редагувати папку")]
    public static readonly string GuideFolderUpdate = "Конструктор інструкцій: Редагувати папку";

    [Display(Name = "Конструктор інструкцій: Видалити папку", Description = "Конструктор інструкцій: Видалити папку")]
    public static readonly string GuideFolderDelete = "Конструктор інструкцій: Видалити папку";

    [Display(Name = "Конструктор інструкцій: Перемістити папку", Description = "Конструктор інструкцій: Перемістити папку")]
    public static readonly string GuideFolderMove = "Конструктор інструкцій: Перемістити папку";

    [Display(Name = "Конструктор інструкцій: Створити інструкцію", Description = "Конструктор інструкцій: Створити інструкцію")]
    public static readonly string GuideScenarioCreate = "Конструктор інструкцій: Створити інструкцію";

    [Display(Name = "Конструктор інструкцій: Редагувати інструкцію", Description = "Конструктор інструкцій: Редагувати інструкцію")]
    public static readonly string GuideScenarioUpdate = "Конструктор інструкцій: Редагувати інструкцію";

    [Display(Name = "Конструктор інструкцій: Видалити інструкцію", Description = "Конструктор інструкцій: Видалити інструкцію")]
    public static readonly string GuideScenarioDelete = "Конструктор інструкцій: Видалити інструкцію";

    [Display(Name = "Конструктор інструкцій: Копіювати інструкцію", Description = "Конструктор інструкцій: Копіювати інструкцію")]
    public static readonly string GuideScenarioDuplicate = "Конструктор інструкцій: Копіювати інструкцію";

    [Display(Name = "Конструктор інструкцій: Зберегти кроки", Description = "Конструктор інструкцій: Зберегти кроки")]
    public static readonly string GuideStepsReplace = "Конструктор інструкцій: Зберегти кроки";

    [Display(Name = "Конструктор інструкцій: Зберегти змінні", Description = "Конструктор інструкцій: Зберегти змінні")]
    public static readonly string GuideVariablesReplace = "Конструктор інструкцій: Зберегти змінні";

    [Display(Name = "Конструктор інструкцій: Опублікувати інструкцію", Description = "Конструктор інструкцій: Опублікувати інструкцію")]
    public static readonly string GuideScenarioPublish = "Конструктор інструкцій: Опублікувати інструкцію";

    [Display(Name = "Конструктор інструкцій: Зняти інструкцію з публікації", Description = "Конструктор інструкцій: Зняти інструкцію з публікації")]
    public static readonly string GuideScenarioUnpublish = "Конструктор інструкцій: Зняти інструкцію з публікації";

    [Display(Name = "Конструктор інструкцій: Імпорт", Description = "Конструктор інструкцій: Імпорт")]
    public static readonly string GuideImport = "Конструктор інструкцій: Імпорт";

    [Display(Name = "Конструктор інструкцій: Створити набір", Description = "Конструктор інструкцій: Створити набір")]
    public static readonly string GuideSetCreate = "Конструктор інструкцій: Створити набір";

    [Display(Name = "Конструктор інструкцій: Редагувати набір", Description = "Конструктор інструкцій: Редагувати набір")]
    public static readonly string GuideSetUpdate = "Конструктор інструкцій: Редагувати набір";

    [Display(Name = "Конструктор інструкцій: Видалити набір", Description = "Конструктор інструкцій: Видалити набір")]
    public static readonly string GuideSetDelete = "Конструктор інструкцій: Видалити набір";

    [Display(Name = "Конструктор інструкцій: Зберегти склад набору", Description = "Конструктор інструкцій: Зберегти склад набору")]
    public static readonly string GuideSetItemsReplace = "Конструктор інструкцій: Зберегти склад набору";

    [Display(Name = "Конструктор інструкцій: Редагувати якір", Description = "Конструктор інструкцій: Редагувати якір")]
    public static readonly string GuideAnchorUpdate = "Конструктор інструкцій: Редагувати якір";

    [Display(Name = "Конструктор інструкцій: Прийняти звіт про якір", Description = "Конструктор інструкцій: Прийняти звіт про якір")]
    public static readonly string GuideAnchorReportAccept = "Конструктор інструкцій: Прийняти звіт про якір";

    [Display(Name = "Конструктор інструкцій: Завантажити медіа", Description = "Конструктор інструкцій: Завантажити медіа")]
    public static readonly string GuideMediaUpload = "Конструктор інструкцій: Завантажити медіа";

    [Display(Name = "Пошта направлень: перегляд карток РМК", Description = "Перегляд реєстру реєстраційно-моніторингових карток вхідних листів лабораторної скриньки, тексту листа, вкладень і відповідей")]
    public static readonly string MailCardsRead = "Пошта направлень: перегляд карток РМК";

    [Display(Name = "Пошта направлень: опрацювання картки", Description = "Опитування скриньки (IMAP), зміна статусу, відповідального й платника картки РМК, створення направлення з вкладення листа")]
    public static readonly string MailCardsProcess = "Пошта направлень: опрацювання картки";

    [Display(Name = "Пошта направлень: відповідь на лист", Description = "Відповідь на лист картки РМК з ЛІС через SMTP каналу сповіщень")]
    public static readonly string MailCardsReply = "Пошта направлень: відповідь на лист";

    [Display(Name = "ЄСОЗ: зіставлення лікарів і організацій, створення персони", Description = "Ручне зіставлення лікаря й організації з е-направлення з довідниками ЛІС, видалення зіставлення, створення персони пацієнта в ЄСОЗ")]
    public static readonly string EhealthPartyMapManage = "ЄСОЗ: зіставлення лікарів і організацій, створення персони";
    [Display(Name = "Довідник знижок і промокодів", Description = "Ведення довідника знижок: соціальні категорії, акції, промокоди, ліміти використань")]
    public static readonly string DiscountManage = "Довідник знижок і промокодів";

    [Display(Name = "Замовлення: знижка з довідника або за промокодом", Description = "Застосування і зняття знижки замовлення з довідника або за промокодом")]
    public static readonly string OrderDiscountApply = "Замовлення: знижка з довідника або за промокодом";

    [Display(Name = "Замовлення: ручна знижка з причиною", Description = "Ручна знижка замовлення у відсотках або сумою — з обов'язковою причиною (аудит)")]
    public static readonly string OrderDiscountManual = "Замовлення: ручна знижка з причиною";

    [Display(Name = "Платник: замовлення понад кредитний ліміт", Description = "Дозвіл створити замовлення понад кредитний ліміт платника в режимі BLOCK — із причиною (аудит)")]
    public static readonly string PayerCreditOverride = "Платник: замовлення понад кредитний ліміт";
    [Display(Name = "Пункти забору: профіль", Description = "Пункти забору (FR-PRE-001): адреса, графік, відповідальна медсестра, маршрут кур'єра, типовий набір тари")]
    public static readonly string CollectionPointEdit = "Пункти забору: профіль";

    [Display(Name = "PWA кур'єра: синхронізація сканувань", Description = "Сканування передач кур'єром із геоміткою й температурою, офлайн-черга (FR-GAP-071)")]
    public static readonly string CourierSync = "PWA кур'єра: синхронізація сканувань";

    [Display(Name = "Простій: резервний пул штрихкодів", Description = "Видача пункту забору резервного діапазону штрихкодів на час простою ЛІС (FR-TL-023)")]
    public static readonly string ReserveBarcodeIssue = "Простій: резервний пул штрихкодів";

    [Display(Name = "Простій: замовлення заднім числом", Description = "Реєстрація замовлення за резервним штрихкодом із фактичним часом забору після простою (FR-TL-023)")]
    public static readonly string DowntimeBackdatedEntry = "Простій: замовлення заднім числом";

    [Display(Name = "Простій: звірка після відновлення", Description = "Екран «Після простою»: інцидент простою, позначка «звірено» і запис у CAPA (FR-TL-024)")]
    public static readonly string DowntimeReconcile = "Простій: звірка після відновлення";

    [Display(Name = "Робочі штативи", Description = "Штативи відділення й аналізатора: розміщення проб за позиціями, карта штатива, звільнення (FR-TND-025)")]
    public static readonly string WorkRackManage = "Робочі штативи";

    [Display(Name = "Офлайн-синхронізація пункту забору", Description = "Завантаження офлайн-реєстрацій пункту забору, розв'язання конфліктів синхронізації (FR-TND-006)")]
    public static readonly string OfflineSyncManage = "Офлайн-синхронізація пункту забору";

    [Display(Name = "Біобанк: політика зберігання зразків", Description = "Політика зберігання зразків за підрозділом і біоматеріалом: термін і температура (FR-GAP-050)")]
    public static readonly string RetentionPolicyManage = "Біобанк: політика зберігання зразків";

    [Display(Name = "Біобанк: акт утилізації зразків", Description = "Список «до утилізації» й акти утилізації зразків із простроченим строком зберігання (FR-GAP-050)")]
    public static readonly string SampleDisposalAct = "Біобанк: акт утилізації зразків";
    [Display(Name = "Кошик: перегляд і відновлення", Description = "Перегляд видалених записів довідників і відновлення з кошика з аудитом RESTORE (FR-TND-003)")]
    public static readonly string RecycleBinManage = "Кошик: перегляд і відновлення";

    [Display(Name = "Кошик: остаточне видалення", Description = "Остаточне видалення запису з кошика (FR-TND-003)")]
    public static readonly string RecycleBinPurge = "Кошик: остаточне видалення";

    [Display(Name = "Майстер першого запуску", Description = "Статус кроків першого запуску й завантаження системного шаблону довідників у порожню організацію (FR-ADM-007, FR-TEN-004)")]
    public static readonly string FirstRunSetup = "Майстер першого запуску";
    // --- пакет 3.10 «Платформа» ---
    [Display(Name = "Моніторинг: перегляд", Description = "Стан шлюзу аналізаторів, резервного копіювання і сповіщення моніторингу (FR-GAP-074)")]
    public static readonly string MonitoringRead = "Моніторинг: перегляд";

    [Display(Name = "Моніторинг: керування сповіщеннями", Description = "Підтвердження сповіщень моніторингу і ручна перевірка умов (FR-GAP-074)")]
    public static readonly string MonitoringManage = "Моніторинг: керування сповіщеннями";

    [Display(Name = "Обслуговування БД", Description = "Утиліти БД: резервна копія за запитом, перевірка відновлення, цілісність, VACUUM/ANALYZE, архівування журналу аудиту")]
    public static readonly string DbMaintenanceManage = "Обслуговування БД";

    [Display(Name = "Оновлення ЛІС", Description = "Версія й оновлення: перевірка нової версії, підготовка оновлення з резервною копією; облік ліцензій і використання")]
    public static readonly string SystemUpdateManage = "Оновлення ЛІС";

    [Display(Name = "Звернення до підтримки: керування", Description = "Зміна стану звернень до служби підтримки, примітка підтримки, боти підтримки Viber/Telegram")]
    public static readonly string SupportManage = "Звернення до підтримки: керування";

    [Display(Name = "Міграція з LIS TerraLab", Description = "Імпорт довідників, контрагентів, пацієнтів і результатів з вивантаження LIS TerraLab: пробний прогін, звіт відповідностей, застосування (FR-TND-040)")]
    public static readonly string LegacyMigrationManage = "Міграція з LIS TerraLab";

    [Display(Name = "Паспорт приладів: звірка парку", Description = "Звірка парку приладів замовника з каталогом профілів коннектора, паспорти приладів (FR-TND-042)")]
    public static readonly string FleetCheckRun = "Паспорт приладів: звірка парку";
    [Display(Name = "Ресурси послуги: ведення", Description = "Ставки посад, приладів і приміщень; персонал, обладнання, приміщення й умови на одне виконання показника")]
    public static readonly string ServiceResourceManage = "Ресурси послуги: ведення";

    [Display(Name = "Технологічні карти: ведення", Description = "Маршрути виконання послуг: етапи, нормативи часу, чек-листи, реакції")]
    public static readonly string RouteManage = "Технологічні карти: ведення";

    [Display(Name = "Контроль маршрутів", Description = "Причини відхилень, закриття порушень, ручна ескалація, фіксація реакцій етапу, запуск проходу ескалації")]
    public static readonly string RouteControl = "Контроль маршрутів";

    [Display(Name = "Журнал подій маршрутів: експорт", Description = "Вивантаження журналу подій виконання (CSV) для аналізу процесів")]
    public static readonly string RouteAnalyticsExport = "Журнал подій маршрутів: експорт";

    [Display(Name = "Зайнятість ресурсів: перегляд", Description = "Аналіз завантаженості приладів, персоналу, пунктів забору, прогноз реагентів, теплові карти й рекомендації (FR-UTL-001…010)")]
    public static readonly string UtilizationRead = "Зайнятість ресурсів: перегляд";

    [Display(Name = "Зайнятість ресурсів: експорт", Description = "Вивантаження аналітики зайнятості ресурсів у CSV/XLSX (FR-UTL-009)")]
    public static readonly string UtilizationExport = "Зайнятість ресурсів: експорт";

    [Display(Name = "Масове надходження: реєстрація", Description = "Швидка реєстрація тимчасових карток постраждалих з CITO-панеллю, пачка етикеток, ідентифікація тимчасової картки")]
    public static readonly string MassCasualtyRegister = "Масове надходження: реєстрація";

    [Display(Name = "Масове надходження: склад панелі", Description = "Налаштування складу CITO-панелі «Травма»")]
    public static readonly string MassCasualtyPanelEdit = "Масове надходження: склад панелі";

    [Display(Name = "Пульт показу", Description = "Скидання демонстраційних даних стенду та сценарні події показу (лише адміністратор стенду)")]
    public static readonly string StandConsoleManage = "Пульт показу";
    [Display(Name = "Показники лабораторії: перегляд", Description = "Дашборд керівника: TAT за етапами й відділеннями, CITO, навантаження, брак і повтори, автоверифікація, критичні значення, структура замовлень, ВКЯ")]
    public static readonly string AnalyticsKpiView = "Показники лабораторії: перегляд";

    [Display(Name = "Економіка тесту: перегляд", Description = "Собівартість тесту за нормами витрат, фактичне списання проти нормативного, невраховані втрати")]
    public static readonly string AnalyticsEconomicsView = "Економіка тесту: перегляд";

    [Display(Name = "Антибіотикограма закладу: перегляд", Description = "Кумулятивна антибіотикограма за правилом першого ізоляту, звіт PDF/XLSX")]
    public static readonly string MicrobiologyAntibiogramView = "Антибіотикограма закладу: перегляд";

    [Display(Name = "Епідмоніторинг: перегляд", Description = "Сигнали кластерів резистентних ізолятів за відділеннями")]
    public static readonly string EpiSignalsView = "Епідмоніторинг: перегляд";

    [Display(Name = "Епідмоніторинг: розгляд сигналів і правила", Description = "Зміна статусу сигналу, налаштування правил кластерів, повторна перевірка")]
    public static readonly string EpiSignalsManage = "Епідмоніторинг: розгляд сигналів і правила";

    static ApplicationOperations()
    {
        var type = typeof(ApplicationOperations);
        var fields = type.GetFields(BindingFlags.Static | BindingFlags.Public);
        foreach (var fieldInfo in fields.Where(x => x.FieldType == typeof(string)))
        {
            var operationData = new ApplicationOperationData
            {
                OperationName = fieldInfo.Name
            };
            _operations.Add(operationData);

            if (fieldInfo.GetCustomAttributes(typeof(DisplayAttribute), false).FirstOrDefault() is not DisplayAttribute displayAttr)
            {
                operationData.OperationCaption = fieldInfo.GetValue(null)?.ToString();
            }
            else
            {
                operationData.OperationCaption = displayAttr.Name;
                operationData.OperationDescription = displayAttr.Description;
            }
        }
    }

    public static IEnumerable<ApplicationOperationData> GetDeclaredOperations() => _operations;

    public class ApplicationOperationData
    {
        public string OperationName { get; set; } = "";
        public string? OperationCaption { get; set; }
        public string? OperationDescription { get; set; }
    }
}
