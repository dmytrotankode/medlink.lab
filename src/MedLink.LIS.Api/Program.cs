using System.Text.Json.Serialization;
using Core.Security.Models;
using Core.Services;
using Core.Services.DistributedCacheService;
using MedLink.Guide;
using Core.ThirdParty.Redis;
using MedLink.LIS.Api.Configuration;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Filters;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.ApplicationServices;
using MedLink.LIS.Api.Services.Identity;
using MedLink.LIS.Api.Services.Parsing;
using MedLink.LIS.Api.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

static string ConnectionString(IConfiguration cfg) => cfg.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");
builder.Services.AddSingleton<ITenantContext, TenantContext>();
builder.Services.AddSingleton<IDivisionContext, DivisionContext>();
var pgQuery = new PgQuerySettings { Collation = builder.Configuration["Database:Collation"] ?? "uk-x-icu" };
if (string.IsNullOrWhiteSpace(pgQuery.Collation)) pgQuery.Collation = null;
builder.Services.AddSingleton(pgQuery);
builder.Services.AddSignalR();
builder.Services.AddSingleton<MedLink.LIS.Api.Services.Realtime.IDispatchNotifier, MedLink.LIS.Api.Services.Realtime.DispatchNotifier>();
builder.Services.AddSingleton<MedLink.LIS.Api.Services.Realtime.IStaffAlertNotifier, MedLink.LIS.Api.Services.Realtime.StaffAlertNotifier>();
builder.Services.AddSingleton<MedLink.LIS.Api.Services.Realtime.DispatchChangeInterceptor>();
builder.Services.AddDbContext<LisDbContext>((sp, o) => o.UseNpgsql(ConnectionString(sp.GetRequiredService<IConfiguration>())).AddInterceptors(new PgQueryInterceptor(pgQuery), sp.GetRequiredService<MedLink.LIS.Api.Services.Realtime.DispatchChangeInterceptor>()));
builder.Services.AddScoped<MedLink.Guide.IGuideUserResolver, LisGuideUserResolver>();
builder.Services.AddGuide(builder.Configuration, o =>
{
    o.ConfigureDb = (sp, db) => db.UseNpgsql(sp.GetRequiredService<LisDbContext>().Database.GetDbConnection()).AddInterceptors(new PgQueryInterceptor(pgQuery));
    o.PrepareDb = (sp, db) =>
    {
        var transaction = sp.GetRequiredService<LisDbContext>().Database.CurrentTransaction;
        if (transaction != null) db.Database.UseTransaction(transaction.GetDbTransaction());
    };
    if (!o.SuperRoles.Contains(LabRoles.Admin)) o.SuperRoles.Add(LabRoles.Admin);
});

