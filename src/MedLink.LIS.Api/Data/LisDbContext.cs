using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Core.Base.Data;
using Core.Models;
using Core.Security.Models;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MedLink.LIS.Api.Data;

public partial class LisDbContext : CoreDbContext, ISecurityDbContext
{
    static LisDbContext()
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    }

    private static readonly MethodInfo SetTenantFilterMethod =
        typeof(LisDbContext).GetMethod(nameof(SetTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly HashSet<(Type Entity, string Property)> CrossTenantLookupIndexes = new()
    {
        (typeof(LabConnectorInstallation), nameof(LabConnectorInstallation.ApiKeyHash)),
        (typeof(LabConnectorInstallation), nameof(LabConnectorInstallation.InstallKey)),
        (typeof(LabOrder), nameof(LabOrder.VerifyToken)),
        (typeof(LabQueueTicket), nameof(LabQueueTicket.AccessCode)),
        (typeof(LabPartnerAccess), nameof(LabPartnerAccess.KeyHash)),
        (typeof(OrgEmployee), nameof(OrgEmployee.PositionTypeIds))
    };

    public LisDbContext(DbContextOptions<LisDbContext> options) : this(options, new TenantContext(), new DivisionContext()) { }

    public LisDbContext(DbContextOptions<LisDbContext> options, ITenantContext tenant, IDivisionContext division, Microsoft.Extensions.Configuration.IConfiguration? configuration = null) : base(options)
    {
        Tenant = tenant;
        Division = division;
        Configuration = configuration;
    }

    /// <summary>Конфігурація застосунку (null у design-time і тестах без хоста): перемикачі подій МІС (Lab:MedLink:*).</summary>
    public Microsoft.Extensions.Configuration.IConfiguration? Configuration { get; }

    public ITenantContext Tenant { get; }
    public IDivisionContext Division { get; }
    public string CurrentTenantId => TenantIds.Require(Tenant.TenantId);
    public IReadOnlyCollection<string>? AllowedDepartmentIds => Division.AllowedDepartmentIds;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.AddInterceptors(TenantTransactionInterceptor.Instance);
    }

    public DbSet<CmnEnumRecord> EnumRecords => Set<CmnEnumRecord>();
    public DbSet<CdnSpeciality> Specialities => Set<CdnSpeciality>();
    public DbSet<EhdDictionary> EhdDictionaries => Set<EhdDictionary>();
    public DbSet<CdnSpecialityEhealthEvomisMap> SpecialityEhealthMaps => Set<CdnSpecialityEhealthEvomisMap>();
    public DbSet<SysApplicationSetting> ApplicationSettings => Set<SysApplicationSetting>();
    public DbSet<EhdEmployee> EhdEmployees => Set<EhdEmployee>();
    public DbSet<EhdEmployeeProfile> EhdEmployeeProfiles => Set<EhdEmployeeProfile>();
    public DbSet<EhdSpeciality> EhdSpecialities => Set<EhdSpeciality>();
    public DbSet<CdnEmployeeSpeciality> EmployeeSpecialities => Set<CdnEmployeeSpeciality>();
    public DbSet<EhdHealthCareService> EhdHealthCareServices => Set<EhdHealthCareService>();
    public DbSet<EhdEmployeeHealthCareService> EhdEmployeeHealthCareServices => Set<EhdEmployeeHealthCareService>();
    public DbSet<OrgOrganization> MisOrganizations => Set<OrgOrganization>();
    public DbSet<MisOrganizationAddress> MisOrganizationAddresses => Set<MisOrganizationAddress>();
    public DbSet<OrgDepartment> MisDepartments => Set<OrgDepartment>();
    public DbSet<EhdOrganization> EhdOrganizations => Set<EhdOrganization>();
    public DbSet<EhdDivision> EhdDivisions => Set<EhdDivision>();
    public DbSet<EhdPerson> EhdPersons => Set<EhdPerson>();
    public DbSet<EhdAddress> EhdAddresses => Set<EhdAddress>();
    public DbSet<EhdPhone> EhdPhones => Set<EhdPhone>();
    public DbSet<EhdDocument> EhdDocuments => Set<EhdDocument>();
    public DbSet<EhdAccreditation> EhdAccreditations => Set<EhdAccreditation>();
    public DbSet<EhdLicense> EhdLicenses => Set<EhdLicense>();
    public DbSet<EhdArchive> EhdArchives => Set<EhdArchive>();
    public DbSet<CmnPerson> Persons => Set<CmnPerson>();
    public DbSet<TnTenant> Tenants => Set<TnTenant>();
    public DbSet<OrdPatient> Patients => Set<OrdPatient>();
    public DbSet<OrdPatientIdentifier> PatientIdentifiers => Set<OrdPatientIdentifier>();
    public DbSet<MisDiagnosticReport> DiagnosticReports => Set<MisDiagnosticReport>();
    public DbSet<OrgEmployee> Employees => Set<OrgEmployee>();
    public DbSet<TnDivision> Divisions => Set<TnDivision>();
    public DbSet<EheIncomingMedicalReferral> Referrals => Set<EheIncomingMedicalReferral>();
    public DbSet<EhePaperMedicalReferral> PaperReferrals => Set<EhePaperMedicalReferral>();
    public DbSet<EheServiceCatalogService> ServiceCatalog => Set<EheServiceCatalogService>();
    public DbSet<EheMedicalReferralCategory> ReferralCategories => Set<EheMedicalReferralCategory>();
    public DbSet<OrgOrganizationService> OrganizationServices => Set<OrgOrganizationService>();

    public DbSet<LabEmployeeSettings> EmployeeSettings => Set<LabEmployeeSettings>();
    public DbSet<IdUser> LabUsers => Set<IdUser>();
    public DbSet<IdMembership> Memberships => Set<IdMembership>();
    public DbSet<IdMembershipDivision> MembershipDivisions => Set<IdMembershipDivision>();
    public DbSet<IdPermission> Permissions => Set<IdPermission>();
    public DbSet<IdRole> LabRoles => Set<IdRole>();
    public DbSet<IdRolePermission> RolePermissions => Set<IdRolePermission>();
    public DbSet<IdMembershipRole> MembershipRoles => Set<IdMembershipRole>();
    public DbSet<TnRequisites> Requisites => Set<TnRequisites>();
    public DbSet<TnSettings> TenantSettings => Set<TnSettings>();
    public DbSet<TnSequence> Sequences => Set<TnSequence>();

    public DbSet<LabBiomaterialType> BiomaterialTypes => Set<LabBiomaterialType>();
    public DbSet<LabTubeType> TubeTypes => Set<LabTubeType>();
    public DbSet<LabMethodType> MethodTypes => Set<LabMethodType>();
    public DbSet<LabAnalyzerType> AnalyzerTypes => Set<LabAnalyzerType>();
    public DbSet<LabTestDefinition> Tests => Set<LabTestDefinition>();
    public DbSet<LabTestProfile> Profiles => Set<LabTestProfile>();
    public DbSet<LabTestProfileItem> ProfileItems => Set<LabTestProfileItem>();
    public DbSet<LabReferenceLayer> ReferenceLayers => Set<LabReferenceLayer>();
    public DbSet<LabReflexRule> ReflexRules => Set<LabReflexRule>();
    public DbSet<LabMicroOrganism> Organisms => Set<LabMicroOrganism>();
    public DbSet<LabAntibiotic> Antibiotics => Set<LabAntibiotic>();
    public DbSet<LabEucastBreakpoint> EucastBreakpoints => Set<LabEucastBreakpoint>();
    public DbSet<LabUnit> Units => Set<LabUnit>();
    public DbSet<LabUnitConversion> UnitConversions => Set<LabUnitConversion>();
    public DbSet<LabAgeGroup> AgeGroups => Set<LabAgeGroup>();
    public DbSet<LabRejectionReason> RejectionReasons => Set<LabRejectionReason>();
    public DbSet<LabCancelReason> CancelReasons => Set<LabCancelReason>();
    public DbSet<LabSeedMarker> SeedMarkers => Set<LabSeedMarker>();
    public DbSet<LabTestSynonym> TestSynonyms => Set<LabTestSynonym>();
    public DbSet<LabWorkCalendarDay> WorkCalendar => Set<LabWorkCalendarDay>();
    public DbSet<LabReagentItem> ReagentItems => Set<LabReagentItem>();
    public DbSet<LabCalibration> Calibrations => Set<LabCalibration>();
    public DbSet<LabReagentConsumption> ReagentConsumptions => Set<LabReagentConsumption>();
    public DbSet<LabResultAttempt> ResultAttempts => Set<LabResultAttempt>();
    public DbSet<LabPatientConsent> PatientConsents => Set<LabPatientConsent>();
    public DbSet<LabSop> Sops => Set<LabSop>();
    public DbSet<LabStaffCompetency> Competencies => Set<LabStaffCompetency>();
    public DbSet<LabCriticalAlert> CriticalAlerts => Set<LabCriticalAlert>();
    public DbSet<LabPatientMerge> PatientMerges => Set<LabPatientMerge>();
    public DbSet<LabSopAcknowledgement> SopAcknowledgements => Set<LabSopAcknowledgement>();
    public DbSet<LabReportTemplate> ReportTemplates => Set<LabReportTemplate>();
    public DbSet<LabReportArchive> ReportArchive => Set<LabReportArchive>();
    public DbSet<LabReportRun> ReportRuns => Set<LabReportRun>();
    public DbSet<LabStatDaily> StatDaily => Set<LabStatDaily>();
    public DbSet<LabNotifyChannel> NotifyChannelSettings => Set<LabNotifyChannel>();
    public DbSet<LabNotifyTemplate> NotifyTemplates => Set<LabNotifyTemplate>();
    public DbSet<LabPatientMessengerLink> PatientMessengerLinks => Set<LabPatientMessengerLink>();
    public DbSet<LabPortalOtp> PortalOtps => Set<LabPortalOtp>();
    public DbSet<LabCitoSlaRule> CitoSlaRules => Set<LabCitoSlaRule>();
    public DbSet<LabDutyShift> DutyShifts => Set<LabDutyShift>();
    public DbSet<LabCallAttempt> CallAttempts => Set<LabCallAttempt>();
    public DbSet<LabEmployeeMessengerLink> EmployeeMessengerLinks => Set<LabEmployeeMessengerLink>();
    public DbSet<LabEhealthIntervention> Interventions => Set<LabEhealthIntervention>();
    public DbSet<LabInterventionMap> InterventionMaps => Set<LabInterventionMap>();
    public DbSet<LabInterventionMapTest> InterventionMapTests => Set<LabInterventionMapTest>();
    public DbSet<LabAnalyzerService> AnalyzerServices => Set<LabAnalyzerService>();
    public DbSet<LabOrderItem> OrderItems => Set<LabOrderItem>();
    public DbSet<LabOrderItemIndicator> OrderItemIndicators => Set<LabOrderItemIndicator>();
    public DbSet<LabRoutingLog> RoutingLog => Set<LabRoutingLog>();
    public DbSet<LabMisEventLog> MisEvents => Set<LabMisEventLog>();
    /// <summary>Задачі LAB_ADMIN «Співставити інтервенцію» з пропозицією мапінгу (FR-MIS-023).</summary>
    public DbSet<LabInterventionMapProposal> InterventionMapProposals => Set<LabInterventionMapProposal>();
    /// <summary>Планові/повторювані призначення МІС і їхні виконання (FR-MIS-028).</summary>
    public DbSet<LabMisReferralSchedule> MisSchedules => Set<LabMisReferralSchedule>();
    public DbSet<LabMisReferralOccurrence> MisScheduleOccurrences => Set<LabMisReferralOccurrence>();
    public DbSet<LabServicePackage> ServicePackages => Set<LabServicePackage>();
    public DbSet<LabEhealthSubmission> EhealthSubmissions => Set<LabEhealthSubmission>();
    public DbSet<EheOutbox> EhealthOutbox => Set<EheOutbox>();
    public DbSet<LabEhealthSpecimen> EhealthSpecimens => Set<LabEhealthSpecimen>();
    public DbSet<LabEhealthSignSession> EhealthSignSessions => Set<LabEhealthSignSession>();
    public DbSet<LabConclusionTemplate> ConclusionTemplates => Set<LabConclusionTemplate>();
    public DbSet<LabReportConclusion> ReportConclusions => Set<LabReportConclusion>();

    public DbSet<LabOrder> Orders => Set<LabOrder>();
    public DbSet<OrdOrderIdentifier> OrderIdentifiers => Set<OrdOrderIdentifier>();
    public DbSet<OrdRequester> Requesters => Set<OrdRequester>();
    public DbSet<LabOrderSample> Samples => Set<LabOrderSample>();
    public DbSet<LabOrderTest> OrderTests => Set<LabOrderTest>();
    public DbSet<LabTestResult> Results => Set<LabTestResult>();
    public DbSet<LabResultHistory> ResultHistory => Set<LabResultHistory>();
    public DbSet<LabPanicCall> PanicCalls => Set<LabPanicCall>();
    public DbSet<LabWorklistBatch> Batches => Set<LabWorklistBatch>();
    public DbSet<LabUnmatchedResult> UnmatchedResults => Set<LabUnmatchedResult>();
    public DbSet<LabPatientNotification> Notifications => Set<LabPatientNotification>();

    public DbSet<LabQcMaterial> QcMaterials => Set<LabQcMaterial>();
    public DbSet<LabQcTarget> QcTargets => Set<LabQcTarget>();
    public DbSet<LabQcResult> QcResults => Set<LabQcResult>();
    // --- розширений ВКЯ і ЗОЯ (FR-QC-010…016, FR-TL-001…007, FR-GAP-033, FR-GAP-042, FR-TND-031) ---
    public DbSet<LabQcTea> QcTea => Set<LabQcTea>();
    public DbSet<LabQcEvent> QcEvents => Set<LabQcEvent>();
    public DbSet<LabQcCalibratorUncertainty> QcCalibratorUncertainties => Set<LabQcCalibratorUncertainty>();
    public DbSet<LabQcSignature> QcSignatures => Set<LabQcSignature>();
    public DbSet<LabEqaProgram> EqaPrograms => Set<LabEqaProgram>();
    public DbSet<LabEqaAnalyte> EqaAnalytes => Set<LabEqaAnalyte>();
    public DbSet<LabEqaRound> EqaRounds => Set<LabEqaRound>();
    public DbSet<LabEqaSample> EqaSamples => Set<LabEqaSample>();
    public DbSet<LabEqaResult> EqaResults => Set<LabEqaResult>();
    public DbSet<LabEqaAlternative> EqaAlternatives => Set<LabEqaAlternative>();
    public DbSet<LabComparabilityStudy> ComparabilityStudies => Set<LabComparabilityStudy>();
    public DbSet<LabComparabilityValue> ComparabilityValues => Set<LabComparabilityValue>();
    public DbSet<LabMethodValidation> MethodValidations => Set<LabMethodValidation>();
    public DbSet<LabQcRisk> QcRisks => Set<LabQcRisk>();
    public DbSet<LabAnalyzerLockout> Lockouts => Set<LabAnalyzerLockout>();

    public DbSet<LabSampleLogistics> Logistics => Set<LabSampleLogistics>();
    public DbSet<LabSampleLogisticsItem> LogisticsItems => Set<LabSampleLogisticsItem>();
    public DbSet<LabArchiveRack> Racks => Set<LabArchiveRack>();
    public DbSet<LabArchiveCell> Cells => Set<LabArchiveCell>();
    public DbSet<LabReagentLot> ReagentLots => Set<LabReagentLot>();
    public DbSet<LabCourierRoute> CourierRoutes => Set<LabCourierRoute>();
    public DbSet<LabCourierRoutePoint> CourierRoutePoints => Set<LabCourierRoutePoint>();
    public DbSet<LabCourierCheckpoint> CourierCheckpoints => Set<LabCourierCheckpoint>();
    public DbSet<LabTransportContainerType> ContainerTypes => Set<LabTransportContainerType>();
    public DbSet<LabTransportContainer> TransportContainers => Set<LabTransportContainer>();
    public DbSet<LabTransportContainerItem> ContainerItems => Set<LabTransportContainerItem>();
    public DbSet<LabTransportContainerEvent> ContainerEvents => Set<LabTransportContainerEvent>();

    public DbSet<LabCultureOrder> Cultures => Set<LabCultureOrder>();
    public DbSet<LabIsolate> Isolates => Set<LabIsolate>();
    public DbSet<LabSusceptibilityResult> Susceptibilities => Set<LabSusceptibilityResult>();

    public DbSet<LabConnectorInstallation> Connectors => Set<LabConnectorInstallation>();
    public DbSet<LabAnalyzer> Analyzers => Set<LabAnalyzer>();
    public DbSet<LabAnalyzerParameterMap> AnalyzerParameters => Set<LabAnalyzerParameterMap>();
    public DbSet<LabAnalyzerMessage> AnalyzerMessages => Set<LabAnalyzerMessage>();
    public DbSet<LabConnectorLog> ConnectorLogs => Set<LabConnectorLog>();
    public DbSet<LabConnectorCommand> ConnectorCommands => Set<LabConnectorCommand>();

    public DbSet<LabSection> Sections => Set<LabSection>();
    /// <summary>Згоди пацієнта на передачу даних замовлення третім сторонам (FR-REF-005).</summary>
    public DbSet<LabOrderConsent> OrderConsents => Set<LabOrderConsent>();
    public DbSet<LabSectionJournalEntry> JournalEntries => Set<LabSectionJournalEntry>();
    public DbSet<LabWorkflowTemplate> WorkflowTemplates => Set<LabWorkflowTemplate>();
    public DbSet<LabSampleStageEvent> StageEvents => Set<LabSampleStageEvent>();
    public DbSet<LabOrderFavorite> OrderFavorites => Set<LabOrderFavorite>();

    public DbSet<LabPerformer> Performers => Set<LabPerformer>();
    public DbSet<LabPerformerTest> PerformerTests => Set<LabPerformerTest>();
    public DbSet<LabSendOut> SendOuts => Set<LabSendOut>();
    public DbSet<LabSendOutItem> SendOutItems => Set<LabSendOutItem>();
    public DbSet<LabOrderAttachment> Attachments => Set<LabOrderAttachment>();
    public DbSet<LabEhealthExchangeLog> EhealthExchangeLog => Set<LabEhealthExchangeLog>();

    public DbSet<LabPriceList> PriceLists => Set<LabPriceList>();
    public DbSet<LabPriceListItem> PriceListItems => Set<LabPriceListItem>();
    public DbSet<LabPricePackage> PricePackages => Set<LabPricePackage>();
    public DbSet<LabPayer> Payers => Set<LabPayer>();
    public DbSet<OrdPatientInsurance> PatientInsurances => Set<OrdPatientInsurance>();
    public DbSet<LabOrderCharge> OrderCharges => Set<LabOrderCharge>();
    public DbSet<LabPayment> Payments => Set<LabPayment>();
    public DbSet<LabInvoice> Invoices => Set<LabInvoice>();
    public DbSet<LabPreauth> Preauths => Set<LabPreauth>();
    public DbSet<LabPreauthItem> PreauthItems => Set<LabPreauthItem>();
    public DbSet<LabCashRegister> CashRegisters => Set<LabCashRegister>();
    public DbSet<LabCashShift> CashShifts => Set<LabCashShift>();
    public DbSet<LabFiscalReceipt> FiscalReceipts => Set<LabFiscalReceipt>();
    public DbSet<LabFinanceExport> FinanceExports => Set<LabFinanceExport>();
    public DbSet<LabPerformerInvoice> PerformerInvoices => Set<LabPerformerInvoice>();
    public DbSet<LabPerformerInvoiceLine> PerformerInvoiceLines => Set<LabPerformerInvoiceLine>();
    public DbSet<LabPerformerEvaluation> PerformerEvaluations => Set<LabPerformerEvaluation>();
    public DbSet<LabQueueService> QueueServices => Set<LabQueueService>();
    public DbSet<LabQueueRoom> QueueRooms => Set<LabQueueRoom>();
    public DbSet<LabQueueTicket> QueueTickets => Set<LabQueueTicket>();
    public DbSet<LabPartnerAccess> PartnerAccesses => Set<LabPartnerAccess>();
    public DbSet<LabPatientAppLink> PatientAppLinks => Set<LabPatientAppLink>();
    public DbSet<LabPatientAppLinkRequest> PatientAppLinkRequests => Set<LabPatientAppLinkRequest>();
    public DbSet<LabIntegrationExchange> IntegrationExchanges => Set<LabIntegrationExchange>();
    public DbSet<LabFhirClient> FhirClients => Set<LabFhirClient>();
    public DbSet<LabFhirServiceRequest> FhirServiceRequests => Set<LabFhirServiceRequest>();
    public DbSet<LabFhirSubscription> FhirSubscriptions => Set<LabFhirSubscription>();
    public DbSet<LabFhirNotification> FhirNotifications => Set<LabFhirNotification>();
    public DbSet<LabWebhookSubscription> WebhookSubscriptions => Set<LabWebhookSubscription>();
    public DbSet<LabWebhookDelivery> WebhookDeliveries => Set<LabWebhookDelivery>();
    public DbSet<LabPathReferral> PathReferrals => Set<LabPathReferral>();
    public DbSet<LabPathObject> PathObjects => Set<LabPathObject>();
    public DbSet<LabPathBlock> PathBlocks => Set<LabPathBlock>();
    public DbSet<LabPathSlide> PathSlides => Set<LabPathSlide>();
    public DbSet<LabPathStageLog> PathStageLog => Set<LabPathStageLog>();
    public DbSet<LabPathSlideImage> PathSlideImages => Set<LabPathSlideImage>();
    public DbSet<LabPathSlideAnnotation> PathSlideAnnotations => Set<LabPathSlideAnnotation>();
    public DbSet<LabPathReport> PathReports => Set<LabPathReport>();
    public DbSet<LabPathIhcResult> PathIhcResults => Set<LabPathIhcResult>();
    public DbSet<LabPathCitoNotice> PathCitoNotices => Set<LabPathCitoNotice>();
    public DbSet<LabPathIssue> PathIssues => Set<LabPathIssue>();
    public DbSet<LabPathArchiveTask> PathArchiveTasks => Set<LabPathArchiveTask>();
    public DbSet<LabPathDispatch> PathDispatches => Set<LabPathDispatch>();
    public DbSet<LabPathSendOut> PathSendOuts => Set<LabPathSendOut>();
    public DbSet<LabPathDevice> PathDevices => Set<LabPathDevice>();
    public DbSet<LabPathStorageRoom> PathStorageRooms => Set<LabPathStorageRoom>();
    public DbSet<LabPathTemplate> PathTemplates => Set<LabPathTemplate>();
    public DbSet<LabIcdo> Icdo => Set<LabIcdo>();
    public DbSet<LabStainMethod> StainMethods => Set<LabStainMethod>();
    public DbSet<LabIhcReflexRule> IhcReflexRules => Set<LabIhcReflexRule>();
    public DbSet<LabPathMaterialType> PathMaterialTypes => Set<LabPathMaterialType>();
    public DbSet<LabFixative> Fixatives => Set<LabFixative>();
    public DbSet<LabPathRejectReason> PathRejectReasons => Set<LabPathRejectReason>();
    public DbSet<LabPathCytoItem> PathCytoItems => Set<LabPathCytoItem>();
    public DbSet<LabPathPrice> PathPriceItems => Set<LabPathPrice>();

    public DbSet<LabAuditLog> AuditLog => Set<LabAuditLog>();
    public DbSet<LabSettings> Settings => Set<LabSettings>();
    public DbSet<LabNumerator> Numerators => Set<LabNumerator>();
    // --- робоче місце лаборанта/лікаря (потік bench): лічильник формули, словник результатів, інтерпретації, критичні значення, налаштування користувача
    public DbSet<LabCountingTemplate> CountingTemplates => Set<LabCountingTemplate>();
    public DbSet<LabDifferentialCount> DifferentialCounts => Set<LabDifferentialCount>();
    public DbSet<LabResultDictionaryItem> ResultDictionary => Set<LabResultDictionaryItem>();
    public DbSet<LabResultInterpretation> Interpretations => Set<LabResultInterpretation>();
    public DbSet<LabInterpretationTemplate> InterpretationTemplates => Set<LabInterpretationTemplate>();
    public DbSet<LabCriticalValue> CriticalValues => Set<LabCriticalValue>();
    public DbSet<LabCriticalEscalationStep> CriticalEscalationSteps => Set<LabCriticalEscalationStep>();
    public DbSet<LabUserPreference> UserPreferences => Set<LabUserPreference>();
    // --- права за підрозділами, звітами, довідниками, групами функцій (FR-TND-014) і диспетчерський пост (FR-TND-015)
    public DbSet<LabAccessRule> AccessRules => Set<LabAccessRule>();
    public DbSet<LabDispatchPanel> DispatchPanels => Set<LabDispatchPanel>();
    public DbSet<LabDispatchSettings> DispatchSettings => Set<LabDispatchSettings>();
    // --- якість (пакет 3.1): журнал невідповідностей і CAPA (FR-GAP-034), журнал доступу до результатів (FR-GAP-005, 004.6)
    public DbSet<LabNonconformity> Nonconformities => Set<LabNonconformity>();
    public DbSet<LabNonconformityAction> NonconformityActions => Set<LabNonconformityAction>();
    public DbSet<LabResultAccessLog> ResultAccessLog => Set<LabResultAccessLog>();
    // --- обладнання (FR-GAP-032.x, FR-TL-017/018), потік equipmicro ---
    public DbSet<LabEquipmentPassport> EquipmentPassports => Set<LabEquipmentPassport>();
    public DbSet<LabEquipmentDocument> EquipmentDocuments => Set<LabEquipmentDocument>();
    public DbSet<LabEquipmentEvent> EquipmentEvents => Set<LabEquipmentEvent>();
    public DbSet<LabEquipmentMaintenancePlan> EquipmentPlans => Set<LabEquipmentMaintenancePlan>();
    public DbSet<LabEquipmentDowntime> EquipmentDowntimes => Set<LabEquipmentDowntime>();
    public DbSet<LabEquipmentLookback> EquipmentLookbacks => Set<LabEquipmentLookback>();
    public DbSet<LabResultAttachment> ResultAttachments => Set<LabResultAttachment>();
    // --- склад витратних матеріалів і собівартість (FR-REA-005…008) ---
    public DbSet<LabStockItem> StockItems => Set<LabStockItem>();
    public DbSet<LabStockLevel> StockLevels => Set<LabStockLevel>();
    public DbSet<LabStockMovement> StockMovements => Set<LabStockMovement>();
    public DbSet<LabStockInventory> StockInventories => Set<LabStockInventory>();
    public DbSet<LabStockInventoryLine> StockInventoryLines => Set<LabStockInventoryLine>();
    public DbSet<LabPurchaseRequest> PurchaseRequests => Set<LabPurchaseRequest>();
    public DbSet<LabPurchaseRequestLine> PurchaseRequestLines => Set<LabPurchaseRequestLine>();
    public DbSet<LabCostNorm> CostNorms => Set<LabCostNorm>();
    // --- мікробіологія: WHONET, експертні правила, локалізації, профілі приладів (FR-MIC-009…013) ---
    public DbSet<LabMicroCodeMap> MicroCodeMaps => Set<LabMicroCodeMap>();
    public DbSet<LabMicroExpertRule> ExpertRules => Set<LabMicroExpertRule>();
    public DbSet<LabMicroInfectionLocus> InfectionLoci => Set<LabMicroInfectionLocus>();
    public DbSet<LabMicroInstrumentProfile> MicroInstrumentProfiles => Set<LabMicroInstrumentProfile>();
    // --- ПЛР/ІФА: протоколи, серії, лунки (FR-TL-031/032) ---
    public DbSet<LabAssayProtocol> AssayProtocols => Set<LabAssayProtocol>();
    public DbSet<LabPlateRun> PlateRuns => Set<LabPlateRun>();
    public DbSet<LabPlateWell> PlateWells => Set<LabPlateWell>();
    // --- звіти й документи (пакет 3.4): пакетна видача й доставка бланків, конструктор звітів, розсилки, етикетки, документи ---
    public DbSet<LabReportDelivery> ReportDeliveries => Set<LabReportDelivery>();
    public DbSet<LabReportDeliverySetting> ReportDeliverySettings => Set<LabReportDeliverySetting>();
    public DbSet<LabReportHandoverAct> ReportHandoverActs => Set<LabReportHandoverAct>();
    public DbSet<LabReportDefinition> ReportDefinitions => Set<LabReportDefinition>();
    public DbSet<LabReportSchedule> ReportSchedules => Set<LabReportSchedule>();
    public DbSet<LabLabelTemplate> LabelTemplates => Set<LabLabelTemplate>();
    public DbSet<LabDocument> Documents => Set<LabDocument>();
    public DbSet<LabDocumentVersion> DocumentVersions => Set<LabDocumentVersion>();
    // --- фінанси-хвиля (пакет 3.7): знижки й промокоди (FR-BIL-001) ---
    public DbSet<LabDiscount> Discounts => Set<LabDiscount>();
    public DbSet<LabOrderDiscount> OrderDiscounts => Set<LabOrderDiscount>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);
        ConfigurePlatform(mb); // пакет 3.10 «Платформа» (LisDbContext.Platform.cs)
        ModelRouteResources(mb); // пакет 3.8: ресурсна модель і технологічні карти
        ModelRegJournals(mb); // реєстраційні журнали (R4)
        ModelStand(mb); // стенд показу: прогони прокрутки вперед і заморозка
        ModelEpiSignals(mb); // епідмоніторинг: правила й сигнали кластерів
        ApplyEhealthCatalog(mb);
        ApplyMisOrganizations(mb);

        mb.Entity<LabOrder>().HasIndex(o => o.OrderNumber).IsUnique();
        mb.Entity<LabOrder>().HasIndex(o => o.Status);
        mb.Entity<LabOrder>().HasIndex(o => o.PatientId);
        // список замовлень пацієнта (кабінет, картка) — за датою без окремого сортування
        mb.Entity<LabOrder>().HasIndex(o => new { o.TenantId, o.PatientId, o.OrderDatetime });
        mb.Entity<LabOrder>().HasIndex(o => o.OrderDatetime);
        mb.Entity<LabOrder>().HasIndex(o => o.VerifyToken);
        mb.Entity<LabOrderSample>().HasIndex(s => s.Barcode).IsUnique();
        mb.Entity<LabOrderSample>().HasIndex(s => s.OrderId);
        mb.Entity<LabOrderSample>().Property(s => s.IsColdChainViolated).HasDefaultValue(false);
        ConfigurePreanalyticsWave(mb); // пакет 3.5: пункти забору, PWA кур'єра, резервні штрихкоди, простій, штативи, офлайн-синхронізація, політика зберігання
        mb.Entity<LabOrderTest>().HasIndex(t => t.OrderId);
        mb.Entity<LabOrderTest>().HasIndex(t => t.Status);
        mb.Entity<LabOrderTest>().HasIndex(t => t.TestCode);
        mb.Entity<LabTestResult>().HasIndex(r => r.OrderTestId).IsUnique();
        mb.Entity<LabTestResult>().HasIndex(r => r.Flag);
        mb.Entity<LabTestResult>().HasIndex(r => r.EnteredAt);
        // «верифіковано сьогодні» у зведенні робочого списку й аналітиці — діапазон за тенантом без повного перегляду результатів
        mb.Entity<LabTestResult>().HasIndex(r => new { r.TenantId, r.VerifiedAt });
        // B2/B5: сталий ключ повідомлення приладу — ідемпотентність прийому та перевірка зв'язку повідомлення з результатами
        mb.Entity<LabAnalyzerMessage>().HasIndex(m => new { m.TenantId, m.AnalyzerId, m.MessageKey }).IsUnique();
        mb.Entity<LabTestResult>().HasIndex(r => r.RawMessageId);
        mb.Entity<LabResultAttempt>().HasIndex(a => a.RawMessageId);
        mb.Entity<LabResultHistory>().HasIndex(h => h.RawMessageId);
        mb.Entity<LabTestDefinition>().HasIndex(t => t.Code).IsUnique();
        mb.Entity<LabTestProfile>().HasIndex(p => p.Code).IsUnique();
        mb.Entity<LabReferenceLayer>().HasIndex(l => new { l.TestCode, l.MethodCode, l.PriorityOrder });
        mb.Entity<LabQcResult>().HasIndex(q => new { q.QcMaterialId, q.TestCode, q.RunAt });
        // розширений ВКЯ і ЗОЯ
        mb.Entity<LabQcTea>().HasIndex(t => new { t.TestCode, t.AnalyzerId, t.ValidTo });
        mb.Entity<LabQcEvent>().HasIndex(e => new { e.AnalyzerId, e.OccurredAt });
        mb.Entity<LabQcEvent>().HasIndex(e => new { e.Source, e.SourceRef });
        mb.Entity<LabQcCalibratorUncertainty>().HasIndex(c => new { c.AnalyzerId, c.TestCode, c.ValidFrom });
        mb.Entity<LabQcSignature>().HasIndex(s => new { s.DocumentType, s.DocumentId });
        mb.Entity<LabEqaAnalyte>().HasIndex(a => new { a.ProgramId, a.TestCode, a.AnalyzerId }).IsUnique();
        mb.Entity<LabEqaRound>().HasIndex(r => new { r.ProgramId, r.RoundNumber }).IsUnique();
        mb.Entity<LabEqaRound>().HasIndex(r => new { r.Status, r.DueAt });
        mb.Entity<LabEqaSample>().HasIndex(x => x.Barcode).IsUnique();
        mb.Entity<LabEqaSample>().HasIndex(x => new { x.RoundId, x.SampleCode }).IsUnique();
        mb.Entity<LabEqaResult>().HasIndex(x => new { x.SampleId, x.AnalyteId }).IsUnique();
        mb.Entity<LabEqaResult>().HasIndex(x => new { x.TestCode, x.AnalyzerId });
        mb.Entity<LabEqaAlternative>().HasIndex(x => new { x.TestCode, x.PerformedAt });
        mb.Entity<LabComparabilityStudy>().HasIndex(x => new { x.TestCode, x.PlannedAt });
        mb.Entity<LabComparabilityValue>().HasIndex(x => new { x.StudyId, x.SampleLabel, x.AnalyzerId }).IsUnique();
        mb.Entity<LabMethodValidation>().HasIndex(x => new { x.TestCode, x.AnalyzerId, x.Status });
        mb.Entity<LabQcRisk>().HasIndex(x => new { x.TestCode, x.AnalyzerId, x.Status });
        // обладнання: паспорт 1:1 з приладом; журнал подій за приладом і часом; один рядок look-back на тест у межах події
        mb.Entity<LabEquipmentPassport>().HasIndex(p => p.AnalyzerId).IsUnique();
        mb.Entity<LabEquipmentDocument>().HasIndex(d => d.AnalyzerId);
        mb.Entity<LabEquipmentEvent>().HasIndex(e => new { e.AnalyzerId, e.StartedAt });
        mb.Entity<LabEquipmentEvent>().HasIndex(e => new { e.PlanId, e.AnalyzerId });
        mb.Entity<LabEquipmentDowntime>().HasIndex(d => new { d.AnalyzerId, d.EndedAt });
        mb.Entity<LabEquipmentLookback>().HasIndex(l => new { l.EventId, l.OrderTestId }).IsUnique();
        mb.Entity<LabResultAttachment>().HasIndex(a => a.OrderTestId);
        mb.Entity<LabResultAttachment>().HasIndex(a => new { a.OrderId, a.SampleId });
        // склад: код позиції унікальний; залишок = сума рухів за позицією/підрозділом; норма — одна на (показник, позиція)
        mb.Entity<LabStockItem>().HasIndex(i => i.Code).IsUnique();
        mb.Entity<LabStockLevel>().HasIndex(l => new { l.ItemId, l.DivisionId });
        mb.Entity<LabStockMovement>().HasIndex(m => new { m.ItemId, m.DivisionId });
        mb.Entity<LabStockMovement>().HasIndex(m => new { m.Kind, m.RelatedId });
        mb.Entity<LabStockInventory>().HasIndex(i => i.Number).IsUnique();
        mb.Entity<LabStockInventory>().HasMany(i => i.Lines).WithOne(l => l.Inventory).HasForeignKey(l => l.InventoryId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabPurchaseRequest>().HasIndex(r => r.Number).IsUnique();
        mb.Entity<LabPurchaseRequest>().HasMany(r => r.Lines).WithOne(l => l.Request).HasForeignKey(l => l.RequestId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabCostNorm>().HasIndex(n => new { n.TestCode, n.ItemId }).IsUnique();
        // мікробіологія: зіставлення кодів за (scope, kind, код ЛІС); коди правил, локалізацій і профілів приладів
        mb.Entity<LabMicroCodeMap>().HasIndex(m => new { m.Scope, m.Kind, m.LisCode });
        mb.Entity<LabMicroCodeMap>().HasIndex(m => new { m.Scope, m.Kind, m.ExternalCode });
        mb.Entity<LabMicroExpertRule>().HasIndex(r => r.Code);
        mb.Entity<LabMicroInfectionLocus>().HasIndex(l => l.Code);
        mb.Entity<LabMicroInstrumentProfile>().HasIndex(p => p.Code);
        mb.Entity<LabAssayProtocol>().HasIndex(x => x.Code);
        mb.Entity<LabPlateRun>().HasIndex(x => x.Number);
        mb.Entity<LabPlateWell>().HasIndex(x => new { x.RunId, x.Well });
        // звіти й документи: доставка за замовленням/каналом і чергою повторів; налаштування — одне на контрагента; номер акта унікальний
        mb.Entity<LabReportDelivery>().HasIndex(d => new { d.OrderId, d.Channel });
        mb.Entity<LabReportDelivery>().HasIndex(d => new { d.Status, d.NextAttemptAt });
        mb.Entity<LabReportDeliverySetting>().HasIndex(d => new { d.TargetType, d.TargetId }).IsUnique();
        mb.Entity<LabReportHandoverAct>().HasIndex(a => a.Number).IsUnique();
        mb.Entity<LabReportSchedule>().HasIndex(r => r.NextRunAt);
        mb.Entity<LabLabelTemplate>().HasIndex(t => t.DivisionId);
        mb.Entity<LabDocument>().HasIndex(d => d.Category);
        mb.Entity<LabDocumentVersion>().HasIndex(v => new { v.DocumentId, v.VersionNo }).IsUnique();
        // фінанси-хвиля: код знижки унікальний в організації; промокод шукається за значенням; одна чинна знижка на замовлення
        mb.Entity<LabDiscount>().HasIndex(d => new { d.TenantId, d.Code }).IsUnique();
        mb.Entity<LabDiscount>().HasIndex(d => d.PromoCode);
        mb.Entity<LabOrderDiscount>().HasIndex(d => new { d.OrderId, d.IsActive });
        // нові обов'язкові колонки існуючих таблиць (пакет 3.7): значення для наявних рядків — у БД
        mb.Entity<LabPayer>().Property(p => p.CreditLimitMode).HasDefaultValue("WARN");
        mb.Entity<LabOrder>().Property(o => o.DiscountAmount).HasDefaultValue(0m);
        mb.Entity<LabOrder>().Property(o => o.LimitExcessAmount).HasDefaultValue(0m);
        // нові обов'язкові колонки існуючих таблиць мікробіології (пакет 3.3): значення для наявних рядків — у БД
        mb.Entity<LabCultureOrder>().Property(c => c.HospitalAcquiredAuto).HasDefaultValue(true).HasSentinel(true);
        mb.Entity<LabSusceptibilityResult>().Property(s => s.IsAtu).HasDefaultValue(false);
        mb.Entity<LabSusceptibilityResult>().Property(s => s.HiddenOnReport).HasDefaultValue(false);
        mb.Entity<LabSusceptibilityResult>().Property(s => s.RuleCancelled).HasDefaultValue(false);
        mb.Entity<LabAnalyzerLockout>().HasIndex(l => new { l.AnalyzerId, l.ResolvedAt });
        mb.Entity<LabAnalyzer>().HasIndex(a => a.Code).IsUnique();
        mb.Entity<LabConnectorInstallation>().HasIndex(c => c.ApiKeyHash);
        mb.Entity<LabConnectorInstallation>().HasIndex(c => c.InstallKey).IsUnique();
        mb.Entity<LabAuditLog>().HasIndex(a => new { a.Entity, a.EntityId });
        mb.Entity<LabAuditLog>().HasIndex(a => a.At);
        mb.Entity<LabArchiveCell>().HasIndex(c => new { c.RackId, c.RowNum, c.ColNum }).IsUnique();
        mb.Entity<LabEucastBreakpoint>().HasIndex(b => new { b.OrganismId, b.AntibioticId, b.EucastVersion }).IsUnique();
        mb.Entity<LabSection>().HasIndex(s => s.Code).IsUnique();
        mb.Entity<LabSectionJournalEntry>().HasIndex(j => new { j.LabSectionId, j.RegisteredAt });
        mb.Entity<LabSectionJournalEntry>().HasIndex(j => new { j.OrderId, j.LabSectionId, j.SampleId }).IsUnique();
        mb.Entity<LabSampleStageEvent>().HasIndex(e => new { e.SampleId, e.At });
        mb.Entity<LabOrderFavorite>().HasIndex(f => f.EmployeeId);
        mb.Entity<LabOrderSample>().HasOne(s => s.ParentSample).WithMany().HasForeignKey(s => s.ParentSampleId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<LabOrderTest>().HasIndex(t => t.ReleasedAt);

        mb.Entity<LabEhealthExchangeLog>().HasIndex(l => l.At);
        mb.Entity<LabPriceList>().HasIndex(p => p.Code).IsUnique();
        mb.Entity<LabPriceListItem>().HasIndex(i => new { i.PriceListId, i.ProfileId, i.TestId });
        mb.Entity<LabPayer>().HasIndex(p => p.Code).IsUnique();
        mb.Entity<MisPatientInsurance>().HasIndex(p => p.PatientCardId);
        mb.Entity<OrdPatientInsurance>().HasIndex(p => p.PatientCardId);
        mb.Entity<LabOrderCharge>().HasIndex(c => c.OrderId);
        mb.Entity<LabPayment>().HasIndex(p => p.OrderId);
        mb.Entity<LabInvoice>().HasIndex(i => i.Number).IsUnique();
        mb.Entity<LabOrder>().HasMany(o => o.Charges).WithOne(c => c.Order).HasForeignKey(c => c.OrderId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabOrder>().HasIndex(o => o.EhealthReferralId);
        mb.Entity<LabOrder>().HasIndex(o => o.ReferralType);
        mb.Entity<EheIncomingMedicalReferral>().HasIndex(r => r.RefNumber);
        mb.Entity<LabPerformer>().HasIndex(p => p.Code).IsUnique();
        mb.Entity<LabPerformerTest>().HasIndex(p => new { p.PerformerId, p.TestId }).IsUnique();
        mb.Entity<LabSendOut>().HasIndex(s => s.Number).IsUnique();
        mb.Entity<LabSendOutItem>().HasIndex(i => i.OrderTestId);
        mb.Entity<LabOrderAttachment>().HasIndex(a => a.OrderId);
        mb.Entity<LabOrderTest>().HasIndex(t => t.PerformerId);
        mb.Entity<LabUnit>().HasIndex(u => u.Code).IsUnique();
        mb.Entity<LabAgeGroup>().HasIndex(g => g.Code).IsUnique();
        mb.Entity<LabRejectionReason>().HasIndex(r => r.Code).IsUnique();
        mb.Entity<LabCancelReason>().HasIndex(r => r.Code).IsUnique();
        mb.Entity<LabUnitConversion>().HasIndex(c => new { c.TestCode, c.FromUnitId, c.ToUnitId }).IsUnique();
        mb.Entity<LabUnitConversion>().HasOne(c => c.FromUnit).WithMany().HasForeignKey(c => c.FromUnitId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<LabUnitConversion>().HasOne(c => c.ToUnit).WithMany().HasForeignKey(c => c.ToUnitId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<LabTestDefinition>().HasOne<LabUnit>().WithMany().HasForeignKey(t => t.UnitId);
        mb.Entity<LabTestSynonym>().HasIndex(x => new { x.TestCode, x.Synonym });
        mb.Entity<LabWorkCalendarDay>().HasIndex(x => x.Day).IsUnique();
        mb.Entity<LabReagentItem>().HasIndex(x => x.Code).IsUnique();
        mb.Entity<LabCalibration>().HasIndex(c => new { c.AnalyzerId, c.TestCode, c.PerformedAt });
        mb.Entity<LabCriticalAlert>().HasIndex(a => a.ResultId).IsUnique();
        mb.Entity<LabCriticalAlert>().HasIndex(a => new { a.Status, a.EscalateAt });
        mb.Entity<LabCriticalAlert>().HasOne<OrdPatient>().WithMany().HasForeignKey(a => a.PatientId);
        mb.Entity<LabCriticalAlert>().HasOne<OrgEmployee>().WithMany().HasForeignKey(a => a.DoctorEmployeeId);
        mb.Entity<LabSop>().HasIndex(s => new { s.Code, s.Version }).IsUnique();
        mb.Entity<LabSopAcknowledgement>().HasIndex(a => new { a.SopId, a.EmployeeId }).IsUnique();
        mb.Entity<LabSopAcknowledgement>().HasOne<LabSop>().WithMany().HasForeignKey(a => a.SopId);
        mb.Entity<LabSopAcknowledgement>().HasOne<OrgEmployee>().WithMany().HasForeignKey(a => a.EmployeeId);
        mb.Entity<LabStaffCompetency>().HasIndex(c => new { c.EmployeeId, c.Kind, c.TargetCode });
        mb.Entity<LabStaffCompetency>().HasOne<OrgEmployee>().WithMany().HasForeignKey(c => c.EmployeeId);
        mb.Entity<LabPatientConsent>().HasIndex(c => new { c.PatientId, c.Kind }).IsUnique();
        mb.Entity<LabPatientConsent>().HasOne<OrdPatient>().WithMany().HasForeignKey(c => c.PatientId);
        mb.Entity<LabPatientMerge>().HasIndex(m => new { m.TenantId, m.SourcePatientId }).IsUnique();
        mb.Entity<LabPatientMerge>().HasIndex(m => new { m.TenantId, m.TargetPatientId });
        mb.Entity<LabPatientMerge>().HasOne<OrdPatient>().WithMany().HasForeignKey(m => m.SourcePatientId);
        mb.Entity<LabPatientMerge>().HasOne<OrdPatient>().WithMany().HasForeignKey(m => m.TargetPatientId);
        mb.Entity<LabSettings>().HasOne<OrgEmployee>().WithMany().HasForeignKey(s => s.CriticalEscalationEmployeeId);
        mb.Entity<LabTestResult>().Property(r => r.IsCalculated).HasDefaultValue(false);
        mb.Entity<LabTestResult>().Property(r => r.OutOfLinearity).HasDefaultValue(false);
        mb.Entity<LabOrderTest>().Property(t => t.RerunCount).HasDefaultValue(0);
        mb.Entity<LabReagentLot>().Property(l => l.UnitsPerTest).HasDefaultValue(1).HasSentinel(1);
        mb.Entity<LabOrderSample>().HasIndex(s => s.ExternalBarcode).IsUnique();
        mb.Entity<LabCourierRoute>().HasIndex(r => r.Code).IsUnique();
        mb.Entity<LabCourierRoutePoint>().HasIndex(p => new { p.RouteId, p.Seq });
        mb.Entity<LabCourierRoute>().HasMany(r => r.Points).WithOne(p => p.Route).HasForeignKey(p => p.RouteId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabCourierCheckpoint>().HasIndex(c => new { c.ManifestId, c.ScannedAt });
        mb.Entity<LabTransportContainerType>().HasIndex(t => t.Code).IsUnique();
        mb.Entity<LabTransportContainer>().HasIndex(c => c.Barcode).IsUnique();
        mb.Entity<LabTransportContainer>().HasIndex(c => c.Status);
        mb.Entity<LabTransportContainer>().HasOne(c => c.Type).WithMany().HasForeignKey(c => c.TypeId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<LabTransportContainer>().HasOne(c => c.Manifest).WithMany().HasForeignKey(c => c.ManifestId).OnDelete(DeleteBehavior.SetNull);
        mb.Entity<LabTransportContainer>().HasMany(c => c.Items).WithOne(i => i.Container).HasForeignKey(i => i.ContainerId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabTransportContainerItem>().HasIndex(i => new { i.ContainerId, i.Position }).IsUnique();
        mb.Entity<LabTransportContainerItem>().HasIndex(i => new { i.ContainerId, i.SampleId }).IsUnique();
        mb.Entity<LabTransportContainerItem>().HasIndex(i => new { i.TenantId, i.SampleId });
        mb.Entity<LabTransportContainerEvent>().HasOne(e => e.Container).WithMany().HasForeignKey(e => e.ContainerId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabTransportContainerEvent>().HasIndex(e => new { e.ContainerId, e.At });
        mb.Entity<LabReportTemplate>().HasIndex(x => new { x.Variant, x.Version }).IsUnique();
        mb.Entity<LabReportArchive>().HasIndex(a => new { a.OrderId, a.VersionNo }).IsUnique();
        mb.Entity<LabReportRun>().HasIndex(r => r.RunAt);
        mb.Entity<LabReportRun>().HasOne<OrdPatient>().WithMany().HasForeignKey(r => r.PatientId);
        mb.Entity<LabStatDaily>().HasIndex(s => s.Day);
        mb.Entity<LabNotifyChannel>().HasIndex(c => c.Channel).IsUnique();
        mb.Entity<LabNotifyTemplate>().HasIndex(t => new { t.Code, t.Kind }).IsUnique();
        mb.Entity<LabPatientMessengerLink>().HasIndex(l => new { l.PatientId, l.Channel });
        mb.Entity<LabPatientMessengerLink>().HasIndex(l => new { l.Channel, l.ExternalId });
        mb.Entity<LabPatientMessengerLink>().HasOne<OrdPatient>().WithMany().HasForeignKey(l => l.PatientId);
        mb.Entity<LabPortalOtp>().HasIndex(o => new { o.ContactHash, o.CreatedOn });
        mb.Entity<LabCitoSlaRule>().HasIndex(r => new { r.Kind, r.DepartmentId, r.Category });
        mb.Entity<LabDutyShift>().HasIndex(d => new { d.DepartmentId, d.StartsAt });
        mb.Entity<LabCallAttempt>().HasIndex(c => c.StartedAt);
        mb.Entity<LabEmployeeMessengerLink>().HasIndex(l => new { l.EmployeeId, l.Channel });
        mb.Entity<LabEmployeeMessengerLink>().HasIndex(l => new { l.Channel, l.ExternalId });
        mb.Entity<LabPatientNotification>().HasIndex(n => n.IdempotencyKey).IsUnique();
        mb.Entity<LabPatientNotification>().HasIndex(n => new { n.Status, n.NextAttemptAt });
        mb.Entity<LabPatientNotification>().HasOne<OrgEmployee>().WithMany().HasForeignKey(n => n.RecipientEmployeeId);
        mb.Entity<LabPatientNotification>().Property(n => n.RecipientType).HasDefaultValue("PATIENT");
        mb.Entity<OrdPatient>().Property(p => p.SubscribedToNotifications).HasDefaultValue(false);
        mb.Entity<LabEhealthIntervention>().HasIndex(i => i.Code).IsUnique();
        mb.Entity<LabInterventionMap>().HasIndex(m => new { m.TenantId, m.InterventionId });
        mb.Entity<LabInterventionMapTest>().HasIndex(t => new { t.MapId, t.TestId }).IsUnique();
        mb.Entity<LabInterventionMapTest>().HasOne(t => t.Map).WithMany(m => m.Tests).HasForeignKey(t => t.MapId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabAnalyzerService>().HasIndex(s => new { s.AnalyzerId, s.ProfileId }).IsUnique();
        mb.Entity<LabOrderItem>().HasOne(i => i.Order).WithMany(o => o.Items).HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabOrderItem>().HasIndex(i => new { i.TenantId, i.OrderId });
        mb.Entity<LabOrderItem>().HasIndex(i => new { i.TenantId, i.InterventionId });
        mb.Entity<LabOrderItem>().HasIndex(i => new { i.TenantId, i.ProfileId });
        mb.Entity<LabOrderItemIndicator>().HasOne(x => x.Item).WithMany(i => i.Indicators).HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabOrderItemIndicator>().HasIndex(x => new { x.TenantId, x.ItemId });
        mb.Entity<LabOrder>().HasIndex(o => o.MisReferralId);
        // потік mis: задачі співставлення й розклади призначень МІС
        mb.Entity<LabInterventionMapProposal>().HasIndex(p => new { p.TenantId, p.Status, p.InterventionCode });
        mb.Entity<LabMisReferralSchedule>().HasIndex(x => new { x.TenantId, x.MisReferralId });
        mb.Entity<LabMisReferralOccurrence>().HasIndex(x => new { x.ScheduleId, x.No }).IsUnique();
        mb.Entity<LabMisReferralOccurrence>().HasIndex(x => new { x.TenantId, x.Status, x.PlannedAt });
        mb.Entity<LabOrderTest>().HasIndex(t => new { t.AssignedAnalyzerId, t.Status });
        mb.Entity<LabRoutingLog>().HasIndex(l => l.OrderTestId);
        mb.Entity<LabRoutingLog>().HasIndex(l => l.At);
        mb.Entity<LabMisEventLog>().HasIndex(l => new { l.OrderId, l.At });
        mb.Entity<LabMisEventLog>().HasIndex(l => new { l.Status, l.NextAttemptAt });
        mb.Entity<LabServicePackage>().HasIndex(p => p.Code).IsUnique();
        mb.Entity<LabOrder>().Property(o => o.PackageChangedByDoctor).HasDefaultValue(false);
        mb.Entity<LabOrder>().Property(o => o.DistributionStatus).HasDefaultValue("NONE");
        mb.Entity<LabAnalyzer>().Property(a => a.Kind).HasDefaultValue("ANALYZER");
        mb.Entity<LabAnalyzer>().Property(a => a.ServiceStatus).HasDefaultValue("ACTIVE");
        mb.Entity<LabAnalyzer>().Property(a => a.AvgTatMinutes).HasDefaultValue(30).HasSentinel(30);
        mb.Entity<LabAnalyzerParameterMap>().Property(p => p.IsEnabled).HasDefaultValue(true).HasSentinel(true);
        mb.Entity<LabTestProfileItem>().Property(i => i.IsDefaultSelected).HasDefaultValue(true).HasSentinel(true);
        mb.Entity<LabEhealthSubmission>().HasIndex(s => new { s.OrderId, s.Status });
        mb.Entity<EheOutbox>().HasIndex(o => o.IdempotencyKey).IsUnique();
        mb.Entity<EheOutbox>().HasIndex(o => new { o.Status, o.NextAttemptAt });
        mb.Entity<EheOutbox>().HasIndex(o => o.OrderId);
        mb.Entity<LabEhealthSpecimen>().HasIndex(x => new { x.TenantId, x.SampleId });
        mb.Entity<LabEhealthSpecimen>().HasIndex(x => x.EhealthId).IsUnique();
        mb.Entity<LabEhealthSignSession>().HasIndex(x => new { x.EmployeeId, x.State });
        mb.Entity<LabConclusionTemplate>().HasIndex(x => x.Code);
        mb.Entity<LabReportConclusion>().HasIndex(x => new { x.TenantId, x.OrderId }).IsUnique();
        mb.Entity<LabOrderConsent>().HasIndex(x => new { x.TenantId, x.OrderId, x.RecipientKind });
        mb.Entity<LabReportConclusion>().HasOne<LabOrder>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabReportConclusion>().HasOne<OrgEmployee>().WithMany().HasForeignKey(x => x.PerformerEmployeeId);
        mb.Entity<LabReportConclusion>().HasOne<OrgEmployee>().WithMany().HasForeignKey(x => x.InterpreterEmployeeId);
        mb.Entity<LabReportConclusion>().HasIndex(x => new { x.TenantId, x.PerformerEmployeeId });
        mb.Entity<LabReportConclusion>().HasIndex(x => new { x.TenantId, x.InterpreterEmployeeId });
        mb.Entity<LabOrder>().Property(o => o.EhealthStatus).HasDefaultValue("NOT_SENT");
        mb.Entity<LabOrder>().Property(o => o.PublishPending).HasDefaultValue(false);
        mb.Entity<EheIncomingMedicalReferral>().Property(r => r.UsedInEhealth).HasDefaultValue(false);
        mb.Entity<LabPreauth>().HasIndex(p => p.Number).IsUnique();
        mb.Entity<LabPreauth>().HasIndex(p => new { p.PayerId, p.Status });
        mb.Entity<LabPreauth>().HasIndex(p => new { p.TenantId, p.PayerId });
        mb.Entity<LabPreauth>().HasIndex(p => new { p.TenantId, p.PatientId });
        mb.Entity<LabPreauth>().HasIndex(p => new { p.TenantId, p.PatientInsuranceId });
        mb.Entity<LabPreauthItem>().HasOne(i => i.Preauth).WithMany().HasForeignKey(i => i.PreauthId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabPreauthItem>().HasIndex(i => new { i.TenantId, i.PreauthId });
        mb.Entity<LabCashRegister>().HasIndex(r => r.Code).IsUnique();
        mb.Entity<LabCashRegister>().HasIndex(r => new { r.TenantId, r.DepartmentId });
        mb.Entity<LabCashShift>().HasIndex(s => new { s.RegisterId, s.Status });
        mb.Entity<LabCashShift>().HasIndex(s => s.Number).IsUnique();
        mb.Entity<LabCashShift>().HasIndex(s => new { s.TenantId, s.RegisterId });
        mb.Entity<LabFiscalReceipt>().HasIndex(r => new { r.TenantId, r.PaymentId });
        mb.Entity<LabFiscalReceipt>().HasIndex(r => new { r.ShiftId, r.Status });
        mb.Entity<LabFinanceExport>().HasIndex(e => e.Number).IsUnique();
        mb.Entity<LabPerformerInvoice>().HasIndex(i => new { i.PerformerId, i.Number });
        mb.Entity<LabPerformerInvoice>().HasIndex(i => new { i.TenantId, i.PerformerId });
        mb.Entity<LabPerformerInvoiceLine>().HasOne(l => l.Invoice).WithMany().HasForeignKey(l => l.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabPerformerInvoiceLine>().HasIndex(l => new { l.TenantId, l.InvoiceId });
        mb.Entity<LabPerformerInvoiceLine>().HasIndex(l => new { l.TenantId, l.SendOutItemId });
        mb.Entity<LabPerformerEvaluation>().HasIndex(e => new { e.PerformerId, e.Year }).IsUnique();
        mb.Entity<LabPerformerEvaluation>().HasIndex(e => new { e.TenantId, e.PerformerId });
        mb.Entity<LabQueueService>().HasIndex(s => s.Code).IsUnique();
        mb.Entity<LabQueueRoom>().HasIndex(r => r.Code).IsUnique();
        mb.Entity<LabQueueTicket>().HasIndex(t => new { t.QueueDay, t.ServiceCode, t.Seq }).IsUnique();
        mb.Entity<LabQueueTicket>().HasIndex(t => new { t.QueueDay, t.Status });
        mb.Entity<LabQueueTicket>().HasIndex(t => t.AccessCode);
        mb.Entity<LabQueueTicket>().HasIndex(t => new { t.TenantId, t.PatientId });
        mb.Entity<LabPartnerAccess>().HasIndex(a => a.KeyHash).IsUnique();
        mb.Entity<LabPartnerAccess>().HasIndex(a => new { a.Kind, a.SubjectId });
        mb.Entity<LabPatientAppLink>().HasIndex(l => new { l.IntegrationId, l.ExternalProfile }).IsUnique();
        mb.Entity<LabPatientAppLink>().HasIndex(l => new { l.TenantId, l.PatientId });
        mb.Entity<LabIntegrationExchange>().HasIndex(x => new { x.TenantId, x.EntityType, x.EntityId });
        mb.Entity<LabIntegrationExchange>().HasIndex(x => new { x.TenantId, x.System, x.Status });
        mb.Entity<LabIntegrationExchange>().HasIndex(x => new { x.TenantId, x.ExternalId });
        mb.Entity<LabPatientAppLink>().Property(l => l.MatchedBy).HasDefaultValue(PatientAppMatch.InnBirthdate);
        mb.Entity<LabPatientAppLink>().Property(l => l.ConsentConfirmed).HasDefaultValue(false);
        mb.Entity<LabPatientAppLinkRequest>().Property(r => r.ConsentConfirmed).HasDefaultValue(false);
        mb.Entity<LabPatientAppLinkRequest>().HasIndex(r => new { r.TenantId, r.Status });
        mb.Entity<LabPatientAppLinkRequest>().Property(r => r.Status).HasDefaultValue(PatientAppRequestStatuses.Pending);
        mb.Entity<LabPatientAppLinkRequest>().Property(r => r.Reason).HasDefaultValue(PatientAppRequestReasons.Ambiguous);
        mb.Entity<LabPatientAppLinkRequest>().Property(r => r.CandidatePatientIds).HasDefaultValue("[]");
        mb.Entity<LabOrder>().HasIndex(o => o.LabDepartment);
        mb.Entity<LabPathReferral>().HasIndex(r => new { r.TenantId, r.OrderId }).IsUnique();
        mb.Entity<LabPathReferral>().HasOne(r => r.Order).WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabPathReferral>().HasIndex(r => r.IntakeStatus);
        mb.Entity<LabPathReferral>().HasIndex(r => new { r.TenantId, r.PathologistId });
        mb.Entity<LabPathReferral>().HasIndex(r => new { r.TenantId, r.AssistantId });
        mb.Entity<LabPathObject>().HasIndex(o => o.OrderId);
        mb.Entity<LabPathObject>().HasIndex(o => o.Barcode);
        mb.Entity<LabPathObject>().HasMany(o => o.Blocks).WithOne().HasForeignKey(b => b.ObjectId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabPathBlock>().HasIndex(b => new { b.TenantId, b.ObjectId });
        mb.Entity<LabPathBlock>().HasIndex(b => b.OrderId);
        mb.Entity<LabPathBlock>().HasIndex(b => b.Barcode);
        mb.Entity<LabPathBlock>().HasIndex(b => new { b.TenantId, b.RoomId });
        mb.Entity<LabPathBlock>().HasMany(b => b.Slides).WithOne().HasForeignKey(s => s.BlockId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabPathSlide>().HasIndex(s => new { s.TenantId, s.BlockId });
        mb.Entity<LabPathSlide>().HasIndex(s => s.OrderId);
        mb.Entity<LabPathSlide>().HasIndex(s => s.Barcode);
        mb.Entity<LabPathStageLog>().HasIndex(l => new { l.OrderId, l.PerformedAt });
        mb.Entity<LabPathSlideImage>().HasIndex(i => new { i.TenantId, i.SlideId });
        mb.Entity<LabPathSlideImage>().HasIndex(i => new { i.TenantId, i.AttachmentId });
        mb.Entity<LabPathSlideAnnotation>().HasIndex(a => new { a.TenantId, a.SlideId });
        mb.Entity<LabPathSlideAnnotation>().HasIndex(a => new { a.TenantId, a.OrderId });
        mb.Entity<LabPathReport>().HasIndex(r => new { r.OrderId, r.Version });
        mb.Entity<LabPathReport>().HasMany(r => r.Ihc).WithOne().HasForeignKey(i => i.ReportId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabPathIhcResult>().HasIndex(i => new { i.TenantId, i.ReportId });
        mb.Entity<LabPathCitoNotice>().HasIndex(n => n.OrderId);
        mb.Entity<LabPathIssue>().HasIndex(i => new { i.BlockId, i.ReturnedAt });
        mb.Entity<LabPathArchiveTask>().HasIndex(t => new { t.TenantId, t.IssueId, t.Kind }).IsUnique();
        mb.Entity<LabPathArchiveTask>().HasIndex(t => new { t.TenantId, t.Status });
        mb.Entity<LabPathSendOut>().HasIndex(x => new { x.BlockId, x.Status });
        mb.Entity<LabPathSendOut>().HasIndex(x => x.OrderId);
        mb.Entity<LabPathSendOut>().HasIndex(x => new { x.TenantId, x.PerformerId });
        mb.Entity<LabPathDevice>().HasIndex(d => d.Code).IsUnique();
        mb.Entity<LabIcdo>().HasIndex(i => new { i.Axis, i.Code }).IsUnique();
        mb.Entity<LabStainMethod>().HasIndex(m => m.Code).IsUnique();
        mb.Entity<LabPathMaterialType>().HasIndex(m => m.Code).IsUnique();
        mb.Entity<LabPathCytoItem>().HasIndex(x => new { x.Kind, x.Code }).IsUnique();
        mb.Entity<LabPathPrice>().HasIndex(x => x.Code).IsUnique();

        mb.Entity<OrgEmployee>().HasOne(e => e.LabSettings).WithOne(s => s.Employee).HasForeignKey<LabEmployeeSettings>(s => s.EmployeeId);
        mb.Entity<OrgEmployee>().Navigation(e => e.Person).AutoInclude();
        mb.Entity<OrgEmployee>().Navigation(e => e.LabSettings).AutoInclude();
        mb.Entity<OrgEmployee>().Property(e => e.PositionTypeIds).HasColumnType("character varying(64)[]");
        mb.Entity<OrgEmployee>().HasIndex(e => e.PositionTypeIds);
        mb.Entity<LabEmployeeSettings>().Property(s => s.LabRoles).HasColumnType("character varying(32)[]");
        mb.Entity<IdMembership>().Property(m => m.RoleIds).HasColumnType("uuid[]");
        mb.Entity<CmnPerson>().HasIndex(p => new { p.LastName, p.Name });
        mb.Entity<OrdPatient>().HasIndex(p => p.Caption);
        mb.Entity<OrdPatient>().HasIndex(p => new { p.LastName, p.Name });
        mb.Entity<OrdPatient>().Property<string?>("GenderId").HasMaxLength(64);
        mb.Entity<OrdPatient>().Property(p => p.Sex).HasDefaultValue("unknown");
        mb.Entity<OrdPatientIdentifier>().HasIndex(i => new { i.TenantId, i.System, i.Value }).IsUnique();
        mb.Entity<OrdOrderIdentifier>().HasIndex(i => new { i.TenantId, i.System, i.Value });
        mb.Entity<OrdRequester>().Property(r => r.Identifiers).HasDefaultValueSql("'[]'::jsonb");
        mb.Entity<LabSettings>(s =>
        {
            s.Property(x => x.ModuleQc).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.ModuleReagents).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.ModuleBiobank).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.ModuleMicrobiology).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.ModulePathologyExt).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.ModuleBloodGroupJournal).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.RequireDoctorVerification).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.ModulePreanalytics).HasDefaultValue(false);
            s.Property(x => x.ModuleQueue).HasDefaultValue(false);
            s.Property(x => x.ModuleDoctorPortal).HasDefaultValue(false);
            s.Property(x => x.ModuleClinicPortal).HasDefaultValue(false);
            s.Property(x => x.ModuleFinance).HasDefaultValue(false);
            s.Property(x => x.PreprintedBarcodes).HasDefaultValue(false);
            s.Property(x => x.LockClosedOrders).HasDefaultValue(false);
            s.Property(x => x.AcceptLongBarcodes).HasDefaultValue(false);
            s.Property(x => x.SimplifiedProcess).HasDefaultValue(false);
            s.Property(x => x.RequireCollectChecklist).HasDefaultValue(false);
            s.Property(x => x.RequireTwoPatientIdentifiers).HasDefaultValue(false);
            s.Property(x => x.DuplicateOrderWindowHours).HasDefaultValue(24).HasSentinel(24);
            s.Property(x => x.RequireTransferConsent).HasDefaultValue(false);
            s.Property(x => x.ResultAcceptWindowDays).HasDefaultValue(0);
            s.Property(x => x.IdentificationScheme).HasDefaultValue("TUBE_UNIQUE");
            s.Property(x => x.BlockOnExpiredCalibration).HasDefaultValue(false);
            s.Property(x => x.CalibrationWarnDays).HasDefaultValue(7).HasSentinel(7);
            s.Property(x => x.ReagentWriteOff).HasDefaultValue(false);
            s.Property(x => x.CriticalNotifyEnabled).HasDefaultValue(false);
            s.Property(x => x.CriticalEscalationMinutes).HasDefaultValue(30).HasSentinel(30);
            s.Property(x => x.CompetencyCheckMode).HasDefaultValue("OFF");
            s.Property(x => x.CompetencyCheckPoint).HasDefaultValue("VERIFY");
            s.Property(x => x.ReportUnitSystem).HasDefaultValue("AS_ENTERED");
            s.Property(x => x.CourierMaxTransitMinutes).HasDefaultValue(240).HasSentinel(240);
            s.Property(x => x.BloodGroupTestCodes).HasDefaultValue("BLOOD_ABO");
            s.Property(x => x.BloodGroupJournalOnlyVerified).HasDefaultValue(false);
            s.Property(x => x.RhTestCodes).HasDefaultValue("RH_FACTOR");
            s.Property(x => x.RoutingStrategy).HasDefaultValue("PRIORITY_THEN_LOAD");
            s.Property(x => x.RerouteOnOfflineMinutes).HasDefaultValue(30).HasSentinel(30);
            s.Property(x => x.AutoRerouteOffline).HasDefaultValue(false);
            s.Property(x => x.RequireDistributionConfirmation).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.DistributionTargetMinutes).HasDefaultValue(15).HasSentinel(15);
            s.Property(x => x.InterventionCategories).HasDefaultValue("laboratory_procedure");
            s.Property(x => x.InterventionSyncCron).HasDefaultValue("0 3 * * *");
            s.Property(x => x.EhealthSessionTtlMinutes).HasDefaultValue(30).HasSentinel(30);
            s.Property(x => x.EhealthSessionIdleMinutes).HasDefaultValue(15).HasSentinel(15);
            s.Property(x => x.EhealthSubmitInpatient).HasDefaultValue(false);
            s.Property(x => x.ProgressiveRelease).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.ConclusionTemplatesEnabled).HasDefaultValue(true).HasSentinel(true);
            s.Property(x => x.ResultPublishOn).HasDefaultValue("RELEASED");
            s.Property(x => x.PathologyCitoTargetMinutes).HasDefaultValue(20).HasSentinel(20);
            s.Property(x => x.PathologyFixationMinHours).HasDefaultValue(6).HasSentinel(6);
            s.Property(x => x.PathologyFixationMaxHours).HasDefaultValue(72).HasSentinel(72);
            s.Property(x => x.PathologyMirrorToSimplexCabinet).HasDefaultValue(false);
            s.Property(x => x.NcGroupRejectionsDaily).HasDefaultValue(false);
            s.Property(x => x.NcReminderDaysBefore).HasDefaultValue(1).HasSentinel(1);
            s.Property(x => x.NcRejectionMode).HasDefaultValue("ALL");
            s.Property(x => x.ConfidentialPatientNotice).HasDefaultValue("NONE");
        });

        mb.Entity<LabOrderTest>().HasOne(t => t.Result).WithOne(r => r.OrderTest).HasForeignKey<LabTestResult>(r => r.OrderTestId);
        mb.Entity<LabOrder>().HasMany(o => o.Samples).WithOne(s => s.Order).HasForeignKey(s => s.OrderId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<LabOrder>().HasMany(o => o.Tests).WithOne(t => t.Order).HasForeignKey(t => t.OrderId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<LabBiomaterialType>().Property(e => e.Id).ValueGeneratedNever();
        mb.Entity<LabTubeType>().Property(e => e.Id).ValueGeneratedNever();
        mb.Entity<LabMethodType>().Property(e => e.Id).ValueGeneratedNever();
        mb.Entity<LabAnalyzerType>().Property(e => e.Id).ValueGeneratedNever();
        mb.Entity<LabMicroOrganism>().Property(e => e.Id).ValueGeneratedNever();
        mb.Entity<LabAntibiotic>().Property(e => e.Id).ValueGeneratedNever();

        mb.Entity<UserDefaultValue>().HasAlternateKey(ent => new { ent.UserId, ent.EntityName });
        mb.Entity<RowLevelRight>().HasAlternateKey(r => new { r.ProfileId, r.EntityName, r.MainEntityName });
        mb.Entity<UserProfile>().HasIndex(u => u.UserId);
        mb.Entity<CmnPerson>().HasIndex(p => p.UserId);
        mb.Entity<SimpleDataDto>().HasNoKey().ToTable((string?)null);

        mb.Entity<LabNumerator>().HasKey(n => new { n.TenantId, n.Code });
        mb.Entity<LabWorkflowTemplate>().HasKey(t => new { t.TenantId, t.Code });
        mb.Entity<TnSequence>().HasKey(s => new { s.TenantId, s.Key, s.ScopeKey });
        mb.Entity<LabSeedMarker>().HasKey(m => new { m.TenantId, m.Code });
        mb.Entity<TnDivision>().HasIndex(d => new { d.TenantId, d.Code }).IsUnique();
        mb.Entity<TnDivision>().Property(d => d.Type).HasConversion(v => v.ToLowerInvariant(), v => v.ToUpperInvariant());
        mb.Entity<IdUser>().HasIndex(u => u.Sub).IsUnique();
        mb.Entity<IdMembership>().HasIndex(m => new { m.TenantId, m.UserId }).IsUnique();
        mb.Entity<IdMembershipDivision>().HasKey(d => new { d.MembershipId, d.DivisionId });
        mb.Entity<IdMembershipDivision>().HasIndex(d => new { d.TenantId, d.MembershipId, d.DivisionId }).IsUnique();
        mb.Entity<IdRole>().HasIndex(r => new { r.TenantId, r.Code }).IsUnique();
        mb.Entity<IdRolePermission>().HasIndex(r => new { r.TenantId, r.RoleId, r.PermissionCode }).IsUnique();
        mb.Entity<IdMembershipRole>().HasIndex(r => new { r.TenantId, r.MembershipId, r.RoleId }).IsUnique();
        mb.Entity<OrgEmployee>().Property(e => e.MembershipId).HasComputedColumnSql("id::uuid", stored: true);
        mb.Entity<OrgEmployee>().HasIndex(e => e.MembershipId).IsUnique();
        // потік bench (індекси в межах організації)
        mb.Entity<LabCountingTemplate>().HasIndex(t => new { t.TenantId, t.Code }).IsUnique();
        mb.Entity<LabDifferentialCount>().HasIndex(c => new { c.TenantId, c.OrderId, c.TemplateCode });
        mb.Entity<LabResultDictionaryItem>().HasIndex(i => new { i.TenantId, i.TestCode, i.ShortCode });
        mb.Entity<LabResultInterpretation>().HasIndex(i => new { i.TenantId, i.OrderId, i.OrderTestId });
        mb.Entity<LabInterpretationTemplate>().HasIndex(t => new { t.TenantId, t.TestCode, t.IsActive });
        mb.Entity<LabCriticalValue>().HasIndex(v => new { v.TenantId, v.TestCode, v.IsActive });
        mb.Entity<LabCriticalEscalationStep>().HasIndex(s => new { s.TenantId, s.StepNo });
        mb.Entity<LabUserPreference>().HasIndex(p => new { p.TenantId, p.EmployeeId, p.PrefKey }).IsUnique();
        // права доступу й диспетчерський пост (індекси в межах організації)
        mb.Entity<LabAccessRule>().HasIndex(r => new { r.TenantId, r.ResourceType, r.ResourceCode, r.SubjectType, r.SubjectId }).IsUnique();
        mb.Entity<LabAccessRule>().HasIndex(r => new { r.TenantId, r.SubjectType, r.SubjectId });
        mb.Entity<LabDispatchPanel>().HasIndex(p => new { p.TenantId, p.Code }).IsUnique();
        mb.Entity<LabNonconformity>().HasIndex(n => new { n.TenantId, n.Number }).IsUnique();
        mb.Entity<LabNonconformity>().HasIndex(n => new { n.TenantId, n.Source, n.SourceRef }).IsUnique();
        mb.Entity<LabNonconformity>().HasIndex(n => new { n.TenantId, n.Status, n.DueDate });
        mb.Entity<LabNonconformity>().HasIndex(n => new { n.TenantId, n.DetectedAt });
        mb.Entity<LabNonconformity>().Property(n => n.OccurrenceCount).HasDefaultValue(1).HasSentinel(1);
        mb.Entity<LabNonconformityAction>().HasIndex(a => new { a.TenantId, a.NonconformityId, a.No }).IsUnique();
        mb.Entity<LabNonconformityAction>().HasIndex(a => new { a.TenantId, a.ResponsibleId, a.Status, a.DueDate });
        mb.Entity<LabResultAccessLog>().HasIndex(a => new { a.TenantId, a.At });
        mb.Entity<LabResultAccessLog>().HasIndex(a => new { a.TenantId, a.OrderId, a.At });
        mb.Entity<LabResultAccessLog>().HasIndex(a => new { a.TenantId, a.PatientId, a.At });
        mb.Entity<OrgEmployee>().HasOne(e => e.Membership).WithMany().HasForeignKey(e => e.MembershipId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<LabPerformer>().HasOne<TnDivision>().WithMany().HasForeignKey(p => p.DepartmentId).OnDelete(DeleteBehavior.SetNull);
        mb.Entity<TnRequisites>().HasOne<TnTenant>().WithOne().HasForeignKey<TnRequisites>(r => r.TenantId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<TnSettings>().HasOne<TnTenant>().WithOne().HasForeignKey<TnSettings>(s => s.TenantId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<TnDivision>().HasOne<TnTenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<TnSequence>().HasOne<TnTenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<IdMembership>().HasOne<TnTenant>().WithMany().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<IdMembershipDivision>().HasOne<TnTenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrdPatient>().HasOne<TnTenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrdPatientIdentifier>().HasOne<TnTenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrdOrderIdentifier>().HasOne<TnTenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrdRequester>().HasOne<TnTenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrdPatientInsurance>().HasOne<TnTenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<IdRole>().HasOne<TnTenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<IdRolePermission>().HasOne<TnTenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<IdMembershipRole>().HasOne<TnTenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);

        foreach (var entity in mb.Model.GetEntityTypes().Where(e => typeof(ITenantScoped).IsAssignableFrom(e.ClrType)).ToList())
        {
            PrefixIndexesWithTenant(entity);
            SetTenantFilterMethod.MakeGenericMethod(entity.ClrType).Invoke(this, new object[] { mb });
        }
        ApplyDivisionFilters(mb);
        ApplyUuidColumns(mb);

        var guidConverter = new ValueConverter<Guid, string>(v => v.ToString(), v => Guid.Parse(v));
        var guidNullableConverter = new ValueConverter<Guid?, string?>(v => v.HasValue ? v.Value.ToString() : null, v => v == null ? null : Guid.Parse(v));

        var utcConverter = new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        var utcNullableConverter = new ValueConverter<DateTime?, DateTime?>(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        foreach (var entity in mb.Model.GetEntityTypes())
        {
            var tableAttr = entity.ClrType.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.Schema.TableAttribute), false);
            var mappedTable = entity.GetTableName();
            if (mappedTable != null)
            {
                if (tableAttr.Length == 0) entity.SetTableName(ToSnakeCase(entity.ClrType.Name));
                else if (entity.ClrType.Namespace == typeof(Profile).Namespace) entity.SetTableName(ToSnakeCase(mappedTable));
            }

            foreach (var prop in entity.GetProperties())
            {
                var colAttr = prop.PropertyInfo?.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.Schema.ColumnAttribute), false);
                if (colAttr == null || colAttr.Length == 0) prop.SetColumnName(ToSnakeCase(prop.Name));
                if (prop.ClrType == typeof(DateTime)) prop.SetValueConverter(utcConverter);
                if (prop.ClrType == typeof(DateTime?)) prop.SetValueConverter(utcNullableConverter);
                if (prop.ClrType == typeof(decimal) || prop.ClrType == typeof(decimal?)) prop.SetColumnType("NUMERIC(18,2)");
                if (prop.ClrType == typeof(Guid)) { prop.SetValueConverter(guidConverter); prop.SetMaxLength(64); }
                if (prop.ClrType == typeof(Guid?)) { prop.SetValueConverter(guidNullableConverter); prop.SetMaxLength(64); }
            }
            foreach (var key in entity.GetKeys())
                key.SetName(key.IsPrimaryKey() ? ToSnakeCase($"pk_{entity.GetTableName()}") : ToSnakeCase($"ak_{entity.GetTableName()}_{string.Join("_", key.Properties.Select(p => p.Name))}"));
            foreach (var fk in entity.GetForeignKeys())
            {
                fk.SetConstraintName(ToSnakeCase($"fk_{entity.GetTableName()}_{string.Join("_", fk.Properties.Select(p => p.Name))}"));
                if (fk.DeleteBehavior == DeleteBehavior.Cascade && !fk.IsRequired) fk.DeleteBehavior = DeleteBehavior.SetNull;
            }
            foreach (var ix in entity.GetIndexes())
                ix.SetDatabaseName(ToSnakeCase($"ix_{entity.GetTableName()}_{string.Join("_", ix.Properties.Select(p => p.Name))}"));
        }
    }

    private void SetTenantFilter<TEntity>(ModelBuilder mb) where TEntity : class, ITenantScoped =>
        mb.Entity<TEntity>().HasQueryFilter(e => e.TenantId == CurrentTenantId);

    private void ApplyDivisionFilters(ModelBuilder mb)
    {
        mb.Entity<TnDivision>().HasQueryFilter(d => d.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || AllowedDepartmentIds.Contains(d.Id)));
        mb.Entity<LabOrder>().HasQueryFilter(o => o.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || (o.DepartmentId != null && AllowedDepartmentIds.Contains(o.DepartmentId!))));
        mb.Entity<OrdPatient>().HasQueryFilter(p => p.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.PatientId == p.Id)));
        mb.Entity<LabOrderSample>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<LabOrderTest>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<LabTestResult>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || OrderTests.Any(t => t.Id == e.OrderTestId)));
        mb.Entity<LabOrderCharge>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<LabPayment>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<LabCultureOrder>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<LabSectionJournalEntry>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<LabOrderAttachment>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<LabResultHistory>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || OrderTests.Any(t => t.Id == e.OrderTestId)));
        mb.Entity<LabPanicCall>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<LabPatientNotification>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || (e.OrderId != null ? Orders.Any(o => o.Id == e.OrderId) : Patients.Any(p => p.Id == e.PatientId))));
        mb.Entity<LabSampleStageEvent>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Samples.Any(s => s.Id == e.SampleId)));
        mb.Entity<LabSendOutItem>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || OrderTests.Any(t => t.Id == e.OrderTestId)));
        mb.Entity<LabSampleLogistics>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || AllowedDepartmentIds.Contains(e.OriginDepartmentId) || AllowedDepartmentIds.Contains(e.DestinationDepartmentId)));
        mb.Entity<LabSampleLogisticsItem>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Samples.Any(s => s.Id == e.SampleId)));
        mb.Entity<LabArchiveCell>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || e.SampleId == null || Samples.Any(s => s.Id == e.SampleId)));
        mb.Entity<LabIsolate>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Cultures.Any(c => c.Id == e.CultureOrderId)));
        mb.Entity<LabSusceptibilityResult>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Isolates.Any(i => i.Id == e.IsolateId)));
        mb.Entity<MisDiagnosticReport>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.DiagnosticReportId == e.Id)));
        mb.Entity<MisPatientInsurance>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Patients.Any(p => p.Id == e.PatientCardId)));
        mb.Entity<OrdPatientIdentifier>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Patients.Any(p => p.Id == e.PatientId)));
        mb.Entity<OrdPatientInsurance>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Patients.Any(p => p.Id == e.PatientCardId)));
        mb.Entity<OrdOrderIdentifier>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Orders.Any(o => o.Id == e.OrderId)));
        mb.Entity<EhePaperMedicalReferral>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || Patients.Any(p => p.Id == e.PatientCardId)));
        mb.Entity<LabInvoice>().HasQueryFilter(e => e.TenantId == CurrentTenantId
            && (AllowedDepartmentIds == null || (e.OrderId != null && Orders.Any(o => o.Id == e.OrderId))));
    }

    private static readonly HashSet<Type> UuidKeyedTypes = new() { typeof(TnTenant), typeof(TnDivision), typeof(IdUser), typeof(IdMembership), typeof(IdMembershipDivision), typeof(OrdPatientIdentifier), typeof(OrdOrderIdentifier), typeof(OrdRequester), typeof(OrdPatientInsurance), typeof(IdRole), typeof(IdRolePermission), typeof(IdMembershipRole), typeof(LabSeedMarker) };

    public static Guid ToUuid(string? value) => Guid.TryParse(value, out var g) ? g : Guid.Empty;

    private static void ApplyUuidColumns(ModelBuilder mb)
    {
        var converter = new ValueConverter<string, Guid>(v => ToUuid(v), v => v.ToString());
        var properties = new HashSet<IMutableProperty>();
        foreach (var entity in mb.Model.GetEntityTypes())
        {
            if (typeof(ITenantScoped).IsAssignableFrom(entity.ClrType)) properties.Add(entity.FindProperty(nameof(ITenantScoped.TenantId))!);
            if (UuidKeyedTypes.Contains(entity.ClrType)) properties.UnionWith(entity.FindPrimaryKey()!.Properties);
            foreach (var fk in entity.GetForeignKeys().Where(fk => UuidKeyedTypes.Contains(fk.PrincipalEntityType.ClrType)))
                properties.UnionWith(fk.Properties);
        }
        foreach (var property in properties)
        {
            property.SetValueConverter(converter);
            property.SetColumnType("uuid");
            property.SetMaxLength(null);
        }
        var strictConverter = new ValueConverter<string, Guid>(v => Guid.Parse(v), v => v.ToString());
        foreach (var property in new[] { mb.Entity<IdMembership>().Property(m => m.UserId).Metadata })
        {
            property.SetValueConverter(strictConverter);
            property.SetColumnType("uuid");
            property.SetMaxLength(null);
        }
    }

    private static void PrefixIndexesWithTenant(IMutableEntityType entity)
    {
        var tenant = entity.FindProperty(nameof(ITenantScoped.TenantId))!;
        foreach (var index in entity.GetIndexes().ToList())
        {
            if (index.Properties[0] == tenant) continue;
            if (((IConventionIndex)index).GetConfigurationSource() == ConfigurationSource.Convention) continue;
            if (index.Properties.Count == 1 && CrossTenantLookupIndexes.Contains((entity.ClrType, index.Properties[0].Name))) continue;
            if (entity.GetForeignKeys().Any(fk => fk.Properties.SequenceEqual(index.Properties))) continue;
            var properties = new List<IMutableProperty> { tenant };
            properties.AddRange(index.Properties);
            var isUnique = index.IsUnique;
            entity.RemoveIndex(index);
            entity.AddIndex(properties).IsUnique = isUnique;
        }
        if (!entity.GetIndexes().Any(i => i.Properties[0] == tenant)) entity.AddIndex(tenant);
    }

    public override int SaveChanges()
    {
        Services.MisDictionaryEvents.Collect(this);
        StampOrganization();
        StampTenant();
        EnsureReferencesInTenantAsync(false, CancellationToken.None).GetAwaiter().GetResult();
        StampAudit();
        return base.SaveChanges();
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        CollectRegNumberTriggers();
        if (PendingRegistrations.Count > 0 && !_registering) return await SaveWithRegistrationAsync(cancellationToken);
        Services.MisDictionaryEvents.Collect(this);
        StampOrganization();
        StampTenant();
        await EnsureReferencesInTenantAsync(true, cancellationToken);
        StampAudit();
        return await base.SaveChangesAsync(cancellationToken);
    }

    private void ApplyEhealthCatalog(ModelBuilder mb)
    {
        mb.Entity<CdnSpeciality>().HasOne(s => s.Parent).WithMany().HasForeignKey(s => s.ParentId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<CdnSpecialityEhealthEvomisMap>().HasOne(m => m.EvoSpeciality).WithMany().HasForeignKey(m => m.EvoSpecialityId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<CdnSpecialityEhealthEvomisMap>().HasOne(m => m.EhealthSpeciality).WithMany().HasForeignKey(m => m.EhealthSpecialityId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdEmployee>().HasOne(e => e.Employee).WithMany().HasForeignKey(e => e.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdEmployeeProfile>().HasOne(p => p.Employee).WithMany().HasForeignKey(p => p.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdSpeciality>().HasOne(s => s.Employee).WithMany().HasForeignKey(s => s.EntityId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<CdnEmployeeSpeciality>().HasOne(s => s.Employee).WithMany().HasForeignKey(s => s.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<CdnEmployeeSpeciality>().HasOne(s => s.Speciality).WithMany().HasForeignKey(s => s.SpecialityId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdEmployeeHealthCareService>().HasOne(s => s.Employee).WithMany().HasForeignKey(s => s.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdEmployeeHealthCareService>().HasOne(s => s.HealthCareService).WithMany().HasForeignKey(s => s.HealthCareServiceId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<EhdEmployee>().HasIndex(e => e.OrganizationId);
        mb.Entity<EhdEmployeeProfile>().HasIndex(p => p.OrganizationId);
        mb.Entity<EhdEmployeeProfile>().HasIndex(p => new { p.OrganizationId, p.EmployeeId, p.Code }).IsUnique();
        mb.Entity<EhdSpeciality>().HasIndex(e => e.OrganizationId);
        mb.Entity<EhdHealthCareService>().HasIndex(e => e.OrganizationId);
        mb.Entity<EhdEmployee>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdEmployeeProfile>().HasQueryFilter(p => p.OrganizationId == CurrentTenantId);
        mb.Entity<EhdSpeciality>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdHealthCareService>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdEmployeeHealthCareService>().HasQueryFilter(e => EhdEmployees.Any(x => x.Id == e.EmployeeId));
        mb.Entity<CdnEmployeeSpeciality>().HasQueryFilter(s => Employees.Any(e => e.Id == s.EmployeeId));
    }

    private void ApplyMisOrganizations(ModelBuilder mb)
    {
        mb.Entity<MisOrganizationAddress>(e =>
        {
            e.HasKey(a => a.OrganizationId);
            e.Property(a => a.OrganizationId).HasMaxLength(64);
            e.Property(a => a.BaseUrl).HasMaxLength(512).IsRequired();
        });
        mb.Entity<OrgOrganization>().HasOne(o => o.Parent).WithMany().HasForeignKey(o => o.ParentId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrgDepartment>().HasOne(d => d.Parent).WithMany().HasForeignKey(d => d.ParentId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrgDepartment>().HasOne(d => d.DepartmentType).WithMany().HasForeignKey(d => d.DepartmentTypeId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrgDepartment>().HasOne(d => d.Organization).WithMany().HasForeignKey(d => d.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdOrganization>().HasOne(o => o.Owner).WithMany().HasForeignKey(o => o.OwnerId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdOrganization>().HasOne(o => o.Accreditation).WithMany().HasForeignKey(o => o.AccreditationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdOrganization>().HasOne(o => o.Organization).WithMany().HasForeignKey(o => o.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdDivision>().HasOne(d => d.Department).WithMany().HasForeignKey(d => d.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdDivision>().HasOne(d => d.Organization).WithMany().HasForeignKey(d => d.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdPerson>().HasOne(p => p.Organization).WithMany().HasForeignKey(p => p.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdAddress>().HasOne(a => a.Organization).WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdPhone>().HasOne(p => p.Organization).WithMany().HasForeignKey(p => p.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdDocument>().HasOne(d => d.Organization).WithMany().HasForeignKey(d => d.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdAccreditation>().HasOne(a => a.Organization).WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdLicense>().HasOne(l => l.Organization).WithMany().HasForeignKey(l => l.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<EhdArchive>().HasOne(a => a.Organization).WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OrgEmployee>().HasIndex(e => e.OrganizationId);

        foreach (var entity in new[]
        {
            typeof(OrgDepartment), typeof(EhdOrganization), typeof(EhdDivision), typeof(EhdPerson),
            typeof(EhdAddress), typeof(EhdPhone), typeof(EhdDocument), typeof(EhdAccreditation), typeof(EhdLicense), typeof(EhdArchive)
        })
        {
            mb.Entity(entity).HasIndex(nameof(IOrganizationScoped.OrganizationId));
        }

        mb.Entity<OrgDepartment>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdOrganization>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdDivision>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdPerson>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdAddress>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdPhone>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdDocument>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdAccreditation>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdLicense>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
        mb.Entity<EhdArchive>().HasQueryFilter(e => e.OrganizationId == CurrentTenantId);
    }

    private void StampOrganization()
    {
        foreach (var entry in ChangeTracker.Entries<IOrganizationScoped>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            var organizationId = CurrentTenantId;
            if (string.IsNullOrEmpty(entry.Entity.OrganizationId)) entry.Entity.OrganizationId = organizationId;
            else if (!string.Equals(entry.Entity.OrganizationId, organizationId, StringComparison.OrdinalIgnoreCase))
                throw new TenantMismatchException(entry.Metadata.GetTableName());
        }
    }

    private static readonly MethodInfo CountInTenantMethod =
        typeof(LisDbContext).GetMethod(nameof(CountInTenantAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private async Task EnsureReferencesInTenantAsync(bool async, CancellationToken ct)
    {
        var tracked = new HashSet<(IEntityType Type, object Key)>();
        var references = new Dictionary<(IEntityType Type, IProperty Key), HashSet<object>>();
        foreach (var entry in ChangeTracker.Entries())
        {
            var primaryKey = entry.Metadata.FindPrimaryKey();
            if (primaryKey is { Properties.Count: 1 } && entry.Property(primaryKey.Properties[0].Name).CurrentValue is { } key)
                tracked.Add((entry.Metadata.GetRootType(), key));
            if (entry.Entity is not ITenantScoped || entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (var fk in entry.Metadata.GetForeignKeys())
            {
                if (fk.Properties.Count != 1 || fk.PrincipalKey.Properties.Count != 1 || !typeof(ITenantScoped).IsAssignableFrom(fk.PrincipalEntityType.ClrType)) continue;
                var property = entry.Property(fk.Properties[0].Name);
                if (property.CurrentValue is not { } value || (entry.State == EntityState.Modified && !property.IsModified)) continue;
                var target = (fk.PrincipalEntityType.GetRootType(), (IProperty)fk.PrincipalKey.Properties[0]);
                if (!references.TryGetValue(target, out var values)) references[target] = values = new HashSet<object>();
                values.Add(value);
            }
        }
        foreach (var ((type, keyProperty), values) in references)
        {
            var missing = values.Where(v => !tracked.Contains((type, v))).ToList();
            if (missing.Count == 0) continue;
            var count = await (Task<int>)CountInTenantMethod.MakeGenericMethod(type.ClrType, keyProperty.ClrType)
                .Invoke(this, new object[] { keyProperty.Name, missing, async, ct })!;
            if (count != missing.Count) throw new TenantMismatchException(type.GetTableName());
        }
    }

    private async Task<int> CountInTenantAsync<TEntity, TKey>(string keyName, List<object> keys, bool async, CancellationToken ct) where TEntity : class, ITenantScoped
    {
        var tenantId = CurrentTenantId;
        var typed = keys.Cast<TKey>().ToList();
        var query = Set<TEntity>().IgnoreQueryFilters().AsNoTracking().Where(e => e.TenantId == tenantId && typed.Contains(EF.Property<TKey>(e, keyName)));
        return async ? await query.CountAsync(ct) : query.Count();
    }

    private void StampTenant()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantScoped>())
        {
            if (entry.State != EntityState.Added && entry.State != EntityState.Modified) continue;
            var tenantId = CurrentTenantId;
            if (entry.State == EntityState.Added && string.IsNullOrEmpty(entry.Entity.TenantId)) entry.Entity.TenantId = tenantId;
            else if (entry.Entity.TenantId != tenantId) throw new TenantMismatchException(entry.Metadata.GetTableName());
            if (entry.Entity is OrgEmployee employee && string.IsNullOrEmpty(employee.OrganizationId))
                employee.OrganizationId = employee.TenantId;
            if (entry.Entity is LabOrder order && AllowedDepartmentIds is { } allowed && (order.DepartmentId == null || !allowed.Contains(order.DepartmentId)))
                throw new DepartmentNotAllowedException(order.DepartmentId);
        }
    }

    /// <summary>Поточний користувач для службових колонок (виставляється middleware через CurrentEmployee).</summary>
    public string? CurrentUserId { get; set; }

    /// <summary>created_by/modified_by — uuid як в evomis: поточний співробітник або нульовий GUID для системних дій.</summary>
    private string AuditUserId => Guid.TryParse(CurrentUserId, out _) ? CurrentUserId! : MedLinkEnums.EmptyGuid;

    private void StampAudit()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedOn == default) entry.Entity.CreatedOn = now;
                if (string.IsNullOrEmpty(entry.Entity.CreatedBy) || entry.Entity.CreatedBy == MedLinkEnums.EmptyGuid) entry.Entity.CreatedBy = AuditUserId;
                if (string.IsNullOrEmpty(entry.Entity.ModifiedBy) || entry.Entity.ModifiedBy == MedLinkEnums.EmptyGuid) entry.Entity.ModifiedBy = AuditUserId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.ModifiedOn = now;
                entry.Entity.ModifiedBy = AuditUserId;
            }
        }
        var author = Guid.Parse(AuditUserId);
        foreach (var entry in ChangeTracker.Entries<CoreEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedOn == default) entry.Entity.CreatedOn = now;
                if (entry.Entity.CreatedBy == Guid.Empty) entry.Entity.CreatedBy = author;
                if (entry.Entity.ModifiedBy == Guid.Empty) entry.Entity.ModifiedBy = author;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.ModifiedOn = now;
                entry.Entity.ModifiedBy = author;
            }
        }
    }

    public IEnumerable<string> GetIdentifiersRecursive(string entityName, string parentColumnName, IEnumerable<string> parentIds)
    {
        if (parentIds == null) throw new ArgumentNullException(nameof(parentIds), "Argument ids cannot be null");
        var entityType = Model.GetEntityTypes().FirstOrDefault(x => x.ClrType.Name == entityName)
                         ?? throw new ArgumentException($"Cannot find entity by name {entityName}");
        var property = entityType.FindProperty(parentColumnName) ?? throw new ArgumentException($"Cannot find property {parentColumnName} in entity {entityName}");
        var table = entityType.GetTableName()!;
        var parentColumn = property.GetColumnName();
        var emptyStringGuid = Guid.Empty.ToString();
        var filteredIds = parentIds.Where(x => !string.IsNullOrEmpty(x) && x != emptyStringGuid).Select(x => (object)x.ToLowerInvariant()).ToArray();
        if (filteredIds.Length == 0) return Array.Empty<string>();
        var placeHolders = string.Join(",", filteredIds.Select((_, i) => "{" + i + "}"));
        var scoped = typeof(ITenantScoped).IsAssignableFrom(entityType.ClrType);
        var tenant = "CAST({" + filteredIds.Length + "} AS uuid)";
        var arguments = scoped ? filteredIds.Append(CurrentTenantId).ToArray() : filteredIds;
        var queryText = $@"WITH RECURSIVE r AS (
   SELECT id, {parentColumn} FROM {table} WHERE {parentColumn} IN ({placeHolders}){(scoped ? $" AND tenant_id = {tenant}" : "")}
   UNION ALL
   SELECT tab.id, tab.{parentColumn} FROM {table} AS tab JOIN r ON tab.{parentColumn} = r.id AND tab.id <> r.id{(scoped ? $" AND tab.tenant_id = {tenant}" : "")}
)
SELECT r.id AS data FROM r";
        var query = Set<SimpleDataDto>().FromSqlInterpolated(FormattableStringFactory.Create(queryText, arguments));
        return query.ToArray().Select(x => x.Data).Distinct();
    }

    private static readonly Regex SnakeRegex = new("(?<=[a-z0-9])([A-Z])|(?<=[A-Z])([A-Z][a-z])", RegexOptions.Compiled);

    public static string ToSnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        var s = SnakeRegex.Replace(name, m => "_" + m.Value);
        return s.ToLowerInvariant().Replace("__", "_");
    }
}
