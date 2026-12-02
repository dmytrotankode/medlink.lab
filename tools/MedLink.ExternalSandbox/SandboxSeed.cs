namespace MedLink.ExternalSandbox;

/// <summary>Початкові дані емулятора: е-направлення ЄСОЗ і поліси страхових. Додаються, якщо їх ще немає у стані.</summary>
public static class SandboxSeed
{
    private sealed record Ref(string Id, string Requisition, string PatientId, string Ipn, string LastName, string Gender, string Service, string ServiceName, int ExpiresInDays, string? ProgramId = null);

    private static readonly Ref[] Referrals =
    {
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a01", "0002-2026-K4P9", "0b000000-0000-0000-0000-000000000003", "3012456789", "Коваленко", "female", "LAB-CBC", "Загальний аналіз крові", 30),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a02", "0003-2026-D2X7", "0b000000-0000-0000-0000-000000000004", "2987654310", "Шевчук", "male", "LAB-CBC", "Загальний аналіз крові", 30),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a03", "4H7M-2P9K-X1E3-8T5A", "8d0e3c55-1a2b-4c3d-8e4f-5a6b7c8d9e01", "3156789012", "Бондаренко", "female", "LAB-BIO", "Біохімічний аналіз крові", 21),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a04", "7K2E-9M4P-3X8T-1A6H", "8d0e3c55-1a2b-4c3d-8e4f-5a6b7c8d9e02", "2845671230", "Ткаченко", "male", "LAB-GLU", "Глюкоза крові", 14),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a05", "5P8X-1E7K-4T2M-9H3A", "8d0e3c55-1a2b-4c3d-8e4f-5a6b7c8d9e03", "3398012345", "Мельник", "female", "LAB-TSH", "Тиреотропний гормон (ТТГ)", 30),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a06", "2T6A-8H1M-5K9P-3X7E", "8d0e3c55-1a2b-4c3d-8e4f-5a6b7c8d9e04", "2701234598", "Кравченко", "male", "LAB-COAG", "Коагулограма", 10, "7b5f1d2e-3c4a-4b6d-8e9f-0a1b2c3d4e5f"),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a07", "9E3K-6T2X-7A4P-1M8H", "8d0e3c55-1a2b-4c3d-8e4f-5a6b7c8d9e05", "3467890123", "Олійник", "female", "LAB-UA", "Загальний аналіз сечі", 7),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a08", "3M9H-4A1E-8P6T-2K5X", "8d0e3c55-1a2b-4c3d-8e4f-5a6b7c8d9e06", "2956781234", "Лисенко", "male", "LAB-HBA1C", "Глікований гемоглобін (HbA1c)", 30),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a09", "8A5T-3H7K-1X9E-6P2M", "8d0e3c55-1a2b-4c3d-8e4f-5a6b7c8d9e07", "3201987654", "Савченко", "female", "LAB-LIPID", "Ліпідограма", -3),
        new("6f1c2a40-5b0e-4f7e-9a21-0c3d5e7f9a10", "1X4P-7M2H-9T5A-3E8K", "8d0e3c55-1a2b-4c3d-8e4f-5a6b7c8d9e08", "2789012367", "Руденко", "male", "LAB-CRP", "С-реактивний білок", 30)
    };

    public static void Apply(SandboxState s)
    {
        var today = DateTime.UtcNow.Date;
        foreach (var r in Referrals)
        {
            if (s.EhServiceRequests.ContainsKey(r.Id)) continue;
            s.EhServiceRequests[r.Id] = new EhServiceRequest
            {
                Id = r.Id, Requisition = r.Requisition, PatientId = r.PatientId, PatientIpn = r.Ipn, LastName = r.LastName, Gender = r.Gender,
                ServiceCode = r.Service, ServiceName = r.ServiceName, ExpirationDate = today.AddDays(r.ExpiresInDays), ProgramId = r.ProgramId,
                ProgramProcessingStatus = r.ProgramId == null ? null : "new", Status = r.ExpiresInDays < 0 ? "expired" : "active"
            };
        }

        void Policy(string number, string insurer, string program, string programName, string? lastName, string? birth, int fromDays, int toDays, decimal franchise, bool blocked = false)
        {
            if (s.Policies.ContainsKey(number)) return;
            s.Policies[number] = new PolicyRec
            {
                Number = number, Insurer = insurer, ProgramCode = program, ProgramName = programName, LastName = lastName, BirthDate = birth,
                ValidFrom = new DateTime(today.Year, 1, 1).AddDays(fromDays), ValidTo = new DateTime(today.Year, 12, 31).AddDays(toDays), FranchiseAmount = franchise, Blocked = blocked
            };
        }
        Policy("IN-2026-55410", "INGO", "INGO-BASIC", "ІНГО Базова", null, null, 0, 0, 150m);
        Policy("IN-2026-55411", "INGO", "INGO-BASIC", "ІНГО Базова", null, null, -365, -365, 150m);
        Policy("IN-2026-60012", "INGO", "INGO-PREMIUM", "ІНГО Преміум", null, null, 0, 0, 0m);
        Policy("IN-2026-60013", "INGO", "INGO-BASIC", "ІНГО Базова", null, null, 0, 0, 150m, blocked: true);
        Policy("UQ-778812", "UNIQA", "UNIQA-GOLD", "УНІКА Gold", null, null, 0, 0, 0m);
        Policy("UQ-778813", "UNIQA", "UNIQA-GOLD", "УНІКА Gold", null, null, -365, -365, 0m);
        Policy("AR-2026-10077", "ARX", "ARX-OPTIMA", "ARX Оптима", null, null, 0, 0, 200m);
    }
}