builder.Services.AddMemoryCache();
builder.Services.AddLocalization();
builder.Services.AddStackExchangeRedisCache(o => o.Configuration = builder.Configuration.GetConnectionString("Redis"));
builder.Services.AddHttpContextAccessor();
builder.Services.Configure<MedLink.LIS.Api.Services.Mis.MisOptions>(builder.Configuration.GetSection(MedLink.LIS.Api.Services.Mis.MisOptions.SectionName));
builder.Services.AddHttpClient(nameof(MedLink.LIS.Api.Services.Mis.EvomisMisDirectory));
builder.Services.AddScoped<MedLink.LIS.Api.Services.Mis.EvomisMisDirectory>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Mis.IMisDirectory, MedLink.LIS.Api.Services.Mis.ConfiguredMisDirectory>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Mis.OrganizationImportService>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Mis.EmployeeImportService>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Mis.MisRoleCatalog>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Mis.EmployeeProfileReader>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Mis.MisDirectoryRefreshService>();
builder.Services.AddHttpClient<IIdentityAccountDirectory, IdentityAccountDirectory>(client =>
{
    var authority = builder.Configuration["Identity:Authority"];
    if (!string.IsNullOrWhiteSpace(authority)) client.BaseAddress = new Uri(authority.TrimEnd('/') + "/");
});
builder.Services.AddHybridJwtAndReferenceTokenAuthentication(builder.Configuration);
ConfigureCors(builder.Services, builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IRedisDatabaseProvider, RedisDatabaseProvider>();
builder.Services.AddScoped<IDistributedCacheService, DistributedCacheService>();
builder.Services.AddScoped<ISecurityDbContext>(sp => sp.GetRequiredService<LisDbContext>());
builder.Services.AddScoped<IUserInfoService, UserInfoService>();
builder.Services.AddScoped<AccountService>();

builder.Services.AddControllers(o => { MedLink.LIS.Api.Infrastructure.ValidationLocalization.Configure(o); o.Filters.Add<ApiAuthorizationFilter>(); o.Filters.Add<AccessRulesFilter>(); o.Filters.Add<MedLink.LIS.Api.Services.Platform.UsageTrackingFilter>(); }) // AccessRulesFilter: права за підрозділами, групами, довідниками, звітами (FR-TND-014)
    .AddJsonOptions(o =>
    {
        o.AllowInputFormatterExceptionMessages = false; // технічні англійські тексти серіалізатора не показуються користувачу
        o.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        o.JsonSerializerOptions.TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver { Modifiers = { PersonalDataAccess.ModifyJson } };
    })
    .ConfigureApiBehaviorOptions(o =>
    {
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var localizer = ctx.HttpContext.RequestServices.GetRequiredService<IStringLocalizer<ApiText>>();
            var invalidValue = localizer["Errors.Validation.InvalidValue"].Value;
            var errors = ctx.ModelState.Where(kv => kv.Value?.Errors.Count > 0)
                .ToDictionary(kv => kv.Key, kv => kv.Value!.Errors.Select(e => MedLink.LIS.Api.Infrastructure.ValidationLocalization.Message(e.ErrorMessage, invalidValue)).Distinct().ToArray());
            var pd = new ProblemDetails { Type = "https://httpstatuses.com/400", Title = localizer["Errors.Validation.Title"].Value, Status = 400, Detail = localizer["Errors.Validation.Detail"].Value, Instance = ctx.HttpContext.Request.Path };
            pd.Extensions["errors"] = errors;
            return new BadRequestObjectResult(pd) { ContentTypes = { "application/problem+json" } };
        };
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = ApiText.Swagger.ApiTitle,
        Version = "v1",
        Description = ApiText.Swagger.ApiDescription
    });
    c.OperationFilter<SwaggerHeaderFilter>();
    var xml = Path.Combine(AppContext.BaseDirectory, "MedLink.LIS.Api.xml");
    if (File.Exists(xml)) c.IncludeXmlComments(xml, true);
    c.CustomSchemaIds(t => t.FullName!.Replace("+", "."));
});

