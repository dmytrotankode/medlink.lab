// =============================================================================
// Електронна черга демо-організації ХОКЛ (ПР-2, виділено з HoklScreensSeeder): довідник послуг (кнопки кіоску) і кабінетів та профіль
// демо-доби. Талони доби генерує QueueDaySeeder (спільний для організацій стенду); тут — лише дані ХОКЛ. Остаточний перелік кнопок кіоску
// й кабінетів погоджується з лабораторією (нарада 04.12, п. 25). Наявні послуги й кабінети не перейменовуються (QueueDaySeeder.EnsureDirectoryAsync).
// =============================================================================
using MedLink.LIS.Api.Data.Entities;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public static class HoklQueueSeeder
{
    public static readonly QueueDayProfile Profile = new()
    {
        Key = "hokl",
        Services = new QueueServiceSpec[]
        {
            new("BLD", "Здати кров", QueueServiceKinds.Blood, 15, 1, 0.52),
            new("MAT", "Інший біоматеріал", QueueServiceKinds.Material, 10, 2, 0.15),
            new("RES", "Отримати результат", QueueServiceKinds.Results, 5, 3, 0.18),
            // пільгова кнопка кіоску: талони з пріоритетом «пільгова категорія», обслуговують процедурні кабінети
            new("BLP", "Пільгова категорія / ветеран", QueueServiceKinds.Blood, 10, 4, 0.15, QueuePriorities.Benefit)
        },
        Rooms = new QueueRoomSpec[]
        {
            new("P1", "Процедурний № 1", "BLD,BLP"),
            new("P2", "Процедурний № 2", "BLD,BLP,MAT"),
            new("BIO", "Прийом біоматеріалу", "MAT"),
            new("W1", "Вікно реєстрації 1", "RES,MAT"),
            new("W2", "Вікно реєстрації 2", "RES,MAT")
        },
        TicketsPerDay = 70, Bookings = 7,
        DeskEmployeeId = HoklDemoSeeder.EmployeeId("registrar"),
        StaffEmployeeIds = new[] { HoklDemoSeeder.EmployeeId("nurse"), HoklDemoSeeder.EmployeeId("registrar") }
    };
}