builder.Services.AddScoped<ICurrentEmployee, CurrentEmployee>();
builder.Services.AddScoped<IClinicSettings, ClinicSettings>();
builder.Services.AddScoped<IRolePolicy, RolePolicy>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<INumeratorService, NumeratorService>();
builder.Services.AddScoped<OrderStateService>();
builder.Services.AddScoped<TubePlanService>();
builder.Services.AddScoped<OrgDictionaryService>();
builder.Services.AddScoped<SendOutService>();
MedLink.LIS.Api.Services.Ehealth.EhealthServiceCollectionExtensions.AddEhealthIntegration(builder);
MedLink.LIS.Api.Services.MedLinkBridge.MedLinkBridgeServiceCollectionExtensions.AddMedLinkBridge(builder); // міст до МІС, вимкнено за замовчуванням (Lab:MedLink:Enabled)
builder.Services.AddScoped<IEhealthReferralGateway, EhealthReferralGateway>();
builder.Services.AddScoped<ReferralService>();
builder.Services.AddScoped<BillingService>();
builder.Services.AddScoped<ClientService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<SampleService>();
builder.Services.AddScoped<ReagentConsumptionService>();
builder.Services.AddScoped<CalibrationService>();
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<CriticalAlertEngine>();
builder.Services.AddHostedService<CriticalAlertWorker>();
builder.Services.AddSingleton<CitoSlaEngine>();
builder.Services.AddHostedService<CitoSlaWorker>(); // CITO КДЛ: порушення строку видачі — завідувачу (FR-REG-004)
builder.Services.AddHostedService<CapaReminderWorker>(); // нагадування про строки коригувальних дій CAPA (FR-GAP-034.5)
builder.Services.AddScoped<CitoSlaService>();
builder.Services.AddScoped<DutyService>();
builder.Services.AddSingleton<MisJobsEngine>();
builder.Services.AddHostedService<MisJobsWorker>(); // словник інтервенцій за розкладом, автопереназначення офлайн, розклади призначень МІС
builder.Services.AddScoped<CriticalAlertService>();
builder.Services.AddScoped<CriticalAckService>();
builder.Services.AddScoped<QualityRegistryService>();
builder.Services.AddScoped<PatientMergeService>();
builder.Services.AddScoped<MassCasualtyService>();
builder.Services.AddScoped<DistrictAnalyticsService>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.StandConsoleService>();
builder.Services.AddScoped<ResultPipelineService>();
builder.Services.AddScoped<WorklistService>();
builder.Services.AddScoped<AccessControlService>(); // права за підрозділами, звітами, довідниками, групами функцій (FR-TND-014)
builder.Services.AddScoped<DispatchPostService>(); // диспетчерський пост (FR-TND-015)
builder.Services.AddScoped<NonconformityService>(); // журнал невідповідностей і коригувальні дії (CAPA), FR-GAP-034
builder.Services.AddScoped<ConfidentialIssueService>(); // видача кодованого результату за кодом і PIN, журнал доступу (FR-GAP-004.5, 004.6)
builder.Services.AddScoped<QcService>();
builder.Services.AddScoped<QcSignatureService>(); // ел. підписи в документах якості, FR-GAP-042
builder.Services.AddScoped<QcEventService>(); // мітки подій на карті ВКЯ, FR-QC-016
builder.Services.AddScoped<QcQualityService>(); // TEa, Sigma, невизначеність, EWMA, зміна лоту, FR-QC-010…016
builder.Services.AddScoped<QcStudiesService>(); // зіставність приладів, верифікація методик, FR-TL-006, FR-GAP-033
builder.Services.AddScoped<EqaService>(); // ЗОЯ, FR-TL-001…007
builder.Services.AddScoped<QcRetroService>(); // R-карти, ретроспектива ВКЯ, реєстр ризиків, FR-TND-031
builder.Services.AddScoped<EquipmentService>(); // обладнання: паспорт, журнал, ТО, простої, look-back (FR-GAP-032.x, FR-TL-018)
builder.Services.AddScoped<ResultExtrasService>(); // графіки з приладу й простежуваність результату (FR-TL-017, FR-GAP-030)
builder.Services.AddScoped<StockService>(); // склад витратних матеріалів, заявки, інвентаризація, собівартість (FR-REA-005…008)
builder.Services.AddScoped<MicrobiologyExtService>(); // WHONET, експертні правила EUCAST, локалізація інфекції, імпорт мікробіологічних приладів (FR-MIC-009…013)
builder.Services.AddScoped<BacteriologyStatsService>(); // статистика бактеріологічних результатів (FR-TND-019)
builder.Services.AddSingleton<MedLink.LIS.Api.Services.Bi.KpiResultCache>(); // кеш результатів KPI (60 с)
builder.Services.AddScoped<MedLink.LIS.Api.Services.Bi.LabKpiService>(); // дашборд «Показники лабораторії»
builder.Services.AddScoped<MedLink.LIS.Api.Services.Bi.AntibiogramService>(); // антибіотикограма закладу
builder.Services.AddScoped<MedLink.LIS.Api.Services.Bi.KpiDailyService>(); // денні агрегати й порівняння за роками
builder.Services.AddSingleton<MedLink.LIS.Api.Services.Bi.KpiDailyRefreshWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MedLink.LIS.Api.Services.Bi.KpiDailyRefreshWorker>()); // фонова актуалізація lab_kpi_daily (FR-PERF-028)
builder.Services.AddScoped<MedLink.LIS.Api.Services.Bi.EpiSignalService>(); // епідмоніторинг кластерів резистентності
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.DemoAnalyticsSeeder>(); // демо-історія для BI (Lab:DemoExtended)
builder.Services.AddScoped<GeneticsVirologyService>(); // генетика й вірусологія (FR-TL-033)
builder.Services.AddScoped<PlateAssayService>(); // ПЛР/ІФА: протоколи, серії, інтерпретація (FR-TL-031/032)
builder.Services.AddScoped<ReportBatchService>(); // пакетний друк бланків, журнал доставки, автовідправка, акти передачі (FR-GAP-070.x)
builder.Services.AddScoped<ReportDesignerService>(); // конструктор звітів (FR-TL-019)
builder.Services.AddScoped<ReportScheduleService>(); // збережені варіанти й розсилка звітів за розкладом (FR-RPT-014)
builder.Services.AddScoped<LabelTemplateService>(); // конфігуратор етикеток (FR-TL-021)
builder.Services.AddScoped<DocumentStoreService>(); // редактор документів DOCX/RTF/XLSX з версіями (FR-TND-009)
builder.Services.AddScoped<PatientExportService>(); // вивантаження даних пацієнта (FR-GAP-073)
builder.Services.AddSingleton<ReportMailer>();
builder.Services.AddHostedService<ReportsWaveWorker>(); // автовідправка бланків і розсилка звітів за розкладом — по кожній організації окремо
builder.Services.AddSingleton<IMailInbox, ImapMailInbox>(); // пошта направлень: IMAP, РМК (FR-TND-020)
builder.Services.AddScoped<MailCardService>();
builder.Services.AddScoped<EhealthPartyService>(); // зіставлення лікарів/організацій ЄСОЗ, створення персони (FR-TND-037)
builder.Services.AddScoped<CollectionPointService>(); // пункти забору, FR-PRE-001
builder.Services.AddScoped<CourierService>(); // PWA кур'єра, FR-GAP-071
builder.Services.AddScoped<DowntimeService>(); // простій ЛІС, резервні штрихкоди, звірка, FR-TL-022…024
builder.Services.AddScoped<WorkRackService>(); // робочі штативи, FR-TND-025
builder.Services.AddScoped<OfflineSyncService>(); // офлайн-синхронізація пункту забору, FR-TND-006
builder.Services.AddScoped<RetentionService>(); // політика зберігання зразків, «до утилізації», акти утилізації, FR-GAP-050
builder.Services.AddScoped<MedLink.LIS.Api.Services.Integ.Onco.OncoDictionaryImportService>(); // імпорт довідників Онкоцентру (lik_kha_oco)
builder.Services.AddScoped<DictionaryToolsService>(); // кошик, експорт таблиць, нумератори й кольори статусів (FR-TND-003/007/013)
builder.Services.AddScoped<FirstRunService>(); // майстер першого запуску (FR-ADM-007)
builder.Services.AddScoped<ServiceResourceService>(); // ресурсна модель послуги: персонал, обладнання, приміщення, ставки (FR-RES)
builder.Services.AddScoped<RouteService>(); // технологічні карти — маршрути виконання (FR-ROU)
builder.Services.AddScoped<RouteControlService>();
builder.Services.AddScoped<RouteAnalyticsService>();
builder.Services.AddScoped<UtilizationService>(); // аналіз зайнятості обладнання, персоналу, пунктів забору (FR-UTL)
builder.Services.AddSingleton<UtilizationResultCache>(); // короткий кеш звітів зайнятості (Lab:Utilization:CacheSeconds, FR-PERF-027)
builder.Services.AddScoped<DemoRouteSeeder>();
builder.Services.AddScoped<DemoUtilizationSeeder>();
builder.Services.AddScoped<DemoReferenceSeeder>();
builder.Services.AddHostedService<RouteEscalationWorker>(); // ескалація прострочених етапів маршрутів по організаціях (FR-ROU-007)
builder.Services.AddScoped<ConnectorService>();
MedLink.LIS.Api.Services.Platform.PlatformRegistration.AddPlatformServices(builder.Services); // пакет 3.10 «Платформа»: моніторинг, обслуговування БД, оновлення, підтримка, звірка парку, міграція з TerraLab
builder.Services.AddScoped<ConnectorApiKeyFilter>();
builder.Services.AddScoped<AnalyzerService>();
builder.Services.AddScoped<LogisticsService>();
builder.Services.AddScoped<PreanalyticsService>();
builder.Services.AddScoped<ElectronicQueueService>();
builder.Services.AddScoped<QueuePublicAccessFilter>();
builder.Services.AddScoped<PartnerPortalService>();
builder.Services.AddScoped<PartnerKeyFilter>();
builder.Services.AddScoped<PatientAppService>();
builder.Services.AddScoped<PatientAppKeyFilter>();
builder.Services.AddScoped<PortalAccessFilter>();
builder.Services.AddScoped<BiobankService>();
// робоче місце лаборанта й лікаря (потік bench): лічильник формули, словник результатів, інтерпретації, критичні значення, анулювання, налаштування користувача
builder.Services.AddScoped<CountingService>();
builder.Services.AddScoped<ResultDictionaryService>();
builder.Services.AddScoped<InterpretationService>();
builder.Services.AddScoped<CriticalValueService>();
builder.Services.AddScoped<UserPreferenceService>();
builder.Services.AddScoped<ResultAnnulService>();
builder.Services.AddScoped<FlagOverrideService>();
builder.Services.AddScoped<TestGroupService>();
builder.Services.AddScoped<ReagentService>();
builder.Services.AddScoped<MicrobiologyService>();
builder.Services.AddScoped<AnalyticsService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<ReportTemplateService>();
builder.Services.AddScoped<BloodGroupJournalService>();
builder.Services.AddScoped<WorkReportsService>();
builder.Services.AddScoped<LabelPdfService>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<PatientService>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<VerificationPolicyService>();
builder.Services.AddScoped<CriticalNotificationService>();
builder.Services.AddScoped<DictionaryService>();
builder.Services.AddScoped<SectionJournalService>();
builder.Services.AddScoped<RegJournalService>();
builder.Services.AddScoped<RegNumberService>();
builder.Services.AddScoped<ProgressiveReleaseService>();
builder.Services.AddScoped<ResultPublicationService>();
builder.Services.AddScoped<ConclusionService>();
builder.Services.AddScoped<FinancePreauthService>();
builder.Services.AddScoped<FinanceCashService>();
builder.Services.AddScoped<FinanceReportService>();
builder.Services.AddScoped<PerformerSettlementService>();
builder.Services.AddScoped<PartnerSettlementService>(); // акти референс-лабораторій і зведені розрахунки з партнерами (FR-GAP-062), пакет 3.7
// Каса: точки розширення для зовнішніх систем (Services/Cash). Реалізації провайдерів (Services/Cash/External/*) реєструються як
// IPaymentTerminal (Lab:Cash:Pos) і IFiscalRegistrar (Lab:Cash:Fiscal); без них — ручне підтвердження картки й ручна фіскалізація.
builder.Services.Configure<MedLink.LIS.Api.Services.Cash.CashPosOptions>(builder.Configuration.GetSection(MedLink.LIS.Api.Services.Cash.CashPosOptions.Section));
builder.Services.Configure<MedLink.LIS.Api.Services.Cash.CashFiscalOptions>(builder.Configuration.GetSection(MedLink.LIS.Api.Services.Cash.CashFiscalOptions.Section));
builder.Services.AddSingleton<MedLink.LIS.Api.Services.Cash.IFiscalRegistrar, MedLink.LIS.Api.Services.Cash.ManualFiscalRegistrar>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Cash.IFiscalRegistrarRegistry, MedLink.LIS.Api.Services.Cash.FiscalRegistrarRegistry>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Cash.IPaymentTerminalResolver, MedLink.LIS.Api.Services.Cash.PaymentTerminalResolver>();
MedLink.LIS.Api.Services.Integrations.ExternalIntegrationsServiceCollectionExtensions.AddExternalIntegrations(builder.Services); // еквайр і POS, ПРРО, страхові, бухгалтерія (Lab:Integrations)
builder.Services.AddScoped<SampleProcessingService>();
builder.Services.AddScoped<OrderMatrixService>();
builder.Services.AddScoped<OrderConsentService>(); // згоди пацієнта на передачу даних (FR-REF-005)
builder.Services.AddScoped<RoutingService>();
builder.Services.AddScoped<MisCatalogService>();
builder.Services.AddSingleton<IInterventionCatalogSource, LisInterventionCatalogSource>(); // словник інтервенцій з каталогу MedLink у схемі ЛІС (FR-MIS-002)
builder.Services.AddScoped<MisReferralService>();
builder.Services.AddScoped<PathologyService>();
builder.Services.AddScoped<PathologyExtService>();
builder.Services.AddSingleton<MedLink.LIS.Api.Services.Wsi.SlidePyramidStore>();
builder.Services.AddScoped<MedLink.LIS.Api.Services.Wsi.SlideViewerService>();
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.SlideViewerDemoSeeder>();
MedLink.LIS.Api.Services.Notifications.NotificationsServiceCollectionExtensions.AddNotificationsAndMisDelivery(builder.Services);
MedLink.LIS.Api.Services.Fhir.FhirRegistration.AddFhirIntegrations(builder.Services, builder.Configuration); // HL7 FHIR R4 /fhir/r4 і вебхуки подій
builder.Services.AddScoped<SeedService>();
builder.Services.AddScoped<DemoDataSeeder>();
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Hokl.HoklDemoSeeder>();
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Hokl.HoklPathologySeeder>(); // патоморфологія ХОКЛ: справи й скельця зі знімками
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Hokl.HoklClientsSeeder>(); // клініки-замовники ХОКЛ: типи, комерційний прайс, частка в історії
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Hokl.HoklQualitySeeder>(); // контроль якості ХОКЛ: ВКЯ, Вестгард, ЗОЯ, калібрування
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Hokl.HoklDocumentsSeeder>(); // шаблони висновку, акти передачі, реквізити з логотипом
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Hokl.HoklDutySeeder>(); // лікарі відділень і графік чергувань
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Hokl.HoklLiveRepair>(); // F3: закриття застарілих замовлень і свіжі CITO ХОКЛ
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Hokl.HoklScreensSeeder>(); // F3: наповнення екранів роликів ХОКЛ
builder.Services.AddScoped<MedLink.LIS.Api.Data.Seed.Demo.CommercialDayGenerator>(); // WP-1: день комерційної лабораторії через сервіси продукту
builder.Services.AddScoped<MedLink.LIS.Api.Services.Stand.StandFreezeService>(); // WP-1: заморожування стенду на час запису відео
builder.Services.AddScoped<MedLink.LIS.Api.Services.Stand.StandRollForwardService>(); // WP-1: нічна прокрутка стенду вперед
builder.Services.AddScoped<StandAutomationKeyFilter>(); // WP-1: ключ автоматики стенду (X-MedLink-Stand-Key)
builder.Services.AddScoped<DemoCashQueueSeeder>();
builder.Services.AddScoped<QueueDaySeeder>(); // ПР-2: демо-доба електронної черги (старт, підготовка й нічна прокрутка стенду)
builder.Services.AddScoped<MisCatalogSeeder>();
builder.Services.AddScoped<BiochemCatalogSeeder>();
builder.Services.AddScoped<PathologyDemoSeeder>();
builder.Services.AddScoped<PostAnalyticsDemoSeeder>();
builder.Services.AddScoped<RegJournalsDemoSeeder>();
builder.Services.AddSingleton<AnalyzerMessageParserFallback>();
builder.Services.AddSingleton<IAnalyzerMessageParser, CoreAnalyzerMessageParser>();
builder.Services.AddSingleton<RetentionCleanupService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<RetentionCleanupService>());

var app = builder.Build();

var ddlArg = Array.IndexOf(args, "--export-pg-ddl");
if (ddlArg >= 0)
{
    using var ddlScope = app.Services.CreateScope();
    var target = ddlArg + 1 < args.Length ? args[ddlArg + 1] : "medlink_lis_schema.sql";
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
    File.WriteAllText(target, PostgresDdlGenerator.Generate(ddlScope.ServiceProvider.GetRequiredService<LisDbContext>()), new System.Text.UTF8Encoding(false));
    Console.WriteLine($"PostgreSQL DDL written to {Path.GetFullPath(target)}");
    return;
}

// --- Імпорт довідників Онкоцентру: --onco-import ... (без запуску сервера; див. OncoImportCli.Usage) ---
if (args.Contains(MedLink.LIS.Api.Services.Integ.Onco.OncoImportCli.Flag))
{
    Environment.ExitCode = await MedLink.LIS.Api.Services.Integ.Onco.OncoImportCli.RunAsync(app.Services, args);
    return;
}

using (var scope = app.Services.CreateScope())
{
    var seedDb = scope.ServiceProvider.GetRequiredService<LisDbContext>();
    if (pgQuery.Collation != null)
    {
        var have = await seedDb.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_collation WHERE collname = {0}", pgQuery.Collation).ToListAsync();
        if (have.FirstOrDefault() == 0) { app.Logger.LogWarning("Collation {Collation} is missing in the PostgreSQL cluster, falling back to the database collation", pgQuery.Collation); pgQuery.Collation = null; }
    }
}
await TenantSeeder.SeedAllAsync(app.Services, app.Configuration, app.Logger);
await MedLink.LIS.Api.Data.Seed.Hokl.HoklDemoSeeder.RunOnStartupAsync(app.Services, app.Configuration, app.Logger);

var configWarnings = StartupConfigCheck.Evaluate(app.Configuration, app.Environment);
StartupConfigCheck.LogWarnings(app.Logger, configWarnings);

// Розгортання в підпапці за зворотним проксі (напр. PathBase=/lab-v2)
var pathBase = app.Configuration["PathBase"];
if (!string.IsNullOrWhiteSpace(pathBase)) app.UsePathBase(pathBase.TrimEnd('/'));
app.UseMiddleware<ProblemDetailsMiddleware>();
app.UseMiddleware<MedLink.LIS.Api.Services.ApiMetricsMiddleware>(); // лічильники для /metrics (лише якщо задано Monitoring:MetricsToken)
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseSwagger();
app.UseSwaggerUI(c => { c.SwaggerEndpoint("/swagger/v1/swagger.json", "MedLink LIS 4.0 API v1"); c.RoutePrefix = "swagger"; c.DocumentTitle = ApiText.Swagger.DocumentTitle; });
app.UseRouting();
app.UseCors(CorsPolicyName(app.Configuration));
// SignalR передає токен у рядку запиту (WebSocket не вміє заголовків): для шляху хабів переносимо його в Authorization
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments(MedLink.LIS.Api.Services.Realtime.DispatchHubInfo.Path) && !ctx.Request.Headers.ContainsKey("Authorization")
        && ctx.Request.Query.TryGetValue("access_token", out var tok) && !string.IsNullOrEmpty(tok))
        ctx.Request.Headers["Authorization"] = "Bearer " + tok;
    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseMiddleware<CurrentEmployeeMiddleware>();
app.MapControllers();
app.MapHub<MedLink.LIS.Api.Services.Realtime.DispatchHub>(MedLink.LIS.Api.Services.Realtime.DispatchHubInfo.Path);

app.MapGet("/health", async (LisDbContext db, MedLink.LIS.Api.Services.Notifications.NotifyOptions notify, MedLink.LIS.Api.Services.Notifications.MisDeliveryOptions mis) =>
{
    var ok = await db.Database.CanConnectAsync();
    var integrations = new
    {
        notifyEmail = notify.Email.IsConfigured, notifySms = notify.Sms.IsConfigured, notifyViber = notify.Viber.IsConfigured, notifyTelegram = notify.Telegram.IsConfigured,
        misDelivery = mis.IsConfigured ? "Webhook" : "Disabled"
    };
    return Results.Json(new { status = ok ? "Healthy" : "Unhealthy", db = ok ? "ok" : "error", version = "4.0.0", utc = DateTime.UtcNow, configWarnings = configWarnings.Select(w => new { w.Code, w.Message }), integrations }, statusCode: ok ? 200 : 503);
});

MedLink.LIS.Api.Services.Platform.PlatformRegistration.MapPlatformEndpoints(app); // GET /metrics (Prometheus, лише з токеном)

app.MapGet("/verify/{token}", async (string token, OrderService orders) =>
{
    var result = await orders.VerifyByTokenAsync(token);
    var ok = result != null;
    var html = $"<!doctype html><html lang=\"uk\"><head><meta charset=\"utf-8\"><title>{ApiText.Verify.PageTitle}</title><style>body{{font-family:Arial,sans-serif;background:#f4f6f9;margin:0}}.c{{max-width:520px;margin:12vh auto;background:#fff;padding:28px 36px;border-radius:8px;box-shadow:0 2px 12px rgba(0,0,0,.08)}}h1{{color:{(ok ? "#15803d" : "#b91c1c")};font-size:20px}}</style></head><body><div class=\"c\"><h1>{(ok ? ApiText.Verify.Authentic : ApiText.Verify.NotFound)}</h1>" +
               (ok ? $"<p>{ApiText.Verify.OrderNumberLabel} <b>{System.Net.WebUtility.HtmlEncode(result!.GetType().GetProperty("orderNumber")!.GetValue(result)?.ToString())}</b><br>{ApiText.Verify.ReleasedAtLabel} {VerifyPageDate(result.GetType().GetProperty("releasedAt")!.GetValue(result))}<br>{ApiText.Verify.LabLabel} {System.Net.WebUtility.HtmlEncode(result.GetType().GetProperty("lab")!.GetValue(result)?.ToString())}</p>" : $"<p>{ApiText.Verify.InvalidToken}</p>") +
               "</div></body></html>";
    return Results.Content(html, "text/html; charset=utf-8", statusCode: ok ? 200 : 404);
});

// PWA (FR-TND-006, FR-GAP-071): service worker з кешем оболонки застосунку й маніфест; віддаються з кореня (область дії — увесь застосунок).
app.MapGet("/pwa-sw.js", (HttpContext ctx) =>
{
    ctx.Response.Headers.CacheControl = "no-cache";
    ctx.Response.Headers["Service-Worker-Allowed"] = (ctx.Request.PathBase.HasValue ? ctx.Request.PathBase.Value : "") + "/";
    return Results.Content(MedLink.LIS.Api.Infrastructure.PwaAssets.ServiceWorker, "application/javascript; charset=utf-8");
}).AllowAnonymous();
app.MapGet("/pwa.webmanifest", (HttpContext ctx) =>
    Results.Content(MedLink.LIS.Api.Infrastructure.PwaAssets.Manifest(ctx.Request.PathBase.HasValue ? ctx.Request.PathBase.Value! : ""), "application/manifest+json; charset=utf-8")).AllowAnonymous();

app.MapFallback(async ctx =>
{
    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        ctx.Response.StatusCode = 404;
        ctx.Response.ContentType = "application/problem+json; charset=utf-8";
        await ctx.Response.WriteAsJsonAsync(new ProblemDetails { Type = "https://httpstatuses.com/404", Title = ApiText.Errors.NotFoundTitle, Status = 404, Detail = ApiText.Format("Errors.RouteNotFound", ctx.Request.Path), Instance = ctx.Request.Path });
        return;
    }
    var index = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html");
    if (File.Exists(index)) { ctx.Response.ContentType = "text/html; charset=utf-8"; await ctx.Response.SendFileAsync(index); }
    else { ctx.Response.StatusCode = 404; await ctx.Response.WriteAsync(ApiText.Api.FallbackFrontendNotBuilt); }
});

var dbConnection = new Npgsql.NpgsqlConnectionStringBuilder(ConnectionString(app.Configuration));
app.Logger.LogInformation("MedLink LIS 4.0 API started. Swagger: /swagger, database: {Db}", $"{dbConnection.Host}:{dbConnection.Port}/{dbConnection.Database}");
await app.RunAsync();

static string CorsPolicyName(IConfiguration cfg) => cfg.GetValue<string>("Cors:PolicyName") ?? "Default";

// Дата видачі на сторінці перевірки бланка за QR: «dd.MM.yyyy HH:mm» за київським часом (зберігається в UTC)
static string VerifyPageDate(object? value) => value is DateTime d
    ? MedLink.LIS.Api.Infrastructure.LabClock.ToLab(d, MedLink.LIS.Api.Infrastructure.LabClock.Zone(MedLink.LIS.Api.Infrastructure.LabClock.DefaultTimeZone)).ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)
    : "—";

static void ConfigureCors(IServiceCollection services, IConfiguration cfg)
{
    services.AddCors();
    var cors = cfg.GetSection("Cors");
    var allowAnyOrigin = cors.GetValue<bool>("AllowAnyOrigin");
    var allowAnyMethod = cors.GetValue<bool>("AllowAnyMethod");
    var allowAnyHeader = cors.GetValue<bool>("AllowAnyHeader");
    var allowCredentials = cors.GetValue<bool>("AllowCredentials");
    var allowedOrigins = cfg.GetSection("Cors:AllowedOrigins").Get<string[]>()?.Where(o => !string.IsNullOrWhiteSpace(o)).ToArray();
    if (!allowAnyOrigin && (allowedOrigins == null || allowedOrigins.Length == 0)) return;
    services.AddCors(options => options.AddPolicy(CorsPolicyName(cfg), b =>
    {
        if (allowAnyOrigin) b.AllowAnyOrigin(); else b.WithOrigins(allowedOrigins!);
        if (allowAnyMethod) b.AllowAnyMethod();
        if (allowAnyHeader) b.AllowAnyHeader();
        if (allowCredentials) b.AllowCredentials();
        b.WithExposedHeaders(AuthenticationExtensions.IdentityChallengeHeader, "Content-Disposition");
    }));
}

/// <summary>Точка входу (для WebApplicationFactory в інтеграційних тестах).</summary>
public partial class Program { }
