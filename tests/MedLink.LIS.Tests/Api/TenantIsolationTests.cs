using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

public class TenantIsolationTests : IClassFixture<LisApiFactory>
{
    private string TenantA => _f.TenantId;
    private const string Lab = "api/v1/lab/";

    private static readonly string[] Endpoints =
    {
        "GET health", "GET verify/{token}",
        // Тестовий вхід стенду (404 без Stand:LoginEnabled=true; навмисно бачить усі організації, лише для стенду) і публічна конфігурація входу.
        "GET api/stand/users", "POST api/stand/login", "GET api/auth/config", "GET api/auth/config.js",
        // Міст до МІС MedLink (вимкнено за замовчуванням: порожні списки, імпорт — 409).
        "GET api/v1/lab/medlink/status", "GET api/v1/lab/medlink/patients", "POST api/v1/lab/medlink/patients/{cardId}/import", "GET api/v1/lab/medlink/departments",
        // Реєстрація й преаналітика (FR-GAP-055 дублікати, FR-REF-005 згоди на передачу даних).
        "POST api/v1/lab/orders/duplicate-check", "GET api/v1/lab/orders/{id}/consents", "POST api/v1/lab/orders/{id}/consents", "POST api/v1/lab/orders/{id}/consents/{consentId}/revoke",
        // Робоче місце лаборанта й лікаря (потік bench): лічильник формули, словник результатів, інтерпретації, критичні значення, налаштування користувача.
        "GET api/v1/lab/counting-templates", "POST api/v1/lab/counting-templates", "PUT api/v1/lab/counting-templates/{id}", "DELETE api/v1/lab/counting-templates/{id}", "POST api/v1/lab/counting-templates/{code}/replay",
        "POST api/v1/lab/differential-counts", "GET api/v1/lab/orders/{orderId}/differential-counts", "GET api/v1/lab/result-dictionary", "GET api/v1/lab/result-dictionary/lookup", "POST api/v1/lab/result-dictionary",
        "PUT api/v1/lab/result-dictionary/{id}", "DELETE api/v1/lab/result-dictionary/{id}", "PUT api/v1/lab/result-dictionary/free-text/{testCode}", "POST api/v1/lab/results/bulk", "GET api/v1/lab/results/scan",
        "POST api/v1/lab/results/{orderTestId}/annul", "GET api/v1/lab/orders/{orderId}/test-groups", "PUT api/v1/lab/results/{orderTestId}/flag", "GET api/v1/lab/orders/{orderId}/interpretations", "PUT api/v1/lab/orders/{orderId}/interpretation",
        "PUT api/v1/lab/results/{orderTestId}/interpretation", "GET api/v1/lab/results/{orderTestId}/interpretation-suggestions", "GET api/v1/lab/interpretation-templates", "POST api/v1/lab/interpretation-templates", "PUT api/v1/lab/interpretation-templates/{id}",
        "DELETE api/v1/lab/interpretation-templates/{id}", "GET api/v1/lab/critical-values", "POST api/v1/lab/critical-values", "PUT api/v1/lab/critical-values/{id}", "DELETE api/v1/lab/critical-values/{id}",
        "POST api/v1/lab/critical-values/{id}/approve", "POST api/v1/lab/critical-values/import-defaults", "GET api/v1/lab/critical-escalation-steps", "PUT api/v1/lab/critical-escalation-steps", "GET api/v1/lab/critical-alerts/report",
        "GET api/v1/lab/me/preferences", "GET api/v1/lab/me/preferences/{key}", "PUT api/v1/lab/me/preferences/{key}", "DELETE api/v1/lab/me/preferences/{key}", "GET api/v1/lab/analytics/tat/norms",
        "PUT api/v1/lab/analytics/tat/norms", "GET api/v1/lab/analytics/abnormal",
        "GET api/Account/logout", "POST api/Account/try-authenticate", "POST api/Account/authenticate", "GET api/Account/info", "GET api/Account/users", "GET api/Account/users/ext/{id}", "GET api/Account/userProfiles",
        "GET api/v1/lab/worklist", "GET api/v1/lab/worklist/summary", "POST api/v1/lab/worklist/autoverify", "GET api/v1/lab/worklist/batches", "POST api/v1/lab/worklist/batches", "PUT api/v1/lab/worklist/batches/{id}", "DELETE api/v1/lab/worklist/batches/{id}", "GET api/v1/lab/worklist/batches/{id}/print",
        "PUT api/v1/lab/results/{orderTestId}", "GET api/v1/lab/results/{orderTestId}", "POST api/v1/lab/results/{orderTestId}/verify", "POST api/v1/lab/results/verify-batch", "POST api/v1/lab/results/{orderTestId}/reject", "POST api/v1/lab/results/{orderTestId}/rerun", "POST api/v1/lab/results/{orderTestId}/reopen", "DELETE api/v1/lab/results/{orderTestId}", "POST api/v1/lab/results/{orderTestId}/assign-analyzer", "POST api/v1/lab/results/{orderTestId}/transition", "GET api/v1/lab/results/{orderTestId}/history", "GET api/v1/lab/results/correction-reasons", "GET api/v1/lab/results/{orderTestId}/calculation", "GET api/v1/lab/results/{orderTestId}/attempts", "POST api/v1/lab/results/{orderTestId}/accept-attempt", "POST api/v1/lab/orders/{orderId}/recalculate",
        "GET api/v1/lab/results/unmatched", "POST api/v1/lab/results/unmatched/{id}/link", "DELETE api/v1/lab/results/unmatched/{id}",
        "GET api/v1/lab/panic-calls", "POST api/v1/lab/panic-calls", "PUT api/v1/lab/panic-calls/{id}", "DELETE api/v1/lab/panic-calls/{id}", "GET api/v1/lab/panic/pending",
        "GET api/v1/lab/qc/materials", "GET api/v1/lab/qc/materials/{id}", "POST api/v1/lab/qc/materials", "PUT api/v1/lab/qc/materials/{id}", "DELETE api/v1/lab/qc/materials/{id}", "DELETE api/v1/lab/qc/materials/{id}/targets/{targetId}", "GET api/v1/lab/qc/levey-jennings",
        "GET api/v1/lab/qc/results", "POST api/v1/lab/qc/results", "PUT api/v1/lab/qc/results/{id}", "DELETE api/v1/lab/qc/results/{id}", "GET api/v1/lab/qc/lockouts", "POST api/v1/lab/qc/lockouts", "POST api/v1/lab/qc/lockouts/{id}/resolve", "GET api/v1/lab/qc/lockouts/{id}/protocol", "DELETE api/v1/lab/qc/lockouts/{id}", "GET api/v1/lab/qc/report",
        "GET api/v1/lab/calibrations", "GET api/v1/lab/calibrations/summary", "GET api/v1/lab/calibrations/check", "GET api/v1/lab/calibrations/{id}", "POST api/v1/lab/calibrations", "PUT api/v1/lab/calibrations/{id}", "DELETE api/v1/lab/calibrations/{id}",
        "GET api/v1/lab/critical-alerts", "POST api/v1/lab/critical-alerts/run",
        // Критичні результати: внутрішні сповіщення ЛІС, підтвердження прочитання (у ЛІС і за підписаним посиланням), месенджери співробітника.
        "GET api/v1/lab/critical-alerts/mine", "POST api/v1/lab/critical-alerts/{id}/ack", "GET api/v1/lab/critical-alerts/my-messengers", "DELETE api/v1/lab/critical-alerts/my-messengers/{channel}",
        "GET api/v1/lab/critical-ack/{id}", "POST api/v1/lab/critical-ack/{id}",
        // Сповіщення: шаблони в БД, вебхуки ботів (підпис, а не вхід), вхід пацієнта за кодом, месенджери пацієнта.
        "GET api/v1/lab/notifications/templates", "PUT api/v1/lab/notifications/templates/{code}/{kind}", "DELETE api/v1/lab/notifications/templates/{code}/{kind}",
        "POST api/v1/lab/notify/telegram/webhook", "POST api/v1/lab/notify/viber/webhook", "GET api/v1/lab/portal-auth/options", "POST api/v1/lab/portal-auth/code", "POST api/v1/lab/portal-auth/verify",
        "GET api/v1/lab/portal/{patientId}/messengers", "DELETE api/v1/lab/portal/{patientId}/messengers/{channel}",
        "GET api/v1/lab/patients/duplicates", "GET api/v1/lab/patients/{id}/duplicates", "GET api/v1/lab/patients/{id}/consents", "PUT api/v1/lab/patients/{id}/consents",
        "GET api/v1/lab/sops", "POST api/v1/lab/sops", "POST api/v1/lab/sops/{id}/activate", "GET api/v1/lab/sops/for-screen/{screen}", "POST api/v1/lab/sops/{id}/acknowledge", "GET api/v1/lab/sops/{id}/acknowledgements",
        "GET api/v1/lab/competencies", "POST api/v1/lab/competencies", "POST api/v1/lab/competencies/{id}/revoke", "GET api/v1/lab/competencies/check", "GET api/v1/lab/competencies/verify-check/{orderTestId}",
        "GET api/v1/lab/patients/{id}/merge-preview", "POST api/v1/lab/patients/{id}/merge", "GET api/v1/lab/patients/merges",
        "GET api/v1/lab/biobank/racks", "GET api/v1/lab/biobank/racks/{id}", "POST api/v1/lab/biobank/racks", "PUT api/v1/lab/biobank/racks/{id}", "DELETE api/v1/lab/biobank/racks/{id}", "GET api/v1/lab/biobank/racks/{id}/cells", "POST api/v1/lab/biobank/cells/place", "POST api/v1/lab/biobank/cells/{id}/remove", "POST api/v1/lab/biobank/cells/{id}/retrieve", "GET api/v1/lab/biobank/cells/{id}/disposal-act", "PUT api/v1/lab/biobank/cells/{id}", "DELETE api/v1/lab/biobank/cells/{id}", "GET api/v1/lab/biobank/search", "GET api/v1/lab/biobank/expired",
        "GET api/v1/lab/reagents/lots", "GET api/v1/lab/reagents/lots/{id}", "POST api/v1/lab/reagents/lots", "PUT api/v1/lab/reagents/lots/{id}", "DELETE api/v1/lab/reagents/lots/{id}", "POST api/v1/lab/reagents/lots/{id}/consume", "GET api/v1/lab/reagents/consumption", "GET api/v1/lab/reagents/by-result/{orderTestId}", "GET api/v1/lab/reagents/alerts",
        "GET api/v1/lab/microbiology/cultures", "GET api/v1/lab/microbiology/cultures/{id}", "POST api/v1/lab/microbiology/cultures", "PUT api/v1/lab/microbiology/cultures/{id}", "DELETE api/v1/lab/microbiology/cultures/{id}", "POST api/v1/lab/microbiology/cultures/{id}/transition", "POST api/v1/lab/microbiology/cultures/{id}/isolates",
        "PUT api/v1/lab/microbiology/isolates/{id}", "DELETE api/v1/lab/microbiology/isolates/{id}", "POST api/v1/lab/microbiology/isolates/{id}/susceptibility", "DELETE api/v1/lab/microbiology/susceptibility/{id}", "GET api/v1/lab/microbiology/cultures/{id}/report",
        "GET api/v1/lab/analytics/tat", "GET api/v1/lab/analytics/volume", "GET api/v1/lab/analytics/export.xlsx", "GET api/v1/lab/analytics/export.csv", "GET api/v1/lab/analytics/export.pdf", "GET api/v1/lab/audit", "POST api/v1/lab/maintenance/retention/run",
        "GET api/v1/lab/settings/lab", "PUT api/v1/lab/settings/lab", "GET api/v1/lab/settings/lab/profiles", "POST api/v1/lab/settings/lab/profiles/{code}/apply", "GET api/v1/lab/settings/users", "GET api/v1/lab/settings/users/{id}", "POST api/v1/lab/settings/users", "PUT api/v1/lab/settings/users/{id}", "DELETE api/v1/lab/settings/users/{id}", "GET api/v1/lab/settings/numerators", "PUT api/v1/lab/settings/numerators/{code}", "GET api/v1/lab/settings/counters",
        "GET api/v1/lab/portal/{patientId}/orders", "GET api/v1/lab/portal/{patientId}/orders/{id}", "GET api/v1/lab/portal/{patientId}/orders/{id}/report.pdf", "GET api/v1/lab/portal/{patientId}/trend/{testCode}", "GET api/v1/lab/portal/{patientId}/trend/{testCode}/view", "GET api/v1/lab/portal/{patientId}/history", "GET api/v1/lab/portal/{patientId}/notifications",
        "POST api/v1/lab/import/results",
        "GET api/v1/lab/analyzers", "GET api/v1/lab/analyzers/{id}", "POST api/v1/lab/analyzers", "PUT api/v1/lab/analyzers/{id}", "DELETE api/v1/lab/analyzers/{id}", "GET api/v1/lab/analyzers/{id}/messages", "DELETE api/v1/lab/analyzers/{id}/messages/{messageId}", "POST api/v1/lab/analyzers/{id}/simulate", "GET api/v1/lab/analyzers/{id}/order-preview/{barcode}",
        "GET api/v1/lab/connectors", "GET api/v1/lab/gateway/status", "GET api/v1/lab/connectors/{id}", "POST api/v1/lab/connectors", "PUT api/v1/lab/connectors/{id}", "DELETE api/v1/lab/connectors/{id}", "POST api/v1/lab/connectors/{id}/disable", "POST api/v1/lab/connectors/{id}/enable", "POST api/v1/lab/connectors/{id}/mark-offline", "POST api/v1/lab/connectors/{id}/rotate-key", "POST api/v1/lab/connectors/{id}/commands", "GET api/v1/lab/connectors/{id}/download", "GET api/v1/lab/connectors/{id}/logs",
        "POST api/v1/lab/connector/register", "GET api/v1/lab/connector/config", "POST api/v1/lab/connector/heartbeat", "GET api/v1/lab/connector/orders/by-barcode/{barcode}", "GET api/v1/lab/connector/orders/pending", "POST api/v1/lab/connector/orders/dispatched", "GET api/v1/lab/connector/qc/materials", "GET api/v1/lab/connector/update/latest", "GET api/v1/lab/connector/update/package/{version}/{fileName}", "POST api/v1/lab/connector/results", "POST api/v1/lab/connector/messages", "POST api/v1/lab/connector/logs",
        "GET api/v1/lab/clients", "GET api/v1/lab/clients/{id}/orders", "POST api/v1/lab/clients/{id}/registry", "POST api/v1/lab/payers/{id}/invoices/period", "GET api/v1/lab/payers/{id}/invoices",
        "GET api/v1/lab/performers", "GET api/v1/lab/performers/{id}", "POST api/v1/lab/performers", "PUT api/v1/lab/performers/{id}", "DELETE api/v1/lab/performers/{id}", "PUT api/v1/lab/performers/{id}/tests", "PUT api/v1/lab/order-tests/{orderTestId}/performer",
        "GET api/v1/lab/send-out/queue", "GET api/v1/lab/send-out", "GET api/v1/lab/send-out/{id}", "POST api/v1/lab/send-out", "POST api/v1/lab/send-out/{id}/dispatch", "POST api/v1/lab/send-out/{id}/accept", "POST api/v1/lab/send-out/{id}/cancel", "POST api/v1/lab/send-out/items/{itemId}/result", "POST api/v1/lab/send-out/items/{itemId}/reject", "POST api/v1/lab/send-out/items/{itemId}/recall", "POST api/v1/lab/send-out/{id}/import",
        "GET api/v1/lab/orders/{orderId}/attachments", "POST api/v1/lab/orders/{orderId}/attachments", "GET api/v1/lab/attachments/{id}/content", "GET api/v1/lab/ehealth/exchange-log", "GET api/v1/lab/referrals/ehealth/lookup", "GET api/v1/lab/referrals/journal",
        "GET api/v1/lab/payers", "POST api/v1/lab/payers", "PUT api/v1/lab/payers/{id}", "GET api/v1/lab/price-lists", "POST api/v1/lab/price-lists", "PUT api/v1/lab/price-lists/{id}", "GET api/v1/lab/patients/{patientId}/insurances", "POST api/v1/lab/patients/{patientId}/insurances", "PUT api/v1/lab/patients/{patientId}/insurances/{id}", "POST api/v1/lab/billing/quote",
        "GET api/v1/lab/orders/{id}/billing", "PUT api/v1/lab/orders/{id}/payer", "PUT api/v1/lab/orders/{id}/charges/{chargeId}/patient-choice", "POST api/v1/lab/orders/{id}/payments", "POST api/v1/lab/orders/{id}/invoice", "GET api/v1/lab/orders/{id}/receipt", "POST api/v1/lab/invoices/{id}/cancel", "POST api/v1/lab/invoices/{id}/paid", "GET api/v1/lab/invoices/{id}/print",
        "GET api/v1/lab/context/me", "GET api/v1/lab/context/employees", "GET api/v1/lab/context/tenant", "GET api/v1/lab/context/referral-defaults",
        "GET api/v1/lab/interventions", "POST api/v1/lab/interventions/sync", "GET api/v1/lab/intervention-map", "GET api/v1/lab/intervention-map/suggest", "GET api/v1/lab/intervention-map/coverage", "GET api/v1/lab/intervention-map/{id}", "POST api/v1/lab/intervention-map", "PUT api/v1/lab/intervention-map/{id}", "DELETE api/v1/lab/intervention-map/{id}",
        "GET api/v1/lab/analyzers/{id}/services", "PUT api/v1/lab/analyzers/{id}/services", "POST api/v1/lab/analyzers/{id}/services/prefill", "GET api/v1/lab/analyzer-services/matrix", "GET api/v1/lab/analyzer-services/export", "POST api/v1/lab/analyzer-services/import", "GET api/v1/lab/analyzer-services/{key}", "PUT api/v1/lab/analyzer-services/{key}", "GET api/v1/lab/mis/catalog", "GET api/v1/lab/mis/catalog/packages",
        "POST api/v1/lab/mis/referrals", "GET api/v1/lab/mis/referrals", "GET api/v1/lab/mis/referrals/{id}", "POST api/v1/lab/mis/referrals/{id}/cancel", "PUT api/v1/lab/mis/referrals/{id}/items/{itemId}/indicators",
        // Потік mis: задачі співставлення, покриття CSV, вікно «Показники послуги», розклади призначень, критичні відділення, прилади без зв'язку.
        "GET api/v1/lab/intervention-map/coverage/export", "GET api/v1/lab/intervention-map/proposals", "POST api/v1/lab/intervention-map/proposals/{id}/accept", "POST api/v1/lab/intervention-map/proposals/{id}/reject",
        "POST api/v1/lab/mis/catalog/selection-preview", "PUT api/v1/lab/mis/referrals/{id}/items/{itemId}/service", "GET api/v1/lab/mis/schedules", "GET api/v1/lab/mis/schedules/{id}", "POST api/v1/lab/mis/schedules/{id}/cancel",
        "GET api/v1/lab/mis/department-criticals", "GET api/v1/lab/routing/offline", "POST api/v1/lab/routing/offline/run",
        // Права доступу (FR-TND-014) і диспетчерський пост (FR-TND-015).
        "GET api/v1/lab/access/me", "GET api/v1/lab/access/employees", "PUT api/v1/lab/access/employees/{employeeId}", "GET api/v1/lab/access/rules", "PUT api/v1/lab/access/rules",
        "GET api/v1/lab/dispatch/board", "GET api/v1/lab/dispatch/config", "PUT api/v1/lab/dispatch/config",
        // Якість (пакет 3.1): журнал невідповідностей і CAPA, видача кодованого результату, журнал доступу до результатів.
        "GET api/v1/lab/nonconformities", "POST api/v1/lab/nonconformities", "GET api/v1/lab/nonconformities/summary", "GET api/v1/lab/nonconformities/{id}", "PUT api/v1/lab/nonconformities/{id}",
        "POST api/v1/lab/nonconformities/{id}/transition", "GET api/v1/lab/nonconformities/badge", "GET api/v1/lab/nonconformities/my-actions", "GET api/v1/lab/nonconformities/review-report",
        "GET api/v1/lab/nonconformities/settings", "PUT api/v1/lab/nonconformities/settings", "POST api/v1/lab/nonconformities/reminders/run", "POST api/v1/lab/nonconformities/{id}/actions",
        "PUT api/v1/lab/nonconformities/{id}/actions/{actionId}", "POST api/v1/lab/nonconformities/{id}/actions/{actionId}/evidence", "GET api/v1/lab/nonconformities/{id}/actions/{actionId}/evidence",
        "POST api/v1/lab/confidential/issue", "POST api/v1/lab/orders/{id}/anonymous-pin/reset", "GET api/v1/lab/result-access-log",
        // ВКЯ розширений (пакет 3.2): правила Вестгарда, TEa, Sigma, невизначеність, EWMA, R-карти, ретроспектива, ризики, зіставність, верифікація методик, ЗОЯ.
        "GET api/v1/lab/qc/range-chart", "GET api/v1/lab/qc/retrospective", "GET api/v1/lab/qc/risks", "POST api/v1/lab/qc/risks", "PUT api/v1/lab/qc/risks/{id}", "DELETE api/v1/lab/qc/risks/{id}",
        "GET api/v1/lab/qc/tea", "POST api/v1/lab/qc/tea", "POST api/v1/lab/qc/tea/import-reference", "GET api/v1/lab/qc/tea/effective", "GET api/v1/lab/qc/sigma", "POST api/v1/lab/qc/materials/{id}/apply-rules",
        "POST api/v1/lab/qc/sigma/capa", "GET api/v1/lab/qc/calibrator-uncertainty", "POST api/v1/lab/qc/calibrator-uncertainty", "DELETE api/v1/lab/qc/calibrator-uncertainty/{id}", "GET api/v1/lab/qc/uncertainty", "POST api/v1/lab/qc/uncertainty/reports",
        "GET api/v1/lab/qc/uncertainty/reports/{id}", "GET api/v1/lab/qc/ewma", "GET api/v1/lab/qc/z-chart", "GET api/v1/lab/qc/cumulative", "POST api/v1/lab/qc/materials/{id}/lot-change", "GET api/v1/lab/qc/materials/{id}/lot-stats",
        "POST api/v1/lab/qc/materials/{id}/accept-targets", "GET api/v1/lab/qc/events", "POST api/v1/lab/qc/events", "DELETE api/v1/lab/qc/events/{id}", "GET api/v1/lab/qc/signatures", "POST api/v1/lab/qc/signatures",
        "GET api/v1/lab/qc/comparability", "GET api/v1/lab/qc/comparability/{id}", "POST api/v1/lab/qc/comparability", "POST api/v1/lab/qc/comparability/{id}/values", "POST api/v1/lab/qc/comparability/{id}/pull", "POST api/v1/lab/qc/comparability/{id}/conclude",
        "GET api/v1/lab/qc/method-validations", "GET api/v1/lab/qc/method-validations/status", "GET api/v1/lab/qc/method-validations/{id}", "POST api/v1/lab/qc/method-validations", "PUT api/v1/lab/qc/method-validations/{id}", "POST api/v1/lab/qc/method-validations/{id}/complete",
        "GET api/v1/lab/eqa/programs", "GET api/v1/lab/eqa/programs/{id}", "POST api/v1/lab/eqa/programs", "PUT api/v1/lab/eqa/programs/{id}", "POST api/v1/lab/eqa/programs/{id}/analytes", "DELETE api/v1/lab/eqa/analytes/{id}",
        "GET api/v1/lab/eqa/analytes/{id}/history", "PUT api/v1/lab/eqa/programs/{id}/certificate", "GET api/v1/lab/eqa/programs/{id}/certificate", "GET api/v1/lab/eqa/rounds", "GET api/v1/lab/eqa/reminders", "GET api/v1/lab/eqa/rounds/{id}",
        "POST api/v1/lab/eqa/rounds", "POST api/v1/lab/eqa/rounds/{id}/samples", "PUT api/v1/lab/eqa/results/{id}", "POST api/v1/lab/eqa/rounds/{id}/submit", "POST api/v1/lab/eqa/rounds/{id}/evaluation", "POST api/v1/lab/eqa/rounds/{id}/evaluation/import",
        "POST api/v1/lab/eqa/rounds/{id}/close", "GET api/v1/lab/eqa/alternatives", "POST api/v1/lab/eqa/alternatives", "PUT api/v1/lab/eqa/alternatives/{id}", "DELETE api/v1/lab/eqa/alternatives/{id}", "GET api/v1/lab/eqa/annual-report",
        // Обладнання й склад (пакет 3.3): паспорт, журнал, ТО, простої, look-back, вкладення результатів; склад; мікробіологія (WHONET, правила); ПЛР/ІФА; генетика.
        "GET api/v1/lab/equipment", "GET api/v1/lab/equipment/{analyzerId}", "PUT api/v1/lab/equipment/{analyzerId}/passport", "POST api/v1/lab/equipment/{analyzerId}/documents", "GET api/v1/lab/equipment/documents/{id}", "DELETE api/v1/lab/equipment/documents/{id}",
        "POST api/v1/lab/equipment/{analyzerId}/status", "GET api/v1/lab/equipment/{analyzerId}/return-check", "GET api/v1/lab/equipment/{analyzerId}/qc-markers", "GET api/v1/lab/equipment/downtime-report", "GET api/v1/lab/equipment/events", "GET api/v1/lab/equipment/events/{id}",
        "POST api/v1/lab/equipment/events", "PUT api/v1/lab/equipment/events/{id}", "POST api/v1/lab/equipment/events/{id}/sign", "DELETE api/v1/lab/equipment/events/{id}", "GET api/v1/lab/equipment/events/{id}/lookback", "POST api/v1/lab/equipment/lookback/{itemId}/review",
        "GET api/v1/lab/equipment/maintenance-plans", "POST api/v1/lab/equipment/maintenance-plans", "PUT api/v1/lab/equipment/maintenance-plans/{id}", "DELETE api/v1/lab/equipment/maintenance-plans/{id}", "GET api/v1/lab/equipment/maintenance-status", "POST api/v1/lab/equipment/maintenance-plans/{id}/complete",
        "GET api/v1/lab/results/{orderTestId}/attachments", "GET api/v1/lab/results/{orderTestId}/traceability", "POST api/v1/lab/connector/device-status", "POST api/v1/lab/connector/result-attachments",
        "GET api/v1/lab/stock/items", "POST api/v1/lab/stock/items", "PUT api/v1/lab/stock/items/{id}", "PUT api/v1/lab/stock/items/{id}/levels", "GET api/v1/lab/stock/balances", "GET api/v1/lab/stock/movements",
        "POST api/v1/lab/stock/receipts", "POST api/v1/lab/stock/transfers", "POST api/v1/lab/stock/write-offs", "POST api/v1/lab/stock/auto-consume", "GET api/v1/lab/stock/inventories", "POST api/v1/lab/stock/inventories",
        "GET api/v1/lab/stock/inventories/{id}", "PUT api/v1/lab/stock/inventories/{id}/counts", "POST api/v1/lab/stock/inventories/{id}/post", "GET api/v1/lab/stock/alerts", "GET api/v1/lab/stock/purchase-requests", "GET api/v1/lab/stock/purchase-requests/{id}",
        "PUT api/v1/lab/stock/purchase-requests/{id}/lines", "POST api/v1/lab/stock/purchase-requests/{id}/send", "GET api/v1/lab/stock/purchase-requests/{id}/export", "GET api/v1/lab/stock/cost-norms", "PUT api/v1/lab/stock/cost-norms/{testCode}", "GET api/v1/lab/stock/cost-report",
        "PUT api/v1/lab/microbiology/cultures/{id}/infection", "GET api/v1/lab/microbiology/infection-loci", "POST api/v1/lab/microbiology/infection-loci", "PUT api/v1/lab/microbiology/infection-loci/{id}", "GET api/v1/lab/microbiology/expert-rules", "POST api/v1/lab/microbiology/expert-rules",
        "PUT api/v1/lab/microbiology/expert-rules/{id}", "DELETE api/v1/lab/microbiology/expert-rules/{id}", "POST api/v1/lab/microbiology/expert-rules/load-eucast-starter", "POST api/v1/lab/microbiology/isolates/{id}/apply-rules", "POST api/v1/lab/microbiology/susceptibility/{id}/cancel-rule", "GET api/v1/lab/microbiology/code-maps",
        "POST api/v1/lab/microbiology/code-maps", "DELETE api/v1/lab/microbiology/code-maps/{id}", "GET api/v1/lab/microbiology/whonet/preview", "GET api/v1/lab/microbiology/whonet/export", "GET api/v1/lab/microbiology/instrument-profiles", "POST api/v1/lab/microbiology/instrument-profiles",
        "PUT api/v1/lab/microbiology/instrument-profiles/{id}", "POST api/v1/lab/microbiology/instrument-import", "GET api/v1/lab/microbiology/statistics",
        "GET api/v1/lab/analytics/kpi", "GET api/v1/lab/stock/consumption-variance", "GET api/v1/lab/microbiology/antibiogram", "GET api/v1/lab/microbiology/antibiogram/isolates", "GET api/v1/lab/microbiology/antibiogram/report",
        "GET api/v1/lab/microbiology/epi-signals", "GET api/v1/lab/microbiology/epi-signals/{id}/isolates", "POST api/v1/lab/microbiology/epi-signals/{id}/status", "POST api/v1/lab/microbiology/epi-signals/scan",
        "GET api/v1/lab/microbiology/epi-rules", "PUT api/v1/lab/microbiology/epi-rules",
        "GET api/v1/lab/plate-assays/protocols", "POST api/v1/lab/plate-assays/protocols", "PUT api/v1/lab/plate-assays/protocols/{id}", "GET api/v1/lab/plate-assays/runs", "GET api/v1/lab/plate-assays/runs/{id}", "POST api/v1/lab/plate-assays/runs",
        "POST api/v1/lab/plate-assays/runs/{id}/apply", "GET api/v1/lab/genetics-virology/catalog", "POST api/v1/lab/genetics-virology/provision", "POST api/v1/lab/genetics-virology/interpret", "POST api/v1/lab/genetics-virology/consent-check",
        // МІС-розширення (пакет 3.6): пошта направлень (РМК), зіставлення лікарів і організацій ЄСОЗ, створення персони.
        "GET api/v1/lab/mail/cards", "GET api/v1/lab/mail/cards/{id}", "PUT api/v1/lab/mail/cards/{id}", "GET api/v1/lab/mail/cards/{id}/attachments/{attachmentId}", "POST api/v1/lab/mail/poll",
        "POST api/v1/lab/mail/cards/{id}/create-order", "POST api/v1/lab/mail/cards/{id}/reply",
        "GET api/v1/lab/ehealth/party-map", "GET api/v1/lab/ehealth/party-map/resolve", "PUT api/v1/lab/ehealth/party-map", "DELETE api/v1/lab/ehealth/party-map/{id}", "POST api/v1/lab/ehealth/persons/ensure",
        // Фінанси-хвиля (пакет 3.7): довідник знижок, знижка замовлення, кредитний ліміт платника, акти референс-лабораторій і взаєморозрахунки з партнерами.
        "GET api/v1/lab/discounts", "POST api/v1/lab/discounts", "PUT api/v1/lab/discounts/{id}", "DELETE api/v1/lab/discounts/{id}", "POST api/v1/lab/orders/{id}/discount", "DELETE api/v1/lab/orders/{id}/discount",
        "GET api/v1/lab/payers/{id}/credit", "GET api/v1/lab/performer-acts/{id}", "GET api/v1/lab/performer-acts/{id}/html", "GET api/v1/lab/partner-settlements",
        // Платформа (пакет 3.10): метрики Prometheus (404 без токена), обслуговування БД, версії й оновлення, ліцензування, звернення до підтримки, боти підтримки,
        // моніторинг, звірка парку приладів, міграція з TerraLab; публічний вебхук месенджерів (підпис, а не вхід).
        "GET metrics", "GET api/v1/lab/system/db/overview", "GET api/v1/lab/system/db/backups", "POST api/v1/lab/system/db/backups", "GET api/v1/lab/system/db/backups/{id}/download", "POST api/v1/lab/system/db/backups/{id}/verify",
        "DELETE api/v1/lab/system/db/backups/{id}", "POST api/v1/lab/system/db/integrity", "GET api/v1/lab/system/db/table-sizes", "POST api/v1/lab/system/db/vacuum", "POST api/v1/lab/system/db/archive",
        "GET api/v1/lab/system/version", "POST api/v1/lab/system/updates/check", "POST api/v1/lab/system/updates/install", "POST api/v1/lab/system/updates/cancel", "GET api/v1/lab/system/updates", "GET api/v1/lab/system/licensing",
        "GET api/v1/lab/support/info", "GET api/v1/lab/support/requests", "GET api/v1/lab/support/requests/{id}", "POST api/v1/lab/support/requests", "PUT api/v1/lab/support/requests/{id}/status",
        "GET api/v1/lab/support/bots", "POST api/v1/lab/support/bots/{channel}/webhook", "GET api/v1/lab/support/requests/{id}/messages", "POST api/v1/lab/support/requests/{id}/reply", "POST api/support-bots/{channel}/{tenantId}",
        "GET api/v1/lab/monitoring/status", "GET api/v1/lab/monitoring/alerts", "POST api/v1/lab/monitoring/alerts/{id}/ack", "POST api/v1/lab/monitoring/check",
        "GET api/v1/lab/fleet/template", "GET api/v1/lab/fleet/profiles", "GET api/v1/lab/fleet/checks", "GET api/v1/lab/fleet/checks/{id}", "GET api/v1/lab/fleet/checks/{id}/report.csv", "POST api/v1/lab/fleet/checks", "GET api/v1/lab/fleet/passport",
        "GET api/v1/lab/migration/terralab/catalog", "GET api/v1/lab/migration/terralab/reports", "GET api/v1/lab/migration/terralab/reports/{id}", "POST api/v1/lab/migration/terralab/runs",
        // Маршрути й ресурси (пакет 3.8): ресурсна модель послуги, технологічні карти, контроль маршрутів, аналіз зайнятості ресурсів.
        "GET api/v1/lab/service-resources", "GET api/v1/lab/service-resources/rates", "PUT api/v1/lab/service-resources/rates", "DELETE api/v1/lab/service-resources/rates/{id}",
        "GET api/v1/lab/service-resources/{testCode}", "PUT api/v1/lab/service-resources/{testCode}", "GET api/v1/lab/service-resources/{testCode}/competency-check", "GET api/v1/lab/route-maps",
        "GET api/v1/lab/route-maps/options", "GET api/v1/lab/route-maps/{id}", "POST api/v1/lab/route-maps", "PUT api/v1/lab/route-maps/{id}",
        "DELETE api/v1/lab/route-maps/{id}", "GET api/v1/lab/route-exec/samples/{barcode}", "POST api/v1/lab/route-exec/samples/{barcode}/reactions", "GET api/v1/lab/route-control/monitor",
        "POST api/v1/lab/route-control/run", "GET api/v1/lab/route-deviations", "PUT api/v1/lab/route-deviations/{id}/reason", "POST api/v1/lab/route-deviations/{id}/resolve",
        "POST api/v1/lab/route-deviations/{id}/escalate", "GET api/v1/lab/route-analytics/bottlenecks", "GET api/v1/lab/route-analytics/compare", "GET api/v1/lab/route-analytics/what-if",
        "GET api/v1/lab/route-analytics/events.csv", "GET api/v1/lab/utilization/equipment", "GET api/v1/lab/utilization/staff", "GET api/v1/lab/utilization/collection-points",
        "GET api/v1/lab/utilization/forecast/reagents", "GET api/v1/lab/utilization/recommendations", "GET api/v1/lab/utilization/heatmap",
        // CITO КДЛ наживо (строк видачі, залишок часу).
        "GET api/v1/lab/cito/sla", "GET api/v1/lab/cito/sla-rules", "PUT api/v1/lab/cito/sla-rules", "GET api/v1/lab/cito/sla-breaches",
        // Преаналітика-хвиля (пакет 3.5): пункти забору, PWA кур'єра, простій ЛІС, робочі штативи, офлайн-синхронізація, політика зберігання зразків; PWA-ресурси з кореня.
        "GET pwa-sw.js", "GET pwa.webmanifest",
        "GET api/v1/lab/collection-points", "GET api/v1/lab/collection-points/{id}", "PUT api/v1/lab/collection-points/{id}", "POST api/v1/lab/courier/scans", "GET api/v1/lab/courier/scans",
        "GET api/v1/lab/downtime", "GET api/v1/lab/downtime/forms/{kind}", "GET api/v1/lab/downtime/reserve-ranges", "POST api/v1/lab/downtime/reserve-ranges", "POST api/v1/lab/downtime/reserve-ranges/{id}/close", "GET api/v1/lab/downtime/reserve-ranges/{id}/labels",
        "GET api/v1/lab/downtime/incidents", "POST api/v1/lab/downtime/incidents", "PUT api/v1/lab/downtime/incidents/{id}", "GET api/v1/lab/downtime/incidents/{id}/reconciliation", "POST api/v1/lab/downtime/incidents/{id}/reconcile",
        "GET api/v1/lab/work-racks", "GET api/v1/lab/work-racks/lookup", "GET api/v1/lab/work-racks/{id}", "GET api/v1/lab/work-racks/{id}/map", "POST api/v1/lab/work-racks", "PUT api/v1/lab/work-racks/{id}", "POST api/v1/lab/work-racks/{id}/place", "POST api/v1/lab/work-racks/{id}/release",
        "POST api/v1/lab/downtime/offline-sync", "GET api/v1/lab/downtime/offline-sync", "GET api/v1/lab/downtime/offline-sync/summary", "GET api/v1/lab/downtime/offline-sync/{id}", "POST api/v1/lab/downtime/offline-sync/{id}/resolve",
        "GET api/v1/lab/biobank/retention-policies", "POST api/v1/lab/biobank/retention-policies", "PUT api/v1/lab/biobank/retention-policies/{id}", "DELETE api/v1/lab/biobank/retention-policies/{id}", "GET api/v1/lab/biobank/disposal-due",
        "POST api/v1/lab/biobank/disposal-acts", "GET api/v1/lab/biobank/disposal-acts", "GET api/v1/lab/biobank/disposal-acts/{id}", "GET api/v1/lab/biobank/disposal-acts/{id}/html",
        "GET api/v1/lab/distribution/inbox", "GET api/v1/lab/distribution/{orderId}", "PUT api/v1/lab/distribution/{orderId}", "POST api/v1/lab/distribution/{orderId}/auto", "POST api/v1/lab/distribution/{orderId}/confirm",
        "GET api/v1/lab/order-tests/{id}/analyzer-candidates", "POST api/v1/lab/orders/{id}/reroute", "POST api/v1/lab/routing/preview", "GET api/v1/lab/routing/log", "GET api/v1/lab/analyzers/{id}/queue", "PUT api/v1/lab/order-tests/{id}/analyzer", "POST api/v1/lab/analyzers/{id}/reroute",
        "GET api/v1/lab/mis-events", "GET api/v1/lab/mis-events/status", "POST api/v1/lab/mis-events/{id}/retry",
        "GET api/v1/lab/notifications", "GET api/v1/lab/notifications/summary", "POST api/v1/lab/notifications/{id}/retry", "POST api/v1/lab/notifications/run", "GET api/v1/lab/notifications/channels", "PUT api/v1/lab/notifications/channels/{channel}",
        "POST api/v1/lab/orders/{id}/ehealth/prepare", "POST api/v1/lab/orders/{id}/ehealth/submit", "POST api/v1/lab/orders/{id}/ehealth/retry", "GET api/v1/lab/orders/{id}/ehealth/status", "POST api/v1/lab/orders/{id}/ehealth/annul", "POST api/v1/lab/orders/{id}/ehealth/annul/prepare", "POST api/v1/lab/orders/{id}/ehealth/mock-sign",
        "GET api/v1/lab/ehealth/submissions", "GET api/v1/lab/ehealth/sign-queue", "POST api/v1/lab/ehealth/sign-queue/prepare", "POST api/v1/lab/ehealth/sign-queue/submit", "GET api/v1/lab/ehealth/signers", "POST api/v1/lab/ehealth/sign-sessions", "GET api/v1/lab/ehealth/sign-sessions/{id}",
        "POST api/v1/lab/orders/{id}/ehealth/specimens/prepare", "POST api/v1/lab/orders/{id}/ehealth/specimens/submit", "POST api/v1/lab/ehealth/outbox/run", "POST api/v1/lab/ehealth/outbox/{id}/retry", "POST api/v1/lab/ehealth/outbox/{id}/cancel",
        "GET api/v1/lab/ehealth/session", "POST api/v1/lab/ehealth/session/link", "POST api/v1/lab/ehealth/session/callback", "POST api/v1/lab/ehealth/session/refresh", "DELETE api/v1/lab/ehealth/session", "POST api/v1/lab/ehealth/service-requests/find",
        "GET api/v1/lab/conclusion-templates", "GET api/v1/lab/conclusion-templates/{id}", "POST api/v1/lab/conclusion-templates", "PUT api/v1/lab/conclusion-templates/{id}", "DELETE api/v1/lab/conclusion-templates/{id}",
        "GET api/v1/lab/orders/{id}/ehealth/conclusion", "PUT api/v1/lab/orders/{id}/ehealth/conclusion", "POST api/v1/lab/orders/{id}/ehealth/conclusion/indicators-text",
        "GET api/v1/lab/preauths", "GET api/v1/lab/preauths/{id}", "POST api/v1/lab/preauths", "POST api/v1/lab/preauths/{id}/approve", "POST api/v1/lab/preauths/{id}/reject", "POST api/v1/lab/preauths/{id}/cancel", "POST api/v1/lab/preauths/{id}/apply",
        "GET api/v1/lab/cash/adapters", "GET api/v1/lab/cash/registers", "POST api/v1/lab/cash/registers", "PUT api/v1/lab/cash/registers/{id}", "POST api/v1/lab/cash/registers/{id}/shifts",
        "GET api/v1/lab/cash/shifts", "GET api/v1/lab/cash/shifts/{id}", "POST api/v1/lab/cash/shifts/{id}/close", "GET api/v1/lab/cash/shifts/{id}/z-report",
        "GET api/v1/lab/cash/fiscal-receipts", "POST api/v1/lab/cash/fiscal-receipts/{id}/confirm", "POST api/v1/lab/cash/fiscal-receipts/{id}/fail", "POST api/v1/lab/cash/fiscal-receipts/{id}/retry",
        "GET api/v1/lab/finance/exports", "POST api/v1/lab/finance/exports", "GET api/v1/lab/finance/exports/{id}/payload", "POST api/v1/lab/finance/exports/{id}/sent", "POST api/v1/lab/finance/exports/{id}/confirm", "POST api/v1/lab/finance/exports/{id}/cancel",
        "GET api/v1/lab/finance/reports/revenue", "GET api/v1/lab/finance/reports/receivables", "GET api/v1/lab/finance/reports/margin",
        "GET api/v1/lab/performer-invoices", "GET api/v1/lab/performer-invoices/{id}", "POST api/v1/lab/performer-invoices", "POST api/v1/lab/performer-invoices/{id}/reconcile", "POST api/v1/lab/performer-invoices/{id}/resolve", "POST api/v1/lab/performer-invoices/{id}/pay", "POST api/v1/lab/performer-invoices/{id}/cancel",
        "GET api/v1/lab/performer-settlements", "GET api/v1/lab/performer-quality", "GET api/v1/lab/performer-evaluations", "POST api/v1/lab/performer-evaluations",
        "DELETE api/v1/lab/payers/{id}", "DELETE api/v1/lab/price-lists/{id}", "POST api/v1/lab/price-lists/{id}/packages", "PUT api/v1/lab/price-lists/{id}/packages/{packageId}", "DELETE api/v1/lab/price-lists/{id}/packages/{packageId}", "POST api/v1/lab/price-lists/{id}/import-prices",
        "POST api/v1/lab/clients", "PUT api/v1/lab/clients/{id}", "DELETE api/v1/lab/clients/{id}",
        "GET api/v1/lab/dictionaries", "GET api/v1/lab/dictionaries/order-matrix", "GET api/v1/lab/dictionaries/order-matrix/favorites", "PUT api/v1/lab/dictionaries/order-matrix/favorites", "DELETE api/v1/lab/dictionaries/order-matrix/favorites/{id}", "POST api/v1/lab/dictionaries/import", "POST api/v1/lab/dictionaries/import/onco", "GET api/v1/lab/dictionaries/tests/{code}/profiles", "POST api/v1/lab/dictionaries/tests/validate-formula", "GET api/v1/lab/dictionaries/units/convert", "GET api/v1/lab/dictionaries/units/conversions", "GET api/v1/lab/dictionaries/{name}/export",
        "GET api/v1/lab/dictionaries/{name}", "GET api/v1/lab/dictionaries/{name}/{id}", "POST api/v1/lab/dictionaries/{name}", "PUT api/v1/lab/dictionaries/{name}/{id}", "DELETE api/v1/lab/dictionaries/{name}/{id}",
        "GET api/v1/lab/norms/layers", "GET api/v1/lab/norms/combinations", "GET api/v1/lab/norms/combinations/{id}", "POST api/v1/lab/norms/combinations", "PUT api/v1/lab/norms/combinations/{id}", "DELETE api/v1/lab/norms/combinations/{id}", "POST api/v1/lab/norms/resolve-cascade", "GET api/v1/lab/norms/service-card/{profileId}",
        "GET api/v1/lab/patients", "GET api/v1/lab/patients/{id}", "POST api/v1/lab/patients", "PUT api/v1/lab/patients/{id}", "DELETE api/v1/lab/patients/{id}", "GET api/v1/lab/patients/{id}/history", "GET api/v1/lab/patients/{id}/trend/{testCode}",
        "GET api/v1/lab/orders", "GET api/v1/lab/orders/by-barcode/{barcode}", "GET api/v1/lab/orders/{id}", "GET api/v1/lab/orders/{id}/transitions", "POST api/v1/lab/orders/tube-plan", "POST api/v1/lab/orders", "POST api/v1/lab/orders/batch", "PUT api/v1/lab/orders/{id}", "DELETE api/v1/lab/orders/{id}",
        "POST api/v1/lab/orders/{id}/tests", "DELETE api/v1/lab/orders/{id}/tests/{orderTestId}", "POST api/v1/lab/orders/{id}/samples", "POST api/v1/lab/orders/{id}/cancel", "POST api/v1/lab/orders/{id}/reject", "POST api/v1/lab/orders/{id}/release", "POST api/v1/lab/orders/{id}/reopen",
        "GET api/v1/lab/orders/{id}/report", "GET api/v1/lab/orders/{id}/report.pdf", "GET api/v1/lab/orders/{id}/labels", "GET api/v1/lab/orders/{id}/labels.pdf", "GET api/v1/lab/orders/{id}/barcodes.pdf", "GET api/v1/lab/orders/{id}/referral", "GET api/v1/lab/orders/{id}/referral.pdf", "GET api/v1/lab/orders/{id}/journal-entries", "GET api/v1/lab/verify/{token}", "GET api/v1/lab/digital-signature", "POST api/v1/lab/digital-signature",
        "GET api/v1/lab/samples", "GET api/v1/lab/samples/{barcode}", "POST api/v1/lab/samples/{barcode}/collect", "POST api/v1/lab/samples/{barcode}/uncollect", "POST api/v1/lab/samples/{barcode}/receive", "POST api/v1/lab/samples/{barcode}/reject", "PUT api/v1/lab/samples/{barcode}", "POST api/v1/lab/samples/{barcode}/replace", "DELETE api/v1/lab/samples/{barcode}",
        "POST api/v1/lab/samples/{barcode}/transition", "GET api/v1/lab/samples/{barcode}/label", "GET api/v1/lab/samples/{barcode}/label.pdf", "POST api/v1/lab/samples/{barcode}/split", "GET api/v1/lab/samples/{barcode}/tree", "POST api/v1/lab/samples/{barcode}/stage", "GET api/v1/lab/samples/{barcode}/stages", "DELETE api/v1/lab/samples/stage-events/{eventId}",
        "GET api/v1/lab/workflow-templates", "PUT api/v1/lab/workflow-templates/{code}",
        "GET api/v1/lab/logistics/manifests", "GET api/v1/lab/logistics/manifests/{id}", "GET api/v1/lab/logistics/manifests/{id}/print", "POST api/v1/lab/logistics/manifests", "PUT api/v1/lab/logistics/manifests/{id}", "DELETE api/v1/lab/logistics/manifests/{id}", "DELETE api/v1/lab/logistics/manifests/{id}/items/{itemId}", "POST api/v1/lab/logistics/manifests/{id}/dispatch", "POST api/v1/lab/logistics/manifests/{id}/receive", "POST api/v1/lab/logistics/manifests/{id}/reject",
        "POST api/v1/lab/samples/{barcode}/external-barcode", "DELETE api/v1/lab/samples/{barcode}/external-barcode", "GET api/v1/lab/preanalytics/scan", "GET api/v1/lab/orders/{id}/referral-sheet",
        "GET api/v1/lab/logistics/couriers", "GET api/v1/lab/logistics/routes", "GET api/v1/lab/logistics/routes/{id}", "POST api/v1/lab/logistics/routes", "PUT api/v1/lab/logistics/routes/{id}", "DELETE api/v1/lab/logistics/routes/{id}",
        "PUT api/v1/lab/logistics/manifests/{id}/route", "POST api/v1/lab/logistics/manifests/{id}/checkpoints", "GET api/v1/lab/logistics/manifests/{id}/track", "GET api/v1/lab/logistics/route-report", "GET api/v1/lab/logistics/rejection-stats",
        "GET api/v1/lab/logistics/container-types", "POST api/v1/lab/logistics/container-types", "PUT api/v1/lab/logistics/container-types/{id}", "DELETE api/v1/lab/logistics/container-types/{id}",
        "GET api/v1/lab/logistics/containers", "GET api/v1/lab/logistics/containers/by-barcode/{barcode}", "GET api/v1/lab/logistics/containers/{id}", "GET api/v1/lab/logistics/containers/{id}/events",
        "POST api/v1/lab/logistics/containers", "DELETE api/v1/lab/logistics/containers/{id}", "POST api/v1/lab/logistics/containers/{id}/pack", "DELETE api/v1/lab/logistics/containers/{id}/items/{barcode}",
        "POST api/v1/lab/logistics/containers/{id}/seal", "POST api/v1/lab/logistics/containers/{id}/dispatch", "POST api/v1/lab/logistics/containers/{id}/receive", "POST api/v1/lab/logistics/containers/{id}/return", "POST api/v1/lab/logistics/containers/{id}/lost",
        "GET api/v1/lab/orders/{id}/report/archive", "POST api/v1/lab/orders/{id}/report/archive", "GET api/v1/lab/orders/{id}/report/archive/{version:int}/duplicate", "GET api/v1/lab/orders/{id}/report/archive/{version:int}.pdf", "GET api/v1/lab/orders/{id}/report/archive/{version:int}/verify",
        "GET api/v1/lab/work/summary", "GET api/v1/lab/work/by-analyzer/{analyzerId}", "GET api/v1/lab/work/by-patient", "GET api/v1/lab/work/by-patient/{patientId}", "GET api/v1/lab/work/by-service", "GET api/v1/lab/work/by-service/{serviceCode}", "GET api/v1/lab/work/export",
        "GET api/v1/lab/reports", "GET api/v1/lab/reports/cumulative/{patientId}", "POST api/v1/lab/reports/stat-daily/rebuild", "GET api/v1/lab/reports/{type}",
        "GET api/v1/lab/reports/blood-group-journal", "GET api/v1/lab/sections/{id}/journal/export", "GET api/v1/lab/orders/{id}/mis-link",
        "GET api/v1/lab/report-templates", "GET api/v1/lab/report-templates/{id}", "POST api/v1/lab/report-templates", "PUT api/v1/lab/report-templates/{id}", "POST api/v1/lab/report-templates/{id}/activate", "DELETE api/v1/lab/report-templates/{id}",
        "GET api/v1/lab/sections", "GET api/v1/lab/sections/{id}", "POST api/v1/lab/sections", "PUT api/v1/lab/sections/{id}", "DELETE api/v1/lab/sections/{id}", "GET api/v1/lab/sections/{id}/journal", "POST api/v1/lab/sections/{id}/journal/renumber-preview", "PUT api/v1/lab/sections/journal-entries/{entryId}/status",
        "GET api/v1/lab/queue/services", "POST api/v1/lab/queue/services", "PUT api/v1/lab/queue/services/{id}", "GET api/v1/lab/queue/rooms", "POST api/v1/lab/queue/rooms", "PUT api/v1/lab/queue/rooms/{id}",
        "GET api/v1/lab/queue/tickets", "POST api/v1/lab/queue/tickets", "POST api/v1/lab/queue/call-next", "POST api/v1/lab/queue/tickets/{id}/recall", "POST api/v1/lab/queue/tickets/{id}/start", "POST api/v1/lab/queue/tickets/{id}/done",
        "POST api/v1/lab/queue/tickets/{id}/no-show", "POST api/v1/lab/queue/tickets/{id}/return", "POST api/v1/lab/queue/tickets/{id}/cancel", "POST api/v1/lab/queue/tickets/{id}/link-order", "GET api/v1/lab/queue/report",
        "GET api/v1/lab/queue/public/{tenantId:guid}/services", "POST api/v1/lab/queue/public/{tenantId:guid}/tickets", "POST api/v1/lab/queue/public/{tenantId:guid}/check-in", "GET api/v1/lab/queue/public/{tenantId:guid}/board",
        "GET api/v1/lab/queue/public/{tenantId:guid}/rooms/{id}", "GET api/v1/lab/queue/public/tickets/{accessCode}",
        "GET api/v1/lab/partner-keys", "POST api/v1/lab/partner-keys", "POST api/v1/lab/partner-keys/{id}/revoke", "GET api/v1/lab/portal-links/{patientId}",
        "GET api/v1/lab/partner/me", "GET api/v1/lab/partner/orders", "GET api/v1/lab/partner/orders/{id}", "GET api/v1/lab/partner/orders/{id}/report.pdf", "GET api/v1/lab/partner/critical",
        "GET api/v1/lab/partner/catalog", "POST api/v1/lab/partner/orders", "GET api/v1/lab/partner/orders/{id}/labels", "GET api/v1/lab/partner/invoices", "GET api/v1/lab/partner/invoices/{id}/print",
        "GET api/v1/lab/pathology/incoming", "POST api/v1/lab/pathology/referrals", "POST api/v1/lab/pathology/incoming/{id}/accept", "POST api/v1/lab/pathology/incoming/{id}/reject", "POST api/v1/lab/pathology/incoming/{id}/query",
        "GET api/v1/lab/pathology/cases", "GET api/v1/lab/pathology/summary", "GET api/v1/lab/pathology/cases/{id}",
        "PUT api/v1/lab/pathology/cases/{id}/gross", "POST api/v1/lab/pathology/cases/{id}/blocks", "POST api/v1/lab/pathology/scan", "POST api/v1/lab/pathology/cases/{id}/advance",
        "POST api/v1/lab/pathology/cases/{id}/additional", "POST api/v1/lab/pathology/slides/{id}/ready",
        "PUT api/v1/lab/pathology/cases/{id}/report", "POST api/v1/lab/pathology/cases/{id}/report/preliminary", "POST api/v1/lab/pathology/cases/{id}/report/sign",
        "POST api/v1/lab/pathology/cases/{id}/report/addendum", "POST api/v1/lab/pathology/cases/{id}/cito-notice",
        "GET api/v1/lab/pathology/archive", "POST api/v1/lab/pathology/blocks/{id}/issue", "GET api/v1/lab/pathology/issues/{id}/act.pdf", "POST api/v1/lab/pathology/blocks/{id}/return",
        "POST api/v1/lab/pathology/slides/{id}/dispose", "PUT api/v1/lab/pathology/blocks/{id}/storage", "GET api/v1/lab/pathology/rooms", "POST api/v1/lab/pathology/rooms",
        "PUT api/v1/lab/pathology/methods/{code}/price", "GET api/v1/lab/pathology/staff", "POST api/v1/lab/pathology/cases/{id}/dispatch", "GET api/v1/lab/pathology/cases/{id}/dispatches",
        "POST api/v1/lab/pathology/cases/{id}/prepare", "POST api/v1/lab/pathology/cases/{id}/prepare-repeat", "POST api/v1/lab/pathology/cases/{id}/screening",
        "GET api/v1/lab/pathology/cytology/analytics", "GET api/v1/lab/pathology/dictionaries", "GET api/v1/lab/pathology/cases/{id}/form014", "GET api/v1/lab/pathology/cases/{id}/form014.pdf",
        "PUT api/v1/lab/pathology/slides/{id}/wsi", "DELETE api/v1/lab/pathology/slides/{id}/wsi", "GET api/v1/lab/pathology/cases/{id}/wsi", "POST api/v1/lab/pathology/slides/{id}/control",
        "POST api/v1/lab/pathology/cases/{id}/cito-discrepancy", "POST api/v1/lab/pathology/blocks/{id}/send-out", "GET api/v1/lab/pathology/send-outs", "POST api/v1/lab/pathology/send-outs/{id}/return",
        "POST api/v1/lab/pathology/send-outs/{id}/cancel", "GET api/v1/lab/pathology/devices", "POST api/v1/lab/pathology/devices", "PUT api/v1/lab/pathology/devices/{id}",
        "GET api/v1/lab/pathology/blocks/{id}/history", "GET api/v1/lab/pathology/analytics",
        // Патоморфологія: відповідь направника, етикетки, списання реагентів, задачі архіву, МКХ-О, файл зображення скельця.
        "POST api/v1/lab/pathology/incoming/{id}/query-answer", "GET api/v1/lab/pathology/cases/{id}/labels.pdf", "GET api/v1/lab/pathology/reagent-lots", "POST api/v1/lab/pathology/slides/{id}/reagent",
        "GET api/v1/lab/pathology/archive/tasks", "POST api/v1/lab/pathology/archive/tasks/{id}/close", "PUT api/v1/lab/pathology/icdo", "DELETE api/v1/lab/pathology/icdo/{axis}/{code}",
        "POST api/v1/lab/pathology/slides/{id}/wsi/image", "GET api/v1/lab/pathology/slides/{id}/wsi/image", "DELETE api/v1/lab/pathology/slides/{id}/wsi/image",
        // Переглядач скелець: піраміда тайлів, метадані, анотації, знімки поля зору.
        "GET api/v1/lab/pathology/slides/{id}/dzi", "GET api/v1/lab/pathology/slides/{id}/tiles/{level:int}/{tile}", "PUT api/v1/lab/pathology/slides/{id}/wsi/meta",
        "GET api/v1/lab/pathology/slides/{id}/annotations", "POST api/v1/lab/pathology/slides/{id}/annotations", "PUT api/v1/lab/pathology/slide-annotations/{id}", "DELETE api/v1/lab/pathology/slide-annotations/{id}",
        "POST api/v1/lab/pathology/slides/{id}/snapshots", "GET api/v1/lab/pathology/slides/{id}/snapshots", "GET api/v1/lab/pathology/cases/{id}/snapshots", "GET api/v1/lab/pathology/snapshots/{id}", "DELETE api/v1/lab/pathology/snapshots/{id}",
        // Звіти й документи (пакет 3.4): пакетна видача, доставка, конструктор, розклад, етикетки, документи, вивантаження пацієнта, філії.
        "GET api/v1/lab/report-batch/candidates", "POST api/v1/lab/report-batch/print", "GET api/v1/lab/report-deliveries", "GET api/v1/lab/report-delivery-settings", "POST api/v1/lab/report-delivery-settings", "PUT api/v1/lab/report-delivery-settings/{id}", "DELETE api/v1/lab/report-delivery-settings/{id}", "POST api/v1/lab/report-deliveries/run", "POST api/v1/lab/report-handover-acts", "GET api/v1/lab/report-handover-acts", "GET api/v1/lab/report-handover-acts/{id}/pdf", "GET api/v1/lab/orders/{id}/print-log",
        "GET api/v1/lab/report-designer/datasets", "GET api/v1/lab/report-designer/reports", "GET api/v1/lab/report-designer/reports/{id}", "POST api/v1/lab/report-designer/reports", "PUT api/v1/lab/report-designer/reports/{id}", "DELETE api/v1/lab/report-designer/reports/{id}", "GET api/v1/lab/report-designer/reports/{id}/run", "POST api/v1/lab/report-designer/reports/{id}/run",
        "GET api/v1/lab/report-schedules", "POST api/v1/lab/report-schedules", "PUT api/v1/lab/report-schedules/{id}", "DELETE api/v1/lab/report-schedules/{id}", "POST api/v1/lab/report-schedules/{id}/run", "GET api/v1/lab/report-schedules/{id}/preview",
        "GET api/v1/lab/label-templates/fields", "GET api/v1/lab/label-templates", "GET api/v1/lab/label-templates/{id}", "POST api/v1/lab/label-templates", "PUT api/v1/lab/label-templates/{id}", "DELETE api/v1/lab/label-templates/{id}", "GET api/v1/lab/label-templates/{id}/preview.pdf", "POST api/v1/lab/label-templates/preview.pdf", "POST api/v1/lab/label-templates/preview.code",
        "GET api/v1/lab/documents", "POST api/v1/lab/documents", "GET api/v1/lab/documents/{id}/editor", "PUT api/v1/lab/documents/{id}", "GET api/v1/lab/documents/{id}/versions", "POST api/v1/lab/documents/{id}/versions/{version:int}/restore", "GET api/v1/lab/documents/{id}/file", "DELETE api/v1/lab/documents/{id}",
        "GET api/v1/lab/patients/{id}/export", "GET api/v1/lab/report-templates/{id}/history", "GET api/v1/lab/orders/{id}/report/file", "GET api/v1/lab/analytics/branches",
        "GET api/v1/guide/apps/{appCode}/catalog", "GET api/v1/guide/scenarios/{id}/play", "GET api/v1/guide/media/{id}", "GET api/v1/guide/presentations", "GET api/v1/guide/presentations/{code}/{kind}",
        "POST api/v1/guide/progress", "GET api/v1/guide/progress/me", "POST api/v1/guide/anchor-reports", "POST api/v1/guide/apps", "GET api/v1/guide/apps/{appCode}/tree",
        "POST api/v1/guide/folders", "PUT api/v1/guide/folders/{id}", "DELETE api/v1/guide/folders/{id}", "POST api/v1/guide/folders/{id}/move",
        "POST api/v1/guide/scenarios", "GET api/v1/guide/scenarios/{id}", "PUT api/v1/guide/scenarios/{id}", "DELETE api/v1/guide/scenarios/{id}", "POST api/v1/guide/scenarios/{id}/duplicate",
        "PUT api/v1/guide/scenarios/{id}/steps", "PUT api/v1/guide/scenarios/{id}/variables", "POST api/v1/guide/scenarios/{id}/publish", "POST api/v1/guide/scenarios/{id}/unpublish",
        "GET api/v1/guide/scenarios/{id}/export", "POST api/v1/guide/apps/{appCode}/import", "GET api/v1/guide/apps/{appCode}/sets", "POST api/v1/guide/sets", "PUT api/v1/guide/sets/{id}",
        "DELETE api/v1/guide/sets/{id}", "PUT api/v1/guide/sets/{id}/items", "GET api/v1/guide/apps/{appCode}/anchors", "PUT api/v1/guide/anchors/{id}", "GET api/v1/guide/apps/{appCode}/anchors/health",
        "POST api/v1/guide/anchor-reports/{id}/accept", "POST api/v1/guide/media",
        // Довідники-службові (пакет 3.9): кошик, експорт таблиць, нумератори й кольори статусів, майстер першого запуску.
        "GET api/v1/lab/admin/recycle-bin/kinds", "GET api/v1/lab/admin/recycle-bin", "POST api/v1/lab/admin/recycle-bin/{entity}/{id}/restore", "DELETE api/v1/lab/admin/recycle-bin/{entity}/{id}",
        "POST api/v1/lab/export/table", "GET api/v1/lab/settings/numerators/overview", "GET api/v1/lab/settings/numerators/preview", "GET api/v1/lab/settings/status-colors", "PUT api/v1/lab/settings/status-colors",
        "GET api/v1/lab/setup/first-run", "POST api/v1/lab/setup/first-run/dictionaries",
        // Застосунок пацієнта (етап B): ключі й черга прив'язок (персонал), служба шлюзу (ключ), PDF за підписаним посиланням.
        "GET api/v1/lab/patient-app-keys", "POST api/v1/lab/patient-app-keys", "POST api/v1/lab/patient-app-keys/{id}/rotate", "POST api/v1/lab/patient-app-keys/{id}/revoke",
        "GET api/v1/lab/patient-app-links", "GET api/v1/lab/patient-app-links/requests", "POST api/v1/lab/patient-app-links/requests/{id}/resolve", "POST api/v1/lab/patient-app-links/requests/{id}/reject", "POST api/v1/lab/patient-app-links/{id}/revoke",
        "POST api/v1/lab/integration/patient-app/link", "GET api/v1/lab/integration/patient-app/resolve", "DELETE api/v1/lab/integration/patient-app/link",
        "GET api/v1/lab/integration/patient-app/orders/{id}/report-link", "GET api/v1/lab/integration/patient-app/orders/{id}/report.pdf",
        "GET api/global-admin/organizations", "POST api/global-admin/organizations",
        "GET api/global-admin/organizations/{id}/package", "DELETE api/global-admin/organizations/{id}",
        "PUT api/global-admin/organizations/{id}/mis",
        "GET api/global-admin/organizations/{id}/employees", "POST api/global-admin/organizations/{id}/employees",
        // Злиття потоків FX 02.12.2026: зовнішні сервіси й каса, інтеграції (клієнти FHIR, вебхуки, журнал доставки), преаналітика й логістика,
        // ХОКЛ (масове надходження, районні лікарні, пульт показу), біобанк, страхові й бухгалтерія.
        "DELETE api/v1/lab/integrations/webhooks/{id}", "GET api/v1/lab/analytics/districts", "GET api/v1/lab/analytics/districts/{payerId}/act", "GET api/v1/lab/cash/payment-terminal",
        "GET api/v1/lab/cash/shifts/{id}/report", "GET api/v1/lab/courier/my-routes", "GET api/v1/lab/finance/exports/{id}/file", "GET api/v1/lab/integrations", "GET api/v1/lab/integrations/calls",
        "GET api/v1/lab/integrations/deliveries", "GET api/v1/lab/integrations/exchange", "GET api/v1/lab/integrations/status", "GET api/v1/lab/logistics/routes/{id}/geo",
        "GET api/v1/lab/mass-casualty/labels.pdf", "GET api/v1/lab/mass-casualty/panel", "GET api/v1/lab/mass-casualty/queue", "GET api/v1/lab/patients/{patientId}/insurances/checks",
        "GET api/v1/lab/stand-console/status", "GET api/v1/lab/work-racks/{id}/worklist", "POST api/v1/lab/biobank/cells/place-batch", "POST api/v1/lab/biobank/disposal-acts/{id}/sign",
        "POST api/v1/lab/collection-points", "POST api/v1/lab/finance/exports/{id}/send", "POST api/v1/lab/finance/exports/{id}/sync", "POST api/v1/lab/integrations/callbacks/payments/{tenantId}",
        "POST api/v1/lab/integrations/clients", "POST api/v1/lab/integrations/clients/{id}/disable", "POST api/v1/lab/integrations/clients/{id}/rotate",
        "POST api/v1/lab/integrations/deliveries/{kind}/{id}/retry", "POST api/v1/lab/integrations/fhir-subscriptions/{id}/off", "POST api/v1/lab/integrations/fhir-subscriptions/{id}/on",
        "POST api/v1/lab/integrations/fhir-subscriptions/{id}/test", "POST api/v1/lab/integrations/webhooks", "POST api/v1/lab/integrations/webhooks/{id}/rotate-secret",
        "POST api/v1/lab/integrations/webhooks/{id}/test", "POST api/v1/lab/intervention-map/auto", "POST api/v1/lab/invoices/{id}/registry", "POST api/v1/lab/invoices/{id}/registry/sync",
        "POST api/v1/lab/mass-casualty/patients/{id}/identify", "POST api/v1/lab/mass-casualty/register", "POST api/v1/lab/patients/{patientId}/insurances/{insuranceId}/check",
        "POST api/v1/lab/preauths/{id}/send-to-insurer", "POST api/v1/lab/preauths/{id}/sync-insurer", "POST api/v1/lab/stand-console/events/analyzer-result",
        "POST api/v1/lab/stand-console/events/critical", "POST api/v1/lab/stand-console/events/mass-casualty", "POST api/v1/lab/stand-console/events/mis-referral",
        "POST api/v1/lab/stand-console/reset", "PUT api/v1/lab/biobank/disposal-acts/{id}/commission", "PUT api/v1/lab/collection-points/{id}/active", "PUT api/v1/lab/integrations/clients/{id}",
        "PUT api/v1/lab/integrations/webhooks/{id}", "PUT api/v1/lab/mass-casualty/panel",
        // Потоки R3/R4/F3: чергування й дзвінки, реєстраційні журнали, каталог програм коннектора, тренди КПІ, шапка кабінету пацієнта, підготовка пульта показу.
        "DELETE api/v1/lab/duty/shifts/{id}", "GET api/v1/lab/analytics/kpi/trends", "GET api/v1/lab/calls/attempts", "GET api/v1/lab/connector-installers", "GET api/v1/lab/connector-installers/{id}/download",
        "GET api/v1/lab/duty/current", "GET api/v1/lab/duty/shifts", "GET api/v1/lab/orders/{id}/registrations", "GET api/v1/lab/portal/{patientId}/profile", "GET api/v1/lab/registration-journal-entries",
        "GET api/v1/lab/registration-journals", "GET api/v1/lab/registration-journals/{id}/print", "POST api/v1/lab/analytics/kpi/daily/rebuild", "POST api/v1/lab/calls/dial", "POST api/v1/lab/duty/shifts",
        "POST api/v1/lab/registration-journal-entries/{id}/corrections", "POST api/v1/lab/registration-journals", "POST api/v1/lab/stand-console/prepare", "PUT api/v1/lab/registration-journals/{id}",
        // RN1, E1 (нарада 04.12): реєстраційні номери, перенесення черги приладу
        "GET api/v1/lab/reg-entries/{id}/number-history", "GET api/v1/lab/reg-number-reasons", "GET api/v1/lab/registration-journals/{id}/check-number", "GET api/v1/lab/registration-journals/{id}/freed-numbers",
        "GET api/v1/lab/registration-journals/{id}/next-number", "GET api/v1/lab/registration-journals/last-numbers", "POST api/v1/lab/reg-entries", "POST api/v1/lab/reg-entries/{id}/annul",
        "POST api/v1/lab/registration-journals/{id}/start-value", "PUT api/v1/lab/reg-entries/{id}/number", "POST api/v1/lab/analyzers/{id}/move-queue",
        // HL7 FHIR R4: виклики від імені ключа інтеграції організації Б.
        "DELETE fhir/r4/{type}/{id}", "DELETE fhir/r4/Subscription/{id}", "GET fhir/r4/{type}", "GET fhir/r4/{type}/{id}", "GET fhir/r4/ActivityDefinition", "GET fhir/r4/Binary/{id}",
        "GET fhir/r4/DiagnosticReport", "GET fhir/r4/DiagnosticReport/{id}", "GET fhir/r4/metadata", "GET fhir/r4/Observation", "GET fhir/r4/Observation/{id}", "GET fhir/r4/ObservationDefinition",
        "GET fhir/r4/Organization/{id}", "GET fhir/r4/Patient", "GET fhir/r4/Patient/{id}", "GET fhir/r4/Practitioner/{id}", "GET fhir/r4/ServiceRequest", "GET fhir/r4/ServiceRequest/{id}",
        "GET fhir/r4/Specimen", "GET fhir/r4/Subscription", "GET fhir/r4/Subscription/{id}", "POST fhir/r4", "POST fhir/r4/{type}", "POST fhir/r4/ServiceRequest", "POST fhir/r4/Subscription",
        "PUT fhir/r4/{type}/{id}", "PUT fhir/r4/ServiceRequest/{id}"
    };

    private static readonly HashSet<string> PublicTokenEndpoints = new()
    {
        "GET verify/{token}", "GET api/v1/lab/verify/{token}", "POST api/v1/lab/connector/register",
        "GET api/v1/lab/queue/public/{tenantId:guid}/services", "POST api/v1/lab/queue/public/{tenantId:guid}/tickets", "POST api/v1/lab/queue/public/{tenantId:guid}/check-in", "GET api/v1/lab/queue/public/{tenantId:guid}/board",
        "GET api/v1/lab/queue/public/{tenantId:guid}/rooms/{id}", "GET api/v1/lab/queue/public/tickets/{accessCode}", "POST api/support-bots/{channel}/{tenantId}",
        "GET api/v1/lab/integration/patient-app/orders/{id}/report.pdf",
        "GET api/v1/lab/critical-ack/{id}", "POST api/v1/lab/critical-ack/{id}", "POST api/v1/lab/notify/telegram/webhook", "POST api/v1/lab/notify/viber/webhook",
        "GET api/v1/lab/portal-auth/options", "POST api/v1/lab/portal-auth/code", "POST api/v1/lab/portal-auth/verify",
        "POST api/v1/lab/integrations/callbacks/payments/{tenantId}"
    };

    private static readonly Dictionary<string, string> ParameterSources = new()
    {
        ["integrations/webhooks/{id}"] = "SELECT id FROM lab_webhook_subscription WHERE tenant_id = @a",
        ["integrations/clients/{id}"] = "SELECT id FROM lab_fhir_client WHERE tenant_id = @a",
        ["fhir-subscriptions/{id}"] = "SELECT id FROM lab_fhir_subscription WHERE tenant_id = @a",
        ["deliveries/{kind}/{id}"] = "SELECT id FROM lab_webhook_subscription WHERE tenant_id = @a",
        ["payments/{tenantId}"] = "SELECT @a::text",
        ["districts/{payerId}"] = "SELECT id FROM lab_payer WHERE tenant_id = @a",
        ["insurances/{insuranceId}"] = "SELECT id FROM ord_patient_insurance WHERE tenant_id = @a",
        ["r4/{type}/{id}"] = "SELECT patient_id FROM lab_order WHERE tenant_id = @a",
        ["r4/Patient/{id}"] = "SELECT patient_id FROM lab_order WHERE tenant_id = @a",
        ["r4/DiagnosticReport/{id}"] = "SELECT id FROM lab_order WHERE tenant_id = @a",
        ["r4/Binary/{id}"] = "SELECT id FROM lab_order WHERE tenant_id = @a",
        ["r4/Observation/{id}"] = "SELECT id FROM lab_order_test WHERE tenant_id = @a",
        ["r4/ServiceRequest/{id}"] = "SELECT id FROM lab_order_test WHERE tenant_id = @a",
        ["r4/Organization/{id}"] = "SELECT id FROM tn_division WHERE tenant_id = @a",
        ["r4/Practitioner/{id}"] = "SELECT id FROM org_employee WHERE tenant_id = @a",
        ["r4/Subscription/{id}"] = "SELECT id FROM lab_fhir_subscription WHERE tenant_id = @a",
        ["verify/{token}"] = "SELECT verify_token FROM lab_order WHERE tenant_id = @a AND verify_token IS NOT NULL",
        ["ext/{id}"] = "SELECT id FROM org_employee WHERE tenant_id = @a",
        ["batches/{id}"] = "SELECT id FROM lab_worklist_batch WHERE tenant_id = @a",
        ["results/{orderTestId}"] = "SELECT order_test_id FROM lab_test_result WHERE tenant_id = @a",
        ["unmatched/{id}"] = "SELECT id FROM lab_unmatched_result WHERE tenant_id = @a",
        ["panic-calls/{id}"] = "SELECT id FROM lab_panic_call WHERE tenant_id = @a",
        ["materials/{id}"] = "SELECT qc_material_id FROM lab_qc_target WHERE tenant_id = @a",
        ["targets/{targetId}"] = "SELECT id FROM lab_qc_target WHERE tenant_id = @a",
        ["qc/results/{id}"] = "SELECT id FROM lab_qc_result WHERE tenant_id = @a",
        ["lockouts/{id}"] = "SELECT id FROM lab_analyzer_lockout WHERE tenant_id = @a",
        ["calibrations/{id}"] = "SELECT id FROM lab_calibration WHERE tenant_id = @a AND record_state = 2",
        ["sops/{id}"] = "SELECT id FROM lab_sop WHERE tenant_id = @a",
        ["for-screen/{screen}"] = "SELECT target_code FROM lab_sop WHERE tenant_id = @a AND target_kind = 'SCREEN'",
        ["competencies/{id}"] = "SELECT id FROM lab_staff_competency WHERE tenant_id = @a",
        ["verify-check/{orderTestId}"] = "SELECT id FROM lab_order_test WHERE tenant_id = @a",
        ["by-result/{orderTestId}"] = "SELECT order_test_id FROM lab_reagent_consumption WHERE tenant_id = @a AND order_test_id IS NOT NULL",
        ["racks/{id}"] = "SELECT id FROM lab_archive_rack WHERE tenant_id = @a",
        ["cells/{id}"] = "SELECT id FROM lab_archive_cell WHERE tenant_id = @a",
        ["lots/{id}"] = "SELECT id FROM lab_reagent_lot WHERE tenant_id = @a",
        ["cultures/{id}"] = "SELECT id FROM lab_culture_order WHERE tenant_id = @a",
        ["isolates/{id}"] = "SELECT id FROM lab_isolate WHERE tenant_id = @a",
        ["susceptibility/{id}"] = "SELECT id FROM lab_susceptibility_result WHERE tenant_id = @a",
        ["users/{id}"] = "SELECT id FROM org_employee WHERE tenant_id = @a",
        ["numerators/{code}"] = "SELECT code FROM lab_numerator WHERE tenant_id = @a",
        ["portal/{patientId}"] = "SELECT patient_id FROM lab_order WHERE tenant_id = @a",
        ["patients/{patientId}"] = "SELECT patient_card_id FROM ord_patient_insurance WHERE tenant_id = @a",
        ["patients/{id}"] = "SELECT patient_id FROM lab_order WHERE tenant_id = @a",
        ["orders/{id}"] = "SELECT id FROM lab_order WHERE tenant_id = @a",
        ["orders/{orderId}"] = "SELECT order_id FROM lab_order_attachment WHERE tenant_id = @a",
        ["counting-templates/{id}"] = "SELECT id FROM lab_counting_template WHERE tenant_id = @a",
        ["consents/{consentId}"] = "SELECT id FROM lab_order_consent WHERE tenant_id = @a",
        ["counting-templates/{code}"] = "SELECT code FROM lab_counting_template WHERE tenant_id = @a",
        ["critical-values/{id}"] = "SELECT id FROM lab_critical_value WHERE tenant_id = @a",
        ["interpretation-templates/{id}"] = "SELECT id FROM lab_interpretation_template WHERE tenant_id = @a",
        ["result-dictionary/{id}"] = "SELECT id FROM lab_result_dictionary_item WHERE tenant_id = @a",
        ["free-text/{testCode}"] = "SELECT code FROM lab_test_definition WHERE tenant_id = @a",
        ["trend/{testCode}"] = "SELECT test_code FROM lab_order_test WHERE tenant_id = @a",
        ["analyzers/{id}"] = "SELECT analyzer_id FROM lab_analyzer_message WHERE tenant_id = @a",
        ["messages/{messageId}"] = "SELECT id FROM lab_analyzer_message WHERE tenant_id = @a",
        ["order-preview/{barcode}"] = "SELECT barcode FROM lab_order_sample WHERE tenant_id = @a",
        ["connectors/{id}"] = "SELECT id FROM lab_connector_installation WHERE tenant_id = @a",
        ["by-barcode/{barcode}"] = "SELECT barcode FROM lab_order_sample WHERE tenant_id = @a",
        ["clients/{id}"] = "SELECT id FROM lab_payer WHERE tenant_id = @a AND kind = 'CLINIC'",
        ["payers/{id}"] = "SELECT id FROM lab_payer WHERE tenant_id = @a",
        ["performers/{id}"] = "SELECT id FROM lab_performer WHERE tenant_id = @a",
        ["order-tests/{orderTestId}"] = "SELECT id FROM lab_order_test WHERE tenant_id = @a",
        ["send-out/{id}"] = "SELECT id FROM lab_send_out WHERE tenant_id = @a",
        ["items/{itemId}"] = "SELECT id FROM lab_send_out_item WHERE tenant_id = @a",
        ["attachments/{id}"] = "SELECT id FROM lab_order_attachment WHERE tenant_id = @a",
        ["price-lists/{id}"] = "SELECT id FROM lab_price_list WHERE tenant_id = @a",
        ["insurances/{id}"] = "SELECT id FROM ord_patient_insurance WHERE tenant_id = @a",
        ["charges/{chargeId}"] = "SELECT id FROM lab_order_charge WHERE tenant_id = @a",
        ["invoices/{id}"] = "SELECT id FROM lab_invoice WHERE tenant_id = @a",
        ["favorites/{id}"] = "SELECT id FROM lab_order_favorite WHERE tenant_id = @a",
        ["tests/{code}"] = "SELECT code FROM lab_test_definition WHERE tenant_id = @a",
        ["combinations/{id}"] = "SELECT id FROM lab_reference_layer WHERE tenant_id = @a",
        ["service-card/{profileId}"] = "SELECT id FROM lab_test_profile WHERE tenant_id = @a",
        ["tests/{orderTestId}"] = "SELECT id FROM lab_order_test WHERE tenant_id = @a",
        ["samples/{barcode}"] = "SELECT barcode FROM lab_order_sample WHERE tenant_id = @a",
        ["stage-events/{eventId}"] = "SELECT id FROM lab_sample_stage_event WHERE tenant_id = @a",
        ["workflow-templates/{code}"] = "SELECT code FROM lab_workflow_template WHERE tenant_id = @a",
        ["manifests/{id}"] = "SELECT logistics_id FROM lab_sample_logistics_item WHERE tenant_id = @a",
        ["manifests/{id}/items/{itemId}"] = "SELECT id FROM lab_sample_logistics_item WHERE tenant_id = @a",
        ["routes/{id}"] = "SELECT id FROM lab_courier_route WHERE tenant_id = @a",
        ["collection-points/{id}"] = "SELECT division_id FROM lab_collection_point_profile WHERE tenant_id = @a",
        ["reserve-ranges/{id}"] = "SELECT id FROM lab_reserve_barcode_range WHERE tenant_id = @a",
        ["incidents/{id}"] = "SELECT id FROM lab_downtime_incident WHERE tenant_id = @a",
        ["work-racks/{id}"] = "SELECT id FROM lab_work_rack WHERE tenant_id = @a",
        ["offline-sync/{id}"] = "SELECT id FROM lab_offline_sync WHERE tenant_id = @a",
        ["retention-policies/{id}"] = "SELECT id FROM lab_sample_retention_policy WHERE tenant_id = @a",
        ["disposal-acts/{id}"] = "SELECT id FROM lab_sample_disposal_act WHERE tenant_id = @a",
        ["container-types/{id}"] = "SELECT id FROM lab_transport_container_type WHERE tenant_id = @a",
        ["containers/by-barcode/{barcode}"] = "SELECT barcode FROM lab_transport_container WHERE tenant_id = @a",
        ["containers/{id}"] = "SELECT container_id FROM lab_transport_container_item WHERE tenant_id = @a",
        ["items/{barcode}"] = "SELECT barcode FROM lab_transport_container_item WHERE tenant_id = @a",
        ["archive/{version:int}"] = "SELECT version_no::text FROM lab_report_archive WHERE tenant_id = @a",
        ["report-templates/{id}"] = "SELECT id FROM lab_report_template WHERE tenant_id = @a",
        ["by-patient/{patientId}"] = "SELECT patient_id FROM lab_order WHERE tenant_id = @a",
        ["cumulative/{patientId}"] = "SELECT patient_id FROM lab_order WHERE tenant_id = @a",
        ["sections/{id}"] = "SELECT id FROM lab_section WHERE tenant_id = @a",
        ["journal-entries/{entryId}"] = "SELECT id FROM lab_section_journal_entry WHERE tenant_id = @a",
        ["intervention-map/{id}"] = "SELECT id FROM lab_intervention_map WHERE tenant_id = @a",
        ["order-tests/{id}"] = "SELECT id FROM lab_order_test WHERE tenant_id = @a",
        ["mis-events/{id}"] = "SELECT id FROM lab_mis_event_log WHERE tenant_id = @a",
        ["notifications/{id}"] = "SELECT id FROM lab_patient_notification WHERE tenant_id = @a",
        ["critical-alerts/{id}"] = "SELECT id FROM lab_critical_alert WHERE tenant_id = @a",
        ["critical-ack/{id}"] = "SELECT id FROM lab_critical_alert WHERE tenant_id = @a",
        ["sign-sessions/{id}"] = "SELECT id FROM lab_ehealth_sign_session WHERE tenant_id = @a",
        ["outbox/{id}"] = "SELECT id FROM ehe_outbox WHERE tenant_id = @a",
        ["conclusion-templates/{id}"] = "SELECT id FROM lab_conclusion_template WHERE tenant_id = @a AND record_state = 2",
        ["preauths/{id}"] = "SELECT id FROM lab_preauth WHERE tenant_id = @a",
        ["cash/registers/{id}"] = "SELECT id FROM lab_cash_register WHERE tenant_id = @a",
        ["cash/shifts/{id}"] = "SELECT id FROM lab_cash_shift WHERE tenant_id = @a",
        ["fiscal-receipts/{id}"] = "SELECT id FROM lab_fiscal_receipt WHERE tenant_id = @a",
        ["finance/exports/{id}"] = "SELECT id FROM lab_finance_export WHERE tenant_id = @a",
        ["performer-invoices/{id}"] = "SELECT id FROM lab_performer_invoice WHERE tenant_id = @a",
        ["packages/{packageId}"] = "SELECT id FROM lab_price_package WHERE tenant_id = @a",
        ["mis/referrals/{id}"] = "SELECT id FROM lab_order WHERE tenant_id = @a AND mis_referral_id IS NOT NULL",
        ["referrals/{id}/items/{itemId}"] = "SELECT id FROM lab_order_item WHERE tenant_id = @a",
        ["intervention-map/proposals/{id}"] = "SELECT id FROM lab_intervention_map_proposal WHERE tenant_id = @a",
        ["mis/schedules/{id}"] = "SELECT id FROM lab_mis_referral_schedule WHERE tenant_id = @a",
        ["nonconformities/{id}"] = "SELECT id FROM lab_nonconformity WHERE tenant_id = @a",
        ["actions/{actionId}"] = "SELECT id FROM lab_nonconformity_action WHERE tenant_id = @a",
        ["eqa/programs/{id}"] = "SELECT id FROM lab_eqa_program WHERE tenant_id = @a",
        ["eqa/analytes/{id}"] = "SELECT id FROM lab_eqa_analyte WHERE tenant_id = @a",
        ["eqa/rounds/{id}"] = "SELECT id FROM lab_eqa_round WHERE tenant_id = @a",
        ["eqa/results/{id}"] = "SELECT id FROM lab_eqa_result WHERE tenant_id = @a",
        ["eqa/alternatives/{id}"] = "SELECT id FROM lab_eqa_alternative WHERE tenant_id = @a",
        ["qc/events/{id}"] = "SELECT id FROM lab_qc_event WHERE tenant_id = @a",
        ["qc/risks/{id}"] = "SELECT id FROM lab_qc_risk WHERE tenant_id = @a",
        ["calibrator-uncertainty/{id}"] = "SELECT id FROM lab_qc_calibrator_uncertainty WHERE tenant_id = @a",
        ["comparability/{id}"] = "SELECT id FROM lab_comparability_study WHERE tenant_id = @a",
        ["method-validations/{id}"] = "SELECT id FROM lab_method_validation WHERE tenant_id = @a",
        ["uncertainty/reports/{id}"] = "SELECT id FROM lab_report_run WHERE tenant_id = @a AND report_type = 'QC_UNCERTAINTY'",
        ["equipment/{analyzerId}"] = "SELECT id FROM lab_analyzer WHERE tenant_id = @a",
        ["recycle-bin/{entity}/{id}"] = "SELECT id::text FROM lab_unit WHERE tenant_id = @a AND record_state = 4",
        ["equipment/documents/{id}"] = "SELECT id FROM lab_equipment_document WHERE tenant_id = @a",
        ["equipment/events/{id}"] = "SELECT id FROM lab_equipment_event WHERE tenant_id = @a",
        ["lookback/{itemId}"] = "SELECT id FROM lab_equipment_lookback WHERE tenant_id = @a",
        ["maintenance-plans/{id}"] = "SELECT id FROM lab_equipment_maintenance_plan WHERE tenant_id = @a",
        ["stock/items/{id}"] = "SELECT id FROM lab_stock_item WHERE tenant_id = @a",
        ["inventories/{id}"] = "SELECT id FROM lab_stock_inventory WHERE tenant_id = @a",
        ["purchase-requests/{id}"] = "SELECT id FROM lab_purchase_request WHERE tenant_id = @a",
        ["infection-loci/{id}"] = "SELECT id FROM lab_micro_infection_locus WHERE tenant_id = @a",
        ["expert-rules/{id}"] = "SELECT id FROM lab_micro_expert_rule WHERE tenant_id = @a",
        ["code-maps/{id}"] = "SELECT id FROM lab_micro_code_map WHERE tenant_id = @a",
        ["epi-signals/{id}"] = "SELECT id FROM lab_epi_signal WHERE tenant_id = @a",
        ["instrument-profiles/{id}"] = "SELECT id FROM lab_micro_instrument_profile WHERE tenant_id = @a",
        ["report-delivery-settings/{id}"] = "SELECT id FROM lab_report_delivery_setting WHERE tenant_id = @a",
        ["report-handover-acts/{id}"] = "SELECT id FROM lab_report_handover_act WHERE tenant_id = @a",
        ["report-designer/reports/{id}"] = "SELECT id FROM lab_report_definition WHERE tenant_id = @a",
        ["report-schedules/{id}"] = "SELECT id FROM lab_report_schedule WHERE tenant_id = @a",
        ["label-templates/{id}"] = "SELECT id FROM lab_label_template WHERE tenant_id = @a",
        ["documents/{id}"] = "SELECT id FROM lab_document WHERE tenant_id = @a",
        ["versions/{version:int}"] = "SELECT version_no::text FROM lab_document_version WHERE tenant_id = @a",
        ["plate-assays/protocols/{id}"] = "SELECT id FROM lab_assay_protocol WHERE tenant_id = @a",
        ["plate-assays/runs/{id}"] = "SELECT id FROM lab_plate_run WHERE tenant_id = @a",
        ["mail/cards/{id}"] = "SELECT id FROM lab_mail_card WHERE tenant_id = @a",
        ["attachments/{attachmentId}"] = "SELECT id FROM lab_mail_attachment WHERE tenant_id = @a",
        ["party-map/{id}"] = "SELECT id FROM lab_ehealth_party_map WHERE tenant_id = @a",
        ["discounts/{id}"] = "SELECT id FROM lab_discount WHERE tenant_id = @a",
        ["performer-acts/{id}"] = "SELECT id FROM lab_performer WHERE tenant_id = @a",
        ["backups/{id}"] = "SELECT id FROM lab_db_backup WHERE tenant_id = @a",
        ["requests/{id}"] = "SELECT id FROM lab_support_request WHERE tenant_id = @a",
        ["alerts/{id}"] = "SELECT id FROM lab_monitoring_alert WHERE tenant_id = @a",
        ["checks/{id}"] = "SELECT id FROM lab_fleet_check WHERE tenant_id = @a",
        ["terralab/reports/{id}"] = "SELECT id FROM lab_migration_run WHERE tenant_id = @a",
        ["support-bots/{channel}/{tenantId}"] = "SELECT id::text FROM tn_tenant WHERE id = @a",
        ["service-resources/rates/{id}"] = "SELECT id FROM lab_resource_rate WHERE tenant_id = @a",
        ["service-resources/{testCode}"] = "SELECT test_code FROM lab_service_resource WHERE tenant_id = @a",
        ["route-maps/{id}"] = "SELECT id FROM lab_route_map WHERE tenant_id = @a",
        ["route-exec/samples/{barcode}"] = "SELECT barcode FROM lab_order_sample WHERE tenant_id = @a",
        ["route-deviations/{id}"] = "SELECT id FROM lab_route_deviation WHERE tenant_id = @a",
        ["employees/{employeeId}"] = "SELECT e.id FROM org_employee e JOIN lab_employee_settings s ON s.employee_id = e.id WHERE e.tenant_id = @a",
        ["distribution/{orderId}"] = "SELECT id FROM lab_order WHERE tenant_id = @a AND mis_referral_id IS NOT NULL",
        ["queue/services/{id}"] = "SELECT id FROM lab_queue_service WHERE tenant_id = @a",
        ["rooms/{id}"] = "SELECT id FROM lab_queue_room WHERE tenant_id = @a",
        ["queue/tickets/{id}"] = "SELECT id FROM lab_queue_ticket WHERE tenant_id = @a",
        ["public/{tenantId:guid}"] = "SELECT id::text FROM tn_tenant WHERE id = @a",
        ["tickets/{accessCode}"] = "SELECT access_code FROM lab_queue_ticket WHERE tenant_id = @a",
        ["partner-keys/{id}"] = "SELECT id FROM lab_partner_access WHERE tenant_id = @a AND kind <> 'PATIENT_APP'",
        ["patient-app-keys/{id}"] = "SELECT id FROM lab_partner_access WHERE tenant_id = @a AND kind = 'PATIENT_APP'",
        ["patient-app-links/requests/{id}"] = "SELECT id FROM lab_patient_app_link_request WHERE tenant_id = @a",
        ["patient-app-links/{id}"] = "SELECT id FROM lab_patient_app_link WHERE tenant_id = @a",
        ["patient-app/orders/{id}"] = "SELECT id FROM lab_order WHERE tenant_id = @a",
        ["portal-links/{patientId}"] = "SELECT patient_id FROM lab_order WHERE tenant_id = @a",
        ["incoming/{id}"] = "SELECT order_id FROM lab_path_referral WHERE tenant_id = @a",
        ["pathology/cases/{id}"] = "SELECT order_id FROM lab_path_referral WHERE tenant_id = @a",
        ["pathology/slides/{id}"] = "SELECT id FROM lab_path_slide WHERE tenant_id = @a",
        ["slide-annotations/{id}"] = "SELECT id FROM lab_path_slide_annotation WHERE tenant_id = @a",
        ["pathology/snapshots/{id}"] = "SELECT id FROM lab_order_attachment WHERE tenant_id = @a AND kind = 'WSI_SNAPSHOT'",
        ["pathology/blocks/{id}"] = "SELECT id FROM lab_path_block WHERE tenant_id = @a",
        ["pathology/issues/{id}"] = "SELECT id FROM lab_path_issue WHERE tenant_id = @a",
        ["pathology/methods/{code}"] = "SELECT code FROM lab_stain_method WHERE tenant_id = @a AND code = 'ISO-PATH-M1'",
        ["pathology/send-outs/{id}"] = "SELECT id FROM lab_path_sendout WHERE tenant_id = @a",
        ["pathology/devices/{id}"] = "SELECT id FROM lab_path_device WHERE tenant_id = @a AND code = 'ISO-DEV'",
        ["archive/tasks/{id}"] = "SELECT id FROM lab_path_archive_task WHERE tenant_id = @a",
        ["icdo/{axis}/{code}"] = "SELECT code FROM dct_icdo WHERE tenant_id = @a AND axis = 'MORPH' AND code = '9999/9'",
        ["guide/scenarios/{id}"] = "SELECT id::text FROM guide.gd_scenario WHERE tenant_id = @a AND code = 'iso-guide.scenario'",
        ["guide/media/{id}"] = "SELECT id::text FROM guide.gd_media WHERE tenant_id = @a",
        ["guide/folders/{id}"] = "SELECT id::text FROM guide.gd_folder WHERE tenant_id = @a AND code = 'iso-guide.folder'",
        ["guide/sets/{id}"] = "SELECT id::text FROM guide.gd_set WHERE tenant_id = @a AND code = 'iso-guide.set'",
        ["guide/anchors/{id}"] = "SELECT id::text FROM guide.gd_anchor WHERE tenant_id = @a AND code = 'iso-guide.anchor'",
        ["guide/anchor-reports/{id}"] = "SELECT id::text FROM guide.gd_anchor_report WHERE tenant_id = @a",
        ["shifts/{id}"] = "SELECT id FROM lab_duty_shift WHERE tenant_id = @a",
        ["registration-journals/{id}"] = "SELECT id FROM lab_reg_journal WHERE tenant_id = @a",
        ["registration-journal-entries/{id}"] = "SELECT id FROM lab_reg_entry WHERE tenant_id = @a",
        ["reg-entries/{id}"] = "SELECT id FROM lab_reg_entry WHERE tenant_id = @a",
        ["analyzer-services/{key}"] ="SELECT i.code FROM lab_ehealth_intervention i JOIN lab_intervention_map m ON m.intervention_id = i.id AND m.tenant_id = i.tenant_id WHERE i.tenant_id = @a AND m.is_active",
        ["organizations/{id}"] = "SELECT id::text FROM tn_tenant WHERE id = @a"
    };

    private static readonly Dictionary<string, string> FixedParameters = new() { ["package/{version}"] = "9.9.9", ["{version}/{fileName}"] = "MedLink.LabConnector-9.9.9.zip", ["profiles/{code}"] = "STANDARD", ["by-analyzer/{analyzerId}"] = "none", ["by-service/{serviceCode}"] = "GLU", ["reports/{type}"] = "workload", ["channels/{channel}"] = "EMAIL", ["presentations/{code}"] = "overview", ["guide/apps/{appCode}"] = "iso-guide", ["presentations/{code}/{kind}"] = "video", ["preferences/{key}"] = "iso.pref", ["icdo/{axis}"] = "MORPH", ["cost-norms/{testCode}"] = "GLU", ["forms/{kind}"] = "referral", ["medlink/patients/{cardId}"] = "0a11ce00-0000-4000-8000-0000000000c9", ["recycle-bin/{entity}"] = "units", ["bots/{channel}"] = "TELEGRAM", ["support-bots/{channel}"] = "telegram", ["tiles/{level:int}"] = "0", ["{level:int}/{tile}"] = "0_0.jpg", ["messengers/{channel}"] = "TELEGRAM", ["my-messengers/{channel}"] = "TELEGRAM", ["templates/{code}"] = "RESULT_READY", ["templates/{code}/{kind}"] = "EMAIL", ["deliveries/{kind}"] = "WEBHOOK", ["r4/{type}"] = "Specimen", ["connector-installers/{id}"] = "none" };

    private static readonly HashSet<string> SharedSystemDictionaries = new() { "biomaterials", "tube-types", "method-types", "analyzer-types", "organisms", "antibiotics" };

    private static readonly Dictionary<string, string> DictionarySources = new()
    {
        ["tests"] = "SELECT id FROM lab_test_definition WHERE tenant_id = @a",
        ["profiles"] = "SELECT id FROM lab_test_profile WHERE tenant_id = @a",
        ["reflex-rules"] = "SELECT id FROM lab_reflex_rule WHERE tenant_id = @a",
        ["eucast-breakpoints"] = "SELECT id FROM lab_eucast_breakpoint WHERE tenant_id = @a",
        ["departments"] = "SELECT id FROM tn_division WHERE tenant_id = @a",
        ["employees"] = "SELECT id FROM org_employee WHERE tenant_id = @a",
        ["units"] = "SELECT id::text FROM lab_unit WHERE tenant_id = @a",
        ["unit-conversions"] = "SELECT id FROM lab_unit_conversion WHERE tenant_id = @a",
        ["age-groups"] = "SELECT id::text FROM lab_age_group WHERE tenant_id = @a",
        ["rejection-reasons"] = "SELECT id::text FROM lab_rejection_reason WHERE tenant_id = @a",
        ["cancel-reasons"] = "SELECT id::text FROM lab_cancel_reason WHERE tenant_id = @a",
        ["test-synonyms"] = "SELECT id FROM lab_test_synonym WHERE tenant_id = @a",
        ["work-calendar"] = "SELECT id FROM lab_work_calendar WHERE tenant_id = @a",
        ["reagent-items"] = "SELECT id FROM lab_reagent_item WHERE tenant_id = @a",
        ["path-methods"] = "SELECT id FROM lab_stain_method WHERE tenant_id = @a AND code = 'ISO-PATH-M1'",
        ["path-material-types"] = "SELECT id FROM lab_path_material_type WHERE tenant_id = @a",
        ["path-fixatives"] = "SELECT id FROM lab_fixative WHERE tenant_id = @a",
        ["path-reject-reasons"] = "SELECT id FROM lab_path_reject_reason WHERE tenant_id = @a",
        ["path-templates"] = "SELECT id FROM lab_path_template WHERE tenant_id = @a",
        ["path-rooms"] = "SELECT id FROM lab_path_storage_room WHERE tenant_id = @a",
        ["path-ihc-rules"] = "SELECT id FROM lab_ihc_reflex_rule WHERE tenant_id = @a",
        ["path-cytology"] = "SELECT id FROM lab_path_cyto_item WHERE tenant_id = @a",
        ["path-prices"] = "SELECT id FROM lab_path_price WHERE tenant_id = @a"
    };

    private static readonly Regex Parameter = new(@"\{(?<name>[^}:]+)[^}]*\}", RegexOptions.Compiled);

    private readonly LisApiFactory _f;
    public TenantIsolationTests(LisApiFactory f) => _f = f;

    private static string Key(RouteEndpoint e, string method) => $"{method} {e.RoutePattern.RawText!.TrimStart('/')}";

    private List<string> ApiEndpoints() => _f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? Array.Empty<string>()).Select(m => Key(e, m)))
        .Distinct().OrderBy(k => k).ToList();

    [Fact]
    public void Every_endpoint_has_an_isolation_case()
    {
        var actual = ApiEndpoints();
        var uncovered = actual.Except(Endpoints).ToList();
        var stale = Endpoints.Except(actual).ToList();
        Assert.True(uncovered.Count == 0, "Немає кейсу ізоляції: " + string.Join("; ", uncovered));
        Assert.True(stale.Count == 0, "Кейс без ендпоінта: " + string.Join("; ", stale));
        Assert.Equal(Endpoints.Length, Endpoints.Distinct().Count());
    }

    [Fact]
    public async Task Context_reports_the_active_organization_of_the_selected_profile()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var meB = JsonNode.Parse(await (await adminB.GetAsync("/api/v1/lab/context/me")).Content.ReadAsStringAsync())!;
        Assert.Equal(tenantB.TenantId, meB["organization"]!["id"]!.GetValue<string>());
        Assert.StartsWith("Тестова організація", meB["organization"]!["name"]!.GetValue<string>());
        var meA = JsonNode.Parse(await (await _f.As(DemoDataSeeder.Admin).GetAsync("/api/v1/lab/context/me")).Content.ReadAsStringAsync())!;
        Assert.Equal(TenantA, meA["organization"]!["id"]!.GetValue<string>());
    }

    private async Task<NpgsqlConnection> OwnerAsync()
    {
        var connection = new NpgsqlConnection(_f.OwnerConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private async Task<string?> ScalarAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql + " ORDER BY 1 LIMIT 1", connection);
        command.Parameters.AddWithValue("a", Guid.Parse(TenantA));
        return (await command.ExecuteScalarAsync())?.ToString();
    }

    private async Task<List<string>> ColumnAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("a", Guid.Parse(TenantA));
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync()) if (!reader.IsDBNull(0)) values.Add(reader.GetValue(0).ToString()!);
        return values;
    }

    private async Task<List<string>> ScopedTablesAsync(NpgsqlConnection connection) => await ColumnAsync(connection, """
        SELECT c.table_name FROM information_schema.columns c JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name
        WHERE c.table_schema = 'public' AND c.column_name = 'tenant_id' AND t.table_type = 'BASE TABLE' ORDER BY 1
        """);

    private async Task<Dictionary<string, string>> FingerprintAsync(NpgsqlConnection connection, List<string> tables)
    {
        var result = new Dictionary<string, string>();
        foreach (var table in tables)
            result[table] = (await ScalarAsync(connection, $"SELECT count(*)::text || ':' || coalesce(md5(string_agg(md5(t::text), '' ORDER BY md5(t::text))), '') FROM {table} t WHERE t.tenant_id = @a"))!;
        return result;
    }

    private async Task<HashSet<string>> MarkersAsync(NpgsqlConnection connection, List<string> tables)
    {
        var markers = new HashSet<string> { TenantA };
        foreach (var table in tables)
        {
            var key = (await ColumnAsync(connection, $"SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = '{table}' AND column_name IN ('id', 'department_id', 'employee_id') ORDER BY CASE column_name WHEN 'id' THEN 0 ELSE 1 END LIMIT 1")).FirstOrDefault();
            if (key == null) continue;
            markers.UnionWith((await ColumnAsync(connection, $"SELECT {key}::text FROM {table} WHERE tenant_id = @a")).Where(v => Guid.TryParse(v, out _)));
        }
        markers.UnionWith((await ColumnAsync(connection, "SELECT caption FROM ord_patient WHERE tenant_id = @a AND caption IS NOT NULL")).Where(c => c.Trim().Length > 5).Select(c => c.Trim()));
        return markers;
    }

    private sealed record Call(string Endpoint, string Method, string UrlA, string UrlRandom, bool HasObject, HashSet<string> Sent);

    private static string RandomFor(string value) => int.TryParse(value, out _) ? "987654" : Guid.TryParse(value, out _) ? Guid.NewGuid().ToString() : "ZZ" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();

    private async Task<List<Call>> CallsAsync(NpgsqlConnection connection, List<string> missing)
    {
        var calls = new List<Call>();
        foreach (var endpoint in Endpoints)
        {
            var method = endpoint[..endpoint.IndexOf(' ')];
            var template = endpoint[(endpoint.IndexOf(' ') + 1)..];
            IEnumerable<string?> names = template.Contains("{name}") ? DictionaryService.Names.Where(n => !SharedSystemDictionaries.Contains(n)) : new string?[] { null };
            foreach (var dictionary in names)
            {
                var urlA = template;
                var urlRandom = template;
                var sent = new HashSet<string>();
                var hasObject = false;
                foreach (Match m in Parameter.Matches(template))
                {
                    var name = m.Groups["name"].Value;
                    string? value;
                    var objectParameter = true;
                    if (name == "name") { value = dictionary; objectParameter = false; }
                    else if (dictionary != null && name == "id") value = await ScalarAsync(connection, DictionarySources[dictionary!]);
                    else
                    {
                        var before = template[..m.Index].TrimEnd('/').Split('/');
                        var candidates = new[] { string.Join('/', before.TakeLast(3)) + "/" + m.Value, string.Join('/', before.TakeLast(2)) + "/" + m.Value, before.Last() + "/" + m.Value };
                        var fixedKey = candidates.FirstOrDefault(c => template.Contains(c) && FixedParameters.ContainsKey(c));
                        if (fixedKey != null) { value = FixedParameters[fixedKey]; objectParameter = false; }
                        else
                        {
                            var source = candidates.Select(c => template.Contains(c) && ParameterSources.TryGetValue(c, out var sql) ? sql : null).FirstOrDefault(s => s != null);
                            if (source == null) { missing.Add($"{endpoint}: no source for {m.Value}"); value = null; }
                            else value = await ScalarAsync(connection, source);
                        }
                    }
                    if (value == null) { missing.Add($"{endpoint}: tenant A has no row for {m.Value} {dictionary}"); continue; }
                    var random = objectParameter ? RandomFor(value) : value;
                    urlA = urlA.Replace(m.Value, Uri.EscapeDataString(value));
                    urlRandom = urlRandom.Replace(m.Value, Uri.EscapeDataString(random));
                    if (objectParameter) { hasObject = true; sent.Add(value); }
                }
                calls.Add(new Call(endpoint + (dictionary == null ? "" : $" [{dictionary}]"), method, "/" + urlA, "/" + urlRandom, hasObject, sent));
            }
        }
        return calls.OrderBy(c => c.Endpoint.StartsWith("GET api/Account/logout") ? 2 : c.Endpoint.Contains("api/Account/") ? 1 : 0).ToList();
    }

    private static async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpClient client, string method, string url)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (method is "POST" or "PUT" or "PATCH") request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        try
        {
            using var response = await client.SendAsync(request);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }
        catch (TaskCanceledException e)
        {
            throw new TimeoutException($"{method} {url}: немає відповіді за {client.Timeout}", e);
        }
    }

    private static bool IsNotFoundOrEmpty(HttpStatusCode status, string body)
    {
        if (status == HttpStatusCode.NotFound) return true;
        var json = string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);
        if (status == HttpStatusCode.BadRequest) return json?["status"]?.GetValue<int>() == 404;
        return status == HttpStatusCode.OK && (json is JsonArray { Count: 0 } || (json is JsonObject page && page["items"] is JsonArray { Count: 0 }));
    }

    private async Task<HttpClient> ClinicPartnerOfAsync(HttpClient admin, string tenantId)
    {
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(tenantId, async () =>
            {
                db.Payers.Add(new LabPayer { Code = "ISO-CLINIC-B", Name = "Клініка ізоляції Б", Kind = PayerKinds.Clinic });
                await db.SaveChangesAsync();
            });
        }
        var issued = JsonNode.Parse(await (await admin.PostAsJsonAsync("/api/v1/lab/partner-keys", new { kind = "CLINIC", subjectId = "ISO-CLINIC-B" })).Content.ReadAsStringAsync())!;
        var partner = _f.CreateClient();
        partner.DefaultRequestHeaders.Add(PartnerPortalService.Header, issued["key"]!.GetValue<string>());
        return partner;
    }

    private async Task<HttpClient> ConnectorOfAsync(HttpClient admin)
    {
        var created = JsonNode.Parse(await (await admin.PostAsJsonAsync("/api/v1/lab/connectors", new { name = "Коннектор ізоляції", pollIntervalSec = 30, heartbeatIntervalSec = 30 })).Content.ReadAsStringAsync())!;
        var registered = JsonNode.Parse(await (await _f.CreateClient().PostAsJsonAsync("/api/v1/lab/connector/register", new { installKey = created["installKey"]!.GetValue<string>(), hostName = "ISO-B", osDescription = "Windows 11", version = "4.0.0" })).Content.ReadAsStringAsync())!;
        var connector = _f.CreateClient();
        connector.DefaultRequestHeaders.Add("X-MedLink-ApiKey", registered["apiKey"]!.GetValue<string>());
        return connector;
    }

    private async Task EnsureTenantAObjectsAsync()
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(TenantA, async () =>
        {
            var orderTest = await db.OrderTests.Include(t => t.Order).FirstAsync(t => t.SampleId != null);
            var analyzer = await db.Analyzers.FirstAsync();
            var performer = await db.Performers.FirstAsync();
            var payer = await db.Payers.FirstAsync();
            if (!await db.Batches.AnyAsync()) db.Batches.Add(new LabWorklistBatch { BatchCode = "WL-ISO-001", AnalyzerId = analyzer.Id, Items = new() { orderTest.Id } });
            if (!await db.UnmatchedResults.AnyAsync()) db.UnmatchedResults.Add(new LabUnmatchedResult { AnalyzerId = analyzer.Id, Barcode = "99999999", AnalyzerCode = "K", Value = "4.1", Reason = "Штрихкод не знайдено" });
            if (!await db.AnalyzerMessages.AnyAsync()) db.AnalyzerMessages.Add(new LabAnalyzerMessage { AnalyzerId = analyzer.Id, RawText = "H|\\^&", ParsedOk = true });
            if (!await db.SendOuts.AnyAsync())
            {
                var sendOut = new LabSendOut { Number = "SO-ISO-001", PerformerId = performer.Id };
                sendOut.Items.Add(new LabSendOutItem { SendOutId = sendOut.Id, OrderTestId = orderTest.Id, SampleId = orderTest.SampleId });
                db.SendOuts.Add(sendOut);
            }
            if (!await db.Attachments.AnyAsync()) db.Attachments.Add(new LabOrderAttachment { OrderId = orderTest.OrderId, FileName = "iso.pdf", Content = Encoding.ASCII.GetBytes("%PDF-1.4"), SizeBytes = 8, Sha256 = new string('0', 64) });
            if (!await db.Invoices.AnyAsync()) db.Invoices.Add(new LabInvoice { Number = "INV-ISO-001", PayerId = payer.Id, OrderId = orderTest.OrderId, Amount = 1 });
            if (!await db.OrderFavorites.AnyAsync()) db.OrderFavorites.Add(new LabOrderFavorite { EmployeeId = DemoDataSeeder.Admin, Name = "Ізоляція" });
            if (!await db.StageEvents.AnyAsync()) db.StageEvents.Add(new LabSampleStageEvent { SampleId = orderTest.SampleId!, StageCode = "CENTRIFUGE" });
            // Довідники-службові (пакет 3.9): видалена одиниця в кошику організації A
            if (!await db.Units.AnyAsync(u => u.RecordState == RecordStates.Deleted))
                db.Units.Add(new LabUnit { Id = await db.NextIdentityIdAsync("lab_unit"), Code = "ISO_BIN", Name = "ізоляція/кошик", RecordState = RecordStates.Deleted, IsActive = false });
            await db.SaveChangesAsync();
            if (await db.Units.CountAsync() < 2)
            {
                db.Units.Add(new LabUnit { Id = await db.NextIdentityIdAsync("lab_unit"), Code = "ISO_FROM", Name = "ізоляція/з" });
                db.Units.Add(new LabUnit { Id = await db.NextIdentityIdAsync("lab_unit"), Code = "ISO_TO", Name = "ізоляція/до" });
                await db.SaveChangesAsync();
            }
            var units = await db.Units.OrderBy(u => u.Id).Take(2).Select(u => u.Id).ToListAsync();
            if (!await db.UnitConversions.AnyAsync()) db.UnitConversions.Add(new LabUnitConversion { TestCode = orderTest.TestCode, FromUnitId = units[0], ToUnitId = units[1], Factor = 2, Note = "Ізоляція" });
            if (!await db.AgeGroups.AnyAsync()) db.AgeGroups.Add(new LabAgeGroup { Id = await db.NextIdentityIdAsync("lab_age_group"), Code = "ISO_ADULT", Name = "Ізоляція, дорослі", AgeFrom = 18, AgeTo = 120 });
            if (!await db.RejectionReasons.AnyAsync()) db.RejectionReasons.Add(new LabRejectionReason { Id = await db.NextIdentityIdAsync("lab_rejection_reason"), Code = "ISO_HEMOLYSIS", Name = "Ізоляція, гемоліз", Category = "SAMPLE_QUALITY" });
            if (!await db.CancelReasons.AnyAsync()) db.CancelReasons.Add(new LabCancelReason { Id = await db.NextIdentityIdAsync("lab_cancel_reason"), Code = "ISO_REFUSED", Name = "Ізоляція, відмова", Category = "PATIENT" });
            if (!await db.TestSynonyms.AnyAsync()) db.TestSynonyms.Add(new LabTestSynonym { TestCode = orderTest.TestCode, Synonym = "Ізоляційний синонім" });
            if (!await db.WorkCalendar.AnyAsync()) db.WorkCalendar.Add(new LabWorkCalendarDay { Day = new DateTime(2036, 1, 1, 0, 0, 0, DateTimeKind.Utc), Kind = "HOLIDAY", Name = "Ізоляція, свято" });
            if (!await db.ReagentItems.AnyAsync()) db.ReagentItems.Add(new LabReagentItem { Code = "ISO_RGT", Name = "Ізоляція, реагент", TestCode = orderTest.TestCode });
            if (!await db.Calibrations.AnyAsync(c => c.RecordState == RecordStates.Active))
                db.Calibrations.Add(new LabCalibration { AnalyzerId = analyzer.Id, TestCode = orderTest.TestCode, CalibratorLot = "ISO-CAL-1", CalibratorName = "Ізоляція, калібратор", PerformedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), ValidUntil = new DateTime(2036, 1, 1, 0, 0, 0, DateTimeKind.Utc), NextDueAt = new DateTime(2036, 1, 1, 0, 0, 0, DateTimeKind.Utc), Comment = "Ізоляція, калібрування" });
            if (!await db.Sops.AnyAsync(s => s.TargetKind == "SCREEN")) db.Sops.Add(new LabSop { Code = "ISO-SOP-1", Title = "Ізоляція, СОП", Version = "1.0", Status = "ACTIVE", TargetKind = "SCREEN", TargetCode = "iso-screen", EffectiveFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
            if (!await db.ReagentConsumptions.AnyAsync(c => c.OrderTestId != null)) db.ReagentConsumptions.Add(new LabReagentConsumption { LotId = await db.ReagentLots.Select(l => l.Id).FirstAsync(), OrderTestId = orderTest.Id, TestCode = orderTest.TestCode, Units = 1, Kind = "AUTO" });
            if (!await db.OrderConsents.AnyAsync()) db.OrderConsents.Add(new LabOrderConsent { OrderId = orderTest.OrderId, RecipientKind = ConsentRecipients.Clinic, RecipientName = "Ізоляція, клініка" });
            if (!await db.CountingTemplates.AnyAsync()) db.CountingTemplates.Add(new LabCountingTemplate { Code = "ISO-CNT", Name = "Ізоляція, шаблон підрахунку" });
            if (!await db.CriticalValues.AnyAsync()) db.CriticalValues.Add(new LabCriticalValue { TestCode = orderTest.TestCode, CritLow = 1, CritHigh = 30 });
            if (!await db.InterpretationTemplates.AnyAsync()) db.InterpretationTemplates.Add(new LabInterpretationTemplate { TestCode = orderTest.TestCode, Title = "Ізоляція, інтерпретація", Text = "Ізоляція, текст інтерпретації" });
            if (!await db.ResultDictionary.AnyAsync()) db.ResultDictionary.Add(new LabResultDictionaryItem { TestCode = orderTest.TestCode, ShortCode = "ISO", Value = "Ізоляція, значення" });
            if (!await db.Competencies.AnyAsync())db.Competencies.Add(new LabStaffCompetency { EmployeeId = DemoDataSeeder.Technician, Kind = "TEST", TargetCode = orderTest.TestCode, Note = "Ізоляція, допуск" });
            if (!await db.OrderItems.AnyAsync())
            {
                orderTest.Order!.MisReferralId ??= "0c250000-0000-4000-8000-0000000002f1";
                orderTest.Order.DistributionStatus = "PROPOSED";
                db.OrderItems.Add(new LabOrderItem { OrderId = orderTest.OrderId, InterventionCode = "ISO-IV-1", InterventionName = "Ізоляція, позиція направлення", DisplayOrder = 1 });
            }
            if (!await db.EhealthOutbox.AnyAsync()) db.EhealthOutbox.Add(new EheOutbox { Kind = EhealthOutboxKinds.SubmitDr, EntityId = orderTest.OrderId, OrderId = orderTest.OrderId, IdempotencyKey = "ISO-SUBMIT-1", Status = EhealthOutboxStatuses.Failed, LastError = "Ізоляція" });
            if (!await db.ConclusionTemplates.AnyAsync(t => t.RecordState == RecordStates.Active)) db.ConclusionTemplates.Add(new LabConclusionTemplate { Code = "ISO-TPL-1", Name = "Ізоляція, шаблон висновку", Text = "Ізоляція, текст висновку" });
            if (!await db.Preauths.AnyAsync())
            {
                var preauth = new LabPreauth { Number = "PA-ISO-00001", PayerId = payer.Id, PatientId = orderTest.Order!.PatientId, Note = "Ізоляція, погодження страхової" };
                db.Preauths.Add(preauth);
                db.PreauthItems.Add(new LabPreauthItem { PreauthId = preauth.Id, TestId = orderTest.TestId, Code = orderTest.TestCode, Name = "Ізоляція, послуга погодження", Amount = 1 });
            }
            if (!await db.FiscalReceipts.AnyAsync())
            {
                var register = new LabCashRegister { Code = "ISO-K1", Name = "Ізоляція, каса", FiscalMode = "PRRO", FiscalNumber = "4000999000" };
                var shift = new LabCashShift { RegisterId = register.Id, Number = "SH-ISO-K1-0001", Note = "Ізоляція, зміна" };
                var payment = new LabPayment { OrderId = orderTest.OrderId, Amount = 1, Method = "CASH", ReceiptNumber = "Q-ISO-00001", ShiftId = shift.Id, RegisterId = register.Id };
                db.CashRegisters.Add(register);
                db.CashShifts.Add(shift);
                db.Payments.Add(payment);
                db.FiscalReceipts.Add(new LabFiscalReceipt { PaymentId = payment.Id, RegisterId = register.Id, ShiftId = shift.Id, Amount = 1, Status = "FAILED", ErrorText = "Ізоляція, збій", RequestJson = "{}" });
            }
            if (!await db.PerformerInvoices.AnyAsync())
            {
                var performerInvoice = new LabPerformerInvoice { PerformerId = performer.Id, Number = "PI-ISO-0001", Amount = 1, Status = "DISPUTED", Difference = 1, Note = "Ізоляція, рахунок виконавця" };
                db.PerformerInvoices.Add(performerInvoice);
                db.PerformerInvoiceLines.Add(new LabPerformerInvoiceLine { InvoiceId = performerInvoice.Id, ExternalOrderNumber = "ISO-EXT-1", Description = "Ізоляція, рядок рахунку", Amount = 1, MatchStatus = "NOT_IN_REGISTRY" });
            }
            if (!await db.FinanceExports.AnyAsync()) db.FinanceExports.Add(new LabFinanceExport { Number = "FX-ISO-0001", PeriodFrom = new DateTime(2036, 1, 1, 0, 0, 0, DateTimeKind.Utc), PeriodTo = new DateTime(2036, 1, 1, 0, 0, 0, DateTimeKind.Utc), Note = "Ізоляція, пакет" });
            if (!await db.ReportArchive.AnyAsync()) db.ReportArchive.Add(new LabReportArchive { OrderId = await db.Orders.OrderBy(o => o.Id).Select(o => o.Id).FirstAsync(), VersionNo = 1, Kind = "ISSUED", Language = "uk", Variant = "final", ContentHash = new string('0', 64), Html = "<html><body>Ізоляція, бланк</body></html>" });
            if (!await db.Notifications.AnyAsync()) db.Notifications.Add(new LabPatientNotification { PatientId = orderTest.Order!.PatientId, OrderId = orderTest.OrderId, Channel = "EMAIL", Payload = "/portal/iso", Status = "FAILED", TemplateCode = "RESULT_READY", IdempotencyKey = "ISO-NOTIFY-1", LastError = "Ізоляція, сповіщення" });
            if (!await db.CriticalAlerts.AnyAsync()) db.CriticalAlerts.Add(new LabCriticalAlert { ResultId = "iso-critical-result", OrderTestId = orderTest.Id, OrderId = orderTest.OrderId, PatientId = orderTest.Order!.PatientId, TestCode = orderTest.TestCode, Flag = "CRIT_HIGH", Status = "OPEN", EscalateAt = new DateTime(2036, 1, 1, 0, 0, 0, DateTimeKind.Utc), Note = "Ізоляція, критичний результат" });
            if (!await db.ReportTemplates.AnyAsync()) db.ReportTemplates.Add(new LabReportTemplate { Variant = "final", Version = 1, Name = "Ізоляція, шаблон бланка" });
            if (!await db.CourierRoutes.AnyAsync()) db.CourierRoutes.Add(new LabCourierRoute { Code = "ISO-R1", Name = "Ізоляція, маршрут кур'єра", CourierName = "Ізоляція, кур'єр" });
            if (!await db.ContainerItems.AnyAsync())
            {
                var divisions = await db.Divisions.OrderBy(d => d.Code).Select(d => d.Id).Take(2).ToListAsync();
                var containerType = new LabTransportContainerType { Code = "ISO-TB", Name = "Ізоляція, термобокс", Capacity = 4, TempMinC = 2, TempMaxC = 8, IsReusable = true };
                var container = new LabTransportContainer { Barcode = "TC90000001", TypeId = containerType.Id, Status = "PACKING", OriginDepartmentId = divisions[0], DestinationDepartmentId = divisions[1], Notes = "Ізоляція, контейнер" };
                db.ContainerTypes.Add(containerType);
                db.TransportContainers.Add(container);
                db.ContainerItems.Add(new LabTransportContainerItem { ContainerId = container.Id, SampleId = orderTest.SampleId!, Barcode = "ISO-TUBE-1", Position = 1 });
                db.ContainerEvents.Add(new LabTransportContainerEvent { ContainerId = container.Id, EventType = "CREATED", Details = "Ізоляція, подія" });
            }
            if (!await db.EhealthSignSessions.AnyAsync()) db.EhealthSignSessions.Add(new LabEhealthSignSession { KeySource = "DIIA", Signer = "MOCK", EmployeeId = DemoDataSeeder.Doctor, ProviderSessionId = "iso-session-1", State = EhealthSignSessionStates.AwaitingUser });
            if (!await db.MisEvents.AnyAsync()) db.MisEvents.Add(new LabMisEventLog { OrderId = orderTest.OrderId, MisReferralId = orderTest.Order!.MisReferralId, Event = MisEvents.Received, Payload = "{\"orderNumber\":\"ISO\"}", Status = "FAILED", LastError = "Ізоляція" });
            if (!await db.QueueTickets.AnyAsync())
            {
                var queueService = new LabQueueService { Code = "IQ", Name = "Ізоляція, послуга черги", Kind = "BLOOD", SlaMinutes = 15 };
                var queueRoom = new LabQueueRoom { Code = "ISO-ROOM-1", Name = "Ізоляція, кабінет черги", ServiceCodes = "IQ" };
                db.QueueServices.Add(queueService);
                db.QueueRooms.Add(queueRoom);
                db.QueueTickets.Add(new LabQueueTicket { ServiceId = queueService.Id, ServiceCode = "IQ", QueueDay = "2036-01-01", Seq = 1, Number = "IQ-001", AccessCode = "isoaccesscode000000000001", OrderId = orderTest.OrderId, PatientId = orderTest.Order!.PatientId, Note = "Ізоляція, талон" });
            }
            if (!await db.PartnerAccesses.AnyAsync())
                db.PartnerAccesses.Add(new LabPartnerAccess { Kind = "DOCTOR", SubjectId = DemoDataSeeder.Doctor, SubjectName = "Ізоляція, лікар порталу", KeyHash = new string('a', 64), KeyHint = "ISOA", ExpiresAt = new DateTime(2036, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
            if (!await db.PatientAppLinks.AnyAsync())
            {
                var appIntegration = Guid.NewGuid().ToString();
                db.PartnerAccesses.Add(new LabPartnerAccess { Kind = PartnerKinds.PatientApp, SubjectId = appIntegration, SubjectName = "Ізоляція, шлюз застосунку пацієнта", KeyHash = new string('b', 64), KeyHint = "ISOB", ExpiresAt = new DateTime(2036, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
                db.PatientAppLinks.Add(new LabPatientAppLink { IntegrationId = appIntegration, ExternalProfile = "iso-profile-1", PatientId = orderTest.Order!.PatientId, ConsentConfirmed = true, ConsentAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
                db.PatientAppLinkRequests.Add(new LabPatientAppLinkRequest { IntegrationId = appIntegration, ExternalProfile = "iso-profile-2", InnMasked = "******4321", CandidatePatientIds = "[]" });
            }
            if (!await db.PathBlocks.AnyAsync(b => b.Barcode == "PB90000001"))
            {
                var pathOrder = new LabOrder { OrderNumber = "ISO-PATH-0001", PatientId = orderTest.Order!.PatientId, LabDepartment = LabDepartments.Pathology, PathologyKind = PathKinds.Biopsy, MisReferralId = "0c290000-0000-4000-8000-000000000001", ReferralType = ReferralTypes.Internal };
                db.Orders.Add(pathOrder);
                db.PathReferrals.Add(new LabPathReferral { OrderId = pathOrder.Id, ReferringDoctor = "Ізоляція, направник ПГД", ClinicalData = "Ізоляція, клінічні дані ПГД" });
                var pathObject = new LabPathObject { OrderId = pathOrder.Id, Mark = "1", Description = "Ізоляція, контейнер ПГД", Barcode = "PO90000001" };
                var pathBlock = new LabPathBlock { ObjectId = pathObject.Id, OrderId = pathOrder.Id, Code = "A1", Barcode = "PB90000001" };
                db.PathObjects.Add(pathObject);
                db.PathBlocks.Add(pathBlock);
                var pathSlide = new LabPathSlide { BlockId = pathBlock.Id, OrderId = pathOrder.Id, Code = "A1-1", Barcode = "PS90000001" };
                db.PathSlides.Add(pathSlide);
                db.PathSlideAnnotations.Add(new LabPathSlideAnnotation { SlideId = pathSlide.Id, OrderId = pathOrder.Id, Kind = SlideAnnotationKinds.Text, Points = "[[1,1]]", Label = "Ізоляція, анотація скельця" });
                db.Attachments.Add(new LabOrderAttachment { OrderId = pathOrder.Id, SlideId = pathSlide.Id, Kind = "WSI_SNAPSHOT", FileName = "iso-snapshot.png", ContentType = "image/png", Content = new byte[] { 1 }, SizeBytes = 1, VisibleToPatient = false });
            }
            // Преаналітика-хвиля: по одному рядку на кожну нову таблицю.
            var isoDivision = await db.Divisions.FirstAsync();
            if (!await db.CollectionPointProfiles.AnyAsync()) db.CollectionPointProfiles.Add(new LabCollectionPointProfile { DivisionId = isoDivision.Id, Notes = "Ізоляція, профіль пункту" });
            if (!await db.ReserveBarcodeRanges.AnyAsync()) db.ReserveBarcodeRanges.Add(new LabReserveBarcodeRange { DivisionId = isoDivision.Id, Prefix = "ISO", RangeFrom = 1, RangeTo = 10 });
            if (!await db.DowntimeIncidents.AnyAsync()) db.DowntimeIncidents.Add(new LabDowntimeIncident { StartedAt = DateTime.UtcNow.AddHours(-2), Reason = "Ізоляція, простій" });
            if (!await db.WorkRacks.AnyAsync()) db.WorkRacks.Add(new LabWorkRack { Code = "ISO-WR", Name = "Ізоляція, робочий штатив" });
            if (!await db.OfflineSyncs.AnyAsync()) db.OfflineSyncs.Add(new LabOfflineSync { ClientId = "iso-client-1", Status = OfflineSyncStatuses.Conflict, ConflictCode = "OTHER", Message = "Ізоляція, конфлікт" });
            if (!await db.RetentionPolicies.AnyAsync()) db.RetentionPolicies.Add(new LabSampleRetentionPolicy { RetentionDays = 30, Note = "Ізоляція, політика" });
            if (!await db.DisposalActs.AnyAsync()) db.DisposalActs.Add(new LabSampleDisposalAct { Number = "АУ-ISO-1", Note = "Ізоляція, акт" });
            await db.SaveChangesAsync();
            if (!await db.PathIssues.AnyAsync())
            {
                var issuedBlock = await db.PathBlocks.FirstAsync(b => b.Barcode == "PB90000001");
                db.PathIssues.Add(new LabPathIssue { BlockId = issuedBlock.Id, OrderId = issuedBlock.OrderId, Recipient = "Ізоляція, отримувач блока", Purpose = "Консультація", Document = "Ізоляція, акт" });
                db.PathDispatches.Add(new LabPathDispatch { OrderId = issuedBlock.OrderId, ReportId = issuedBlock.Id, Address = "iso-dispatch@example.org" });
            }
            if (!await db.PathSendOuts.AnyAsync())
            {
                var sentBlock = await db.PathBlocks.FirstAsync(b => b.Barcode == "PB90000001");
                db.PathSendOuts.Add(new LabPathSendOut { OrderId = sentBlock.OrderId, BlockId = sentBlock.Id, PerformerId = performer.Id, Purpose = "Ізоляція, направлення блока" });
            }
            if (!await db.PathArchiveTasks.AnyAsync())
            {
                var issue = await db.PathIssues.FirstAsync();
                db.PathArchiveTasks.Add(new LabPathArchiveTask { IssueId = issue.Id, BlockId = issue.BlockId, OrderId = issue.OrderId, Text = "Ізоляція, задача завідувача архіву" });
            }
            if (!await db.Icdo.AnyAsync(i => i.Axis == "MORPH" && i.Code == "9999/9")) db.Icdo.Add(new LabIcdo { Axis = "MORPH", Code = "9999/9", Name = "Ізоляція, код МКХ-О" });
            if (!await db.PathDevices.AnyAsync(d => d.Code == "ISO-DEV")) db.PathDevices.Add(new LabPathDevice { Code = "ISO-DEV", Name = "Ізоляція, пристрій", Kind = "PROCESSOR" });
            if (!await db.StainMethods.AnyAsync(m => m.Code == "ISO-PATH-M1")) db.StainMethods.Add(new LabStainMethod { Code = "ISO-PATH-M1", Name = "Ізоляція, методика", Price = 1 });
            if (!await db.PathMaterialTypes.AnyAsync(m => m.Code == "ISO-MT")) db.PathMaterialTypes.Add(new LabPathMaterialType { Code = "ISO-MT", Name = "Ізоляція, тип матеріалу", SlaDays = 5, ServiceGroup = "ISO-SG" });
            if (!await db.Fixatives.AnyAsync(f => f.Name == "Ізоляція, фіксатор")) db.Fixatives.Add(new LabFixative { Name = "Ізоляція, фіксатор", MinHours = 6, MaxHours = 72 });
            if (!await db.PathRejectReasons.AnyAsync(r => r.Code == "ISO-RR")) db.PathRejectReasons.Add(new LabPathRejectReason { Code = "ISO-RR", Name = "Ізоляція, причина відмови" });
            if (!await db.PathTemplates.AnyAsync(t => t.Name == "Ізоляція, шаблон")) db.PathTemplates.Add(new LabPathTemplate { Name = "Ізоляція, шаблон", Macro = "Ізоляція, макроопис", Micro = "Ізоляція, мікроопис" });
            if (!await db.PathStorageRooms.AnyAsync(r => r.Code == "ISO-ROOM")) db.PathStorageRooms.Add(new LabPathStorageRoom { Code = "ISO-ROOM", Name = "Ізоляція, приміщення архіву" });
            if (!await db.IhcReflexRules.AnyAsync(r => r.Panel == "ISO-PANEL")) db.IhcReflexRules.Add(new LabIhcReflexRule { TopoFrom = "C50", TopoTo = "C50.9", MorphCodes = "8500/3", Panel = "ISO-PANEL", Why = "Ізоляція, правило" });
            if (!await db.PathCytoItems.AnyAsync(c => c.Code == "ISO-CY")) db.PathCytoItems.Add(new LabPathCytoItem { Kind = CytoItemKinds.Material, Code = "ISO-CY", Name = "Ізоляція, цитологічний матеріал" });
            if (!await db.PathPriceItems.AnyAsync(p => p.Code == "IHC_EXTRA_DAYS")) db.PathPriceItems.Add(new LabPathPrice { Code = "IHC_EXTRA_DAYS", Name = "Ізоляція, тариф", Amount = 3 });
            if (!await db.InterventionMaps.AnyAsync(m => m.IsActive))
            {
                var intervention = new LabEhealthIntervention { Code = "ISO-IV-1", Name = "Ізоляція, інтервенція", Category = "laboratory_procedure" };
                db.Interventions.Add(intervention);
                db.InterventionMaps.Add(new LabInterventionMap { InterventionId = intervention.Id, ProfileId = await db.Profiles.Select(x => x.Id).FirstAsync(), IndicatorSelectionMode = SelectionModes.Selectable });
            }
            if (!await db.InterventionMapProposals.AnyAsync()) db.InterventionMapProposals.Add(new LabInterventionMapProposal { InterventionCode = "ISO-IV-P", InterventionName = "Ізоляція, задача співставлення" });
            if (!await db.MisSchedules.AnyAsync())
            {
                var schedule = new LabMisReferralSchedule { MisReferralId = Guid.NewGuid().ToString(), ReferralNumber = "ISO-SCH", PatientId = await db.Patients.Select(x => x.Id).FirstAsync(), FirstAt = DateTime.UtcNow.AddDays(30), Count = 1 };
                schedule.Occurrences.Add(new LabMisReferralOccurrence { ScheduleId = schedule.Id, No = 1, PlannedAt = schedule.FirstAt });
                db.MisSchedules.Add(schedule);
            }
            // правило підрозділу для неіснуючого співробітника: рядок організації A без впливу на інші тести
            if (!await db.AccessRules.AnyAsync())
                db.AccessRules.Add(new LabAccessRule { ResourceType = AccessResourceTypes.Section, ResourceCode = await db.Sections.Select(x => x.Id).FirstAsync(), SubjectType = AccessSubjectTypes.Employee, SubjectId = "iso-no-employee" });
            if (!await db.DispatchSettings.AnyAsync()) db.DispatchSettings.Add(new LabDispatchSettings());
            if (!await db.DispatchPanels.AnyAsync()) db.DispatchPanels.Add(new LabDispatchPanel { Code = DispatchPanels.Stages, WarnMinutes = 120, CritMinutes = 480 });
            // якість (пакет 3.1): невідповідність організації A з однією коригувальною дією
            if (!await db.Nonconformities.AnyAsync())
                db.Nonconformities.Add(new LabNonconformity { Number = "NC-ISO-00001", Stage = NonconformityStages.Analytical, Description = "Невідповідність ізоляції", OrderId = await db.Orders.Select(x => x.Id).FirstAsync(), DueDate = DateTime.UtcNow.AddDays(-1) });
            if (!await db.NonconformityActions.AnyAsync())
            {
                var nc = await db.Nonconformities.FirstOrDefaultAsync() ?? db.Nonconformities.Local.First();
                var no = await db.NonconformityActions.Where(x => x.NonconformityId == nc.Id).CountAsync() + 1;
                db.NonconformityActions.Add(new LabNonconformityAction { NonconformityId = nc.Id, No = no, Description = "Дія ізоляції" });
            }
            // ВКЯ розширений (пакет 3.2): по одному об'єкту організації A на кожен параметр нових маршрутів
            if (!await db.EqaPrograms.AnyAsync())
            {
                var program = new LabEqaProgram { Provider = "Провайдер ізоляції", Name = "Програма ізоляції" };
                var analyte = new LabEqaAnalyte { ProgramId = program.Id, TestCode = "GLU", AnalyzerId = analyzer.Id };
                var round = new LabEqaRound { ProgramId = program.Id, RoundNumber = "ISO-1", DueAt = DateTime.UtcNow.AddDays(30) };
                var eqaSample = new LabEqaSample { RoundId = round.Id, SampleCode = "S1", Barcode = "EQAISO0001" };
                db.EqaPrograms.Add(program);
                db.EqaAnalytes.Add(analyte);
                db.EqaRounds.Add(round);
                db.EqaSamples.Add(eqaSample);
                db.EqaResults.Add(new LabEqaResult { RoundId = round.Id, SampleId = eqaSample.Id, AnalyteId = analyte.Id, TestCode = "GLU", AnalyzerId = analyzer.Id });
            }
            if (!await db.EqaAlternatives.AnyAsync()) db.EqaAlternatives.Add(new LabEqaAlternative { TestCode = "GLU", AnalyzerId = analyzer.Id, Partner = "Партнер ізоляції" });
            if (!await db.QcEvents.AnyAsync()) db.QcEvents.Add(new LabQcEvent { AnalyzerId = analyzer.Id, TestCode = "GLU", Description = "Подія якості ізоляції" });
            if (!await db.QcRisks.AnyAsync()) db.QcRisks.Add(new LabQcRisk { TestCode = "GLU", Risk = "Ризик ізоляції" });
            if (!await db.QcCalibratorUncertainties.AnyAsync()) db.QcCalibratorUncertainties.Add(new LabQcCalibratorUncertainty { AnalyzerId = analyzer.Id, TestCode = "GLU", CalibratorLot = "CAL-ISO", ExpandedUncertaintyPct = 2 });
            if (!await db.ComparabilityStudies.AnyAsync()) db.ComparabilityStudies.Add(new LabComparabilityStudy { TestCode = "GLU", ReferenceAnalyzerId = analyzer.Id });
            if (!await db.MethodValidations.AnyAsync()) db.MethodValidations.Add(new LabMethodValidation { TestCode = "GLU", AnalyzerId = analyzer.Id });
            if (!await db.ReportRuns.AnyAsync(r => r.ReportType == "QC_UNCERTAINTY")) db.ReportRuns.Add(new LabReportRun { ReportType = "QC_UNCERTAINTY", ParamsJson = "{}" });
            // Обладнання й склад (пакет 3.3): по одному об'єкту організації A на кожен параметр нових маршрутів
            if (!await db.EquipmentEvents.AnyAsync())
            {
                var ev = new LabEquipmentEvent { AnalyzerId = analyzer.Id, Kind = EquipmentEventKinds.Incident, Description = "Інцидент ізоляції", StartedAt = DateTime.UtcNow.AddHours(-2), AffectsResults = true };
                db.EquipmentEvents.Add(ev);
                db.EquipmentLookbacks.Add(new LabEquipmentLookback { EventId = ev.Id, AnalyzerId = analyzer.Id, OrderTestId = orderTest.Id, TestCode = orderTest.TestCode });
            }
            if (!await db.EquipmentDocuments.AnyAsync()) db.EquipmentDocuments.Add(new LabEquipmentDocument { AnalyzerId = analyzer.Id, FileName = "iso-passport.pdf" });
            if (!await db.EquipmentPlans.AnyAsync()) db.EquipmentPlans.Add(new LabEquipmentMaintenancePlan { AnalyzerId = analyzer.Id, Name = "ТО ізоляції", PeriodDays = 1 });
            if (!await db.StockItems.AnyAsync())
            {
                var item = new LabStockItem { Code = "ISO-STK-1", Name = "Витратний матеріал ізоляції" };
                var inventory = new LabStockInventory { Number = "INV-ISO-1" };
                var request = new LabPurchaseRequest { Number = "PR-ISO-1" };
                db.StockItems.Add(item);
                db.StockInventories.Add(inventory);
                db.StockInventoryLines.Add(new LabStockInventoryLine { InventoryId = inventory.Id, ItemId = item.Id });
                db.PurchaseRequests.Add(request);
                db.PurchaseRequestLines.Add(new LabPurchaseRequestLine { RequestId = request.Id, ItemId = item.Id });
            }
            if (!await db.InfectionLoci.AnyAsync()) db.InfectionLoci.Add(new LabMicroInfectionLocus { Code = "ISO-LOC", Name = "Локалізація ізоляції" });
            if (!await db.ExpertRules.AnyAsync()) db.ExpertRules.Add(new LabMicroExpertRule { Code = "ISO-RULE", Name = "Правило ізоляції", TargetAntibioticCodes = "AMP" });
            if (!await db.MicroCodeMaps.AnyAsync()) db.MicroCodeMaps.Add(new LabMicroCodeMap { LisCode = "ISO-ORG", ExternalCode = "iso" });
            if (!await db.MicroInstrumentProfiles.AnyAsync()) db.MicroInstrumentProfiles.Add(new LabMicroInstrumentProfile { Code = "ISO-PROF", Name = "Профіль ізоляції" });
            if (!await db.AssayProtocols.AnyAsync())
            {
                var protocol = new LabAssayProtocol { Code = "ISO-PCR", Name = "Протокол ізоляції" };
                db.AssayProtocols.Add(protocol);
                db.PlateRuns.Add(new LabPlateRun { Number = "PCR-ISO-1", ProtocolId = protocol.Id });
            }
            if (!await db.ReportDeliverySettings.AnyAsync()) db.ReportDeliverySettings.Add(new LabReportDeliverySetting { TargetType = "CLIENT", TargetId = "ISO-CLIENT", Channel = ReportDeliveryChannels.Portal });
            if (!await db.ReportHandoverActs.AnyAsync()) db.ReportHandoverActs.Add(new LabReportHandoverAct { Number = "ISO-ACT-1", RecipientName = "Ізоляція, одержувач", OrdersCount = 0, Sha256 = new string('a', 64), Pdf = Encoding.ASCII.GetBytes("%PDF-1.4") });
            if (!await db.ReportDefinitions.AnyAsync()) db.ReportDefinitions.Add(new LabReportDefinition { Name = "Ізоляція, звіт", Dataset = "tests" });
            if (!await db.ReportSchedules.AnyAsync()) db.ReportSchedules.Add(new LabReportSchedule { Name = "Ізоляція, розклад", ReportType = "tat" });
            if (!await db.LabelTemplates.AnyAsync()) db.LabelTemplates.Add(new LabLabelTemplate { Name = "Ізоляція, етикетка" });
            if (!await db.Documents.AnyAsync())
            {
                var document = new LabDocument { Name = "Ізоляція, документ", Kind = "DOCX", Category = "OTHER" };
                db.Documents.Add(document);
                db.DocumentVersions.Add(new LabDocumentVersion { DocumentId = document.Id, VersionNo = 1, Content = new byte[] { 1, 2, 3 }, Sha256 = new string('b', 64), SizeBytes = 3 });
            }
            // МІС-розширення (пакет 3.6): картка РМК з вкладенням і запам'ятоване зіставлення лікаря організації A
            if (!await db.MailCards.AnyAsync())
            {
                var card = new LabMailCard { Number = "РМК-ISO-00001", MessageId = "<iso-" + Guid.NewGuid().ToString("N") + "@test>", FromAddress = "iso@test.local", Subject = "Ізоляція" };
                card.Attachments.Add(new LabMailAttachment { CardId = card.Id, FileName = "iso.pdf", Content = Encoding.ASCII.GetBytes("%PDF-1.4"), SizeBytes = 8, Sha256 = new string('0', 64) });
                db.MailCards.Add(card);
            }
            if (!await db.PartyMaps.AnyAsync()) db.PartyMaps.Add(new LabEhealthPartyMap { Kind = PartyKinds.Doctor, EhealthId = "iso-doctor-" + Guid.NewGuid().ToString("N")[..8], LocalId = DemoDataSeeder.Doctor, DisplayName = "Ізоляція" });
            if (!await db.Discounts.AnyAsync()) db.Discounts.Add(new LabDiscount { Code = "ISO-DISC", Name = "Знижка ізоляції", Kind = DiscountKinds.Social, Percent = 5 });
            // Платформа (пакет 3.10): сповіщення моніторингу, копія БД, звернення до підтримки, запуск міграції, звірка парку
            if (!await db.MonitoringAlerts.AnyAsync()) db.MonitoringAlerts.Add(new LabMonitoringAlert { Kind = MonitoringAlertKinds.ConnectorOffline, ObjectId = analyzer.ConnectorId ?? "iso", ObjectName = "Коннектор ізоляції", Message = "Сповіщення ізоляції" });
            if (!await db.DbBackups.AnyAsync()) db.DbBackups.Add(new LabDbBackup { FileName = "iso-backup.zip", SizeBytes = 1, Sha256 = new string('0', 64) });
            if (!await db.SupportRequests.AnyAsync()) db.SupportRequests.Add(new LabSupportRequest { Number = "SUP-ISO-001", Subject = "Звернення ізоляції", Description = "Опис звернення ізоляції", AuthorId = DemoDataSeeder.Admin, ResponseDueAt = DateTime.UtcNow.AddDays(1) });
            if (!await db.MigrationRuns.AnyAsync()) db.MigrationRuns.Add(new LabMigrationRun { SourceSha256 = "iso" });
            if (!await db.FleetChecks.AnyAsync()) db.FleetChecks.Add(new LabFleetCheck { Name = "Звірка ізоляції" });
            // Маршрути й ресурси (пакет 3.8): по одному об'єкту організації A для параметрів нових маршрутів
            if (!await db.ResourceRates.AnyAsync()) db.ResourceRates.Add(new LabResourceRate { Kind = RateKinds.Position, Code = "ISO-POS", Name = "Посада ізоляції", HourlyRate = 100 });
            if (!await db.ServiceResources.AnyAsync()) db.ServiceResources.Add(new LabServiceResource { TestCode = "GLU", Kind = ResourceKinds.Personnel, Stage = ResourceStages.Analysis, ResourceCode = "ISO-POS", Minutes = 5 });
            if (!await db.RouteMaps.AnyAsync())
            {
                var route = new LabRouteMap { Code = "ISO-ROUTE", Name = "Маршрут ізоляції" };
                db.RouteMaps.Add(route);
                db.RouteSteps.Add(new LabRouteStep { RouteId = route.Id, Seq = 1, StageCode = "RECEIVED", Name = "Приймання" });
                db.RouteDeviations.Add(new LabRouteDeviation { SampleId = orderTest.SampleId!, RouteId = route.Id, StageCode = "RECEIVED", Kind = RouteDeviationKinds.Overdue });
            }
            if (!await db.EpiSignals.AnyAsync())
                db.EpiSignals.Add(new LabEpiSignal { Phenotype = "CRE", OrganismCode = "KPNE", OrganismName = "Klebsiella pneumoniae", Ward = "Ізоляція, відділення", WindowStart = DateTime.UtcNow.AddDays(-5), WindowEnd = DateTime.UtcNow, IsolateCount = 3, MinIsolates = 3, WindowDays = 14, IsolateIds = "", DetectedAt = DateTime.UtcNow });
            // Чергування й реєстраційні журнали (потоки R3/R4): зміна чергування і запис журналу з реєстрацією замовлення організації A
            if (!await db.DutyShifts.AnyAsync()) db.DutyShifts.Add(new LabDutyShift { DepartmentId = isoDivision.Id, EmployeeId = DemoDataSeeder.Doctor, StartsAt = DateTime.UtcNow.AddHours(-1), EndsAt = DateTime.UtcNow.AddHours(11), Note = "Ізоляція, чергування" });
            if (!await db.RegEntries.AnyAsync())
            {
                var regJournal = new LabRegJournal { Code = "ISO-REGJ", Name = "Ізоляція, журнал реєстрації", Kind = RegJournalKinds.Referrals };
                db.RegJournals.Add(regJournal);
                db.RegEntries.Add(new LabRegEntry { JournalId = regJournal.Id, SequenceValue = 1, PeriodKey = "2036", RegNumber = "2036-ISO001", SourceKind = RegEntrySources.Order, SourceRef = orderTest.OrderId, OrderId = orderTest.OrderId, OrderNumber = orderTest.Order!.OrderNumber, PatientName = "Ізоляція, пацієнт журналу", TestsText = "Ізоляція, перелік досліджень" });
            }
            await db.SaveChangesAsync();
        });
    }

    private async Task EnsureTenantAGuideObjectsAsync()
    {
        await using (var connection = await OwnerAsync())
            if (await ScalarAsync(connection, "SELECT code FROM guide.gd_app WHERE tenant_id = @a AND code = 'iso-guide'") != null) return;
        var admin = _f.As(DemoDataSeeder.Admin);
        await GuideApiTests.CreateApp(admin, "iso-guide");
        var folder = (await GuideApiTests.Json(await GuideApiTests.Post(admin, "/folders", new { appCode = "iso-guide", caption = "Ізоляція, розділ", code = "iso-guide.folder" }), HttpStatusCode.Created))["id"]!.GetValue<string>();
        var scenario = await GuideApiTests.CreateScenario(admin, "iso-guide", "Ізоляція, інструкція", folder, code: "iso-guide.scenario");
        var steps = await GuideApiTests.Json(await GuideApiTests.Put(admin, $"/scenarios/{scenario}/steps", new[] { GuideApiTests.Step("Ізоляція, крок", "Ізоляція, якір", "iso-guide.anchor") }));
        await GuideApiTests.Json(await GuideApiTests.Post(admin, $"/scenarios/{scenario}/publish"));
        await GuideApiTests.Json(await GuideApiTests.Post(admin, "/sets", new { appCode = "iso-guide", caption = "Ізоляція, набір", code = "iso-guide.set", items = new object[] { new { scenarioId = scenario } } }), HttpStatusCode.Created);
        await GuideApiTests.Json(await GuideApiTests.Post(admin, "/media", new { kind = "image", mime = "image/png", fileName = "iso.png", base64 = "AQID" }), HttpStatusCode.Created);
        await GuideApiTests.Json(await GuideApiTests.Post(admin, "/anchor-reports", new { anchorId = steps["steps"]![0]!["anchorId"]!.GetValue<string>(), scenarioId = scenario, outcome = "healed", how = "fuzzy", newStrategies = new[] { new { type = "css", value = "#iso", weight = 100 } } }));
        await GuideApiTests.Json(await GuideApiTests.Post(admin, "/progress", new { scenarioId = scenario, status = "started", lastStep = 0 }));
    }

    [Fact]
    public async Task Tenant_B_gets_404_or_nothing_for_tenant_A_objects_on_every_endpoint_and_cannot_change_them()
    {
        await EnsureTenantAObjectsAsync();
        await EnsureTenantAGuideObjectsAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var connectorB = await ConnectorOfAsync(adminB);
        Assert.True((await adminB.PutAsJsonAsync($"/{Lab}settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = true, ["preanalytics"] = true, ["queue"] = true, ["clinicPortal"] = true } })).IsSuccessStatusCode);
        var partnerB = await ClinicPartnerOfAsync(adminB, tenantB.TenantId);
        var patientAppB = _f.CreateClient();
        patientAppB.DefaultRequestHeaders.Add("X-MedLink-Patient-App-Key", JsonNode.Parse(await (await adminB.PostAsJsonAsync("/api/v1/lab/patient-app-keys", new { name = "Шлюз ізоляції Б" })).Content.ReadAsStringAsync())!["key"]!.GetValue<string>());
        var anonymous = _f.CreateClient();
        var fhirB = _f.CreateClient();
        fhirB.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
            JsonNode.Parse(await (await adminB.PostAsJsonAsync("/api/v1/lab/integrations/clients", new { name = "МІС ізоляції Б", scope = "ALL" })).Content.ReadAsStringAsync())!["key"]!.GetValue<string>());

        await using var connection = await OwnerAsync();
        var tables = await ScopedTablesAsync(connection);
        var markers = await MarkersAsync(connection, tables);
        var missing = new List<string>();
        var calls = await CallsAsync(connection, missing);
        Assert.True(missing.Count == 0, string.Join("\n", missing));
        var before = await FingerprintAsync(connection, tables);

        var failures = new List<string>();
        foreach (var call in calls)
        {
            var template = call.Endpoint.Split(' ')[1];
            var client = PublicTokenEndpoints.Contains(call.Endpoint) ? anonymous : template.StartsWith("fhir/") ? fhirB : template.StartsWith(Lab + "connector/") ? connectorB : template.StartsWith(Lab + "partner/") ? partnerB : template.StartsWith(Lab + "integration/patient-app/") ? patientAppB : adminB;
            var a = await SendAsync(client, call.Method, call.UrlA);
            var leaked = markers.Where(m => !call.Sent.Contains(m) && a.Body.Contains(m, StringComparison.Ordinal)).Take(3).ToList();
            if (leaked.Count > 0) failures.Add($"{call.Endpoint}: response contains tenant A data ({string.Join(", ", leaked)})");
            if (call.Endpoint.Contains("api/global-admin/"))
            {
                if (a.Status != HttpStatusCode.Forbidden) failures.Add($"{call.Endpoint}: {(int)a.Status} instead of 403 for a profile that is not the global admin");
                continue;
            }
            if ((int)a.Status >= 500) failures.Add($"{call.Endpoint}: {(int)a.Status} {a.Body[..Math.Min(300, a.Body.Length)]}");
            if (!call.HasObject || PublicTokenEndpoints.Contains(call.Endpoint)) continue;
            var random = await SendAsync(client, call.Method, call.UrlRandom);
            if (a.Status != random.Status) failures.Add($"{call.Endpoint}: {(int)a.Status} for an tenant A object, {(int)random.Status} for a missing one");
            else if (call.Method == "GET" && !IsNotFoundOrEmpty(a.Status, a.Body)) failures.Add($"{call.Endpoint}: {(int)a.Status} instead of 404 or an empty list");
        }

        var after = await FingerprintAsync(connection, tables);
        failures.AddRange(tables.Where(t => before[t] != after[t]).Select(t => $"tenant A rows of {t} changed"));
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static async Task<JsonNode> JsonOkAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task Shared_system_dictionary_rows_are_the_same_rows_for_every_tenant()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var adminA = _f.As(DemoDataSeeder.Admin);
        foreach (var name in SharedSystemDictionaries)
        {
            var pageA = await JsonOkAsync(await adminA.GetAsync($"/{Lab}dictionaries/{name}?pageSize=200"));
            var pageB = await JsonOkAsync(await adminB.GetAsync($"/{Lab}dictionaries/{name}?pageSize=200"));
            var rowsA = pageA["items"]!.AsArray().Select(r => r!["id"]!.ToString() + "|" + r["code"]!.GetValue<string>()).ToList();
            var rowsB = pageB["items"]!.AsArray().Select(r => r!["id"]!.ToString() + "|" + r["code"]!.GetValue<string>()).ToList();
            Assert.NotEmpty(rowsA);
            Assert.Equal(pageA["total"]!.GetValue<int>(), pageB["total"]!.GetValue<int>());
            Assert.Equal(rowsA, rowsB);
            var id = pageA["items"]![0]!["id"]!.ToString();
            var rowA = await JsonOkAsync(await adminA.GetAsync($"/{Lab}dictionaries/{name}/{id}"));
            var rowB = await JsonOkAsync(await adminB.GetAsync($"/{Lab}dictionaries/{name}/{id}"));
            Assert.Equal(rowA.ToJsonString(), rowB.ToJsonString());
        }
    }

    private static readonly (string Name, string Create, string Update, string Field)[] SharedWrites =
    {
        ("biomaterials", """{"code":"ISO-SH-BM","name":"Спільний біоматеріал","stabilityHours":12}""", """{"name":"Спільний біоматеріал (змінено)"}""", "name"),
        ("tube-types", """{"code":"ISO-SH-TUBE","name":"Спільна пробірка","colorCode":"#123456","volumeMl":2}""", """{"volumeMl":3}""", "volumeMl"),
        ("method-types", """{"code":"ISO-SH-METH","name":"Спільна методика"}""", """{"name":"Спільна методика (змінено)"}""", "name"),
        ("analyzer-types", """{"code":"ISO-SH-AT","name":"Shared Analyzer","category":"BIOCHEM","exchType":"ASTM"}""", """{"sleepMs":200}""", "sleepMs"),
        ("organisms", """{"code":"ISO-SH-ORG","latinName":"Sharedus organismus","kingdom":"BACTERIA"}""", """{"commonName":"Спільний"}""", "commonName"),
        ("antibiotics", """{"code":"ISO-SH-AB","name":"Спільноміцин","groupName":"Test"}""", """{"defaultDiskContentMcg":10}""", "defaultDiskContentMcg")
    };

    private static readonly Dictionary<string, string> SharedDoctorCreates = new()
    {
        ["biomaterials"] = """{"code":"ISO-SHD-BM","name":"Спільний біоматеріал","stabilityHours":12}""",
        ["tube-types"] = """{"code":"ISO-SHD-TUBE","name":"Спільна пробірка","colorCode":"#123456","volumeMl":2}""",
        ["method-types"] = """{"code":"ISO-SHD-METH","name":"Спільна методика"}""",
        ["analyzer-types"] = """{"code":"ISO-SHD-AT","name":"Shared Analyzer","category":"BIOCHEM","exchType":"ASTM"}""",
        ["organisms"] = """{"code":"ISO-SHD-ORG","latinName":"Sharedus organismus","kingdom":"BACTERIA"}""",
        ["antibiotics"] = """{"code":"ISO-SHD-AB","name":"Спільноміцин","groupName":"Test"}"""
    };

    [Fact]
    public async Task Shared_system_dictionary_rows_are_created_and_updated_by_a_lab_admin_or_doctor_deleted_only_by_a_lab_admin_and_are_the_same_row_for_both_tenants()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var adminA = _f.As(DemoDataSeeder.Admin);
        var doctorA = _f.As(DemoDataSeeder.Doctor);
        var technicianA = _f.As(DemoDataSeeder.Technician);
        foreach (var (name, create, update, field) in SharedWrites)
        {
            var url = $"/{Lab}dictionaries/{name}";
            Assert.Equal(HttpStatusCode.Forbidden, (await technicianA.PostAsync(url, new StringContent(SharedDoctorCreates[name], Encoding.UTF8, "application/json"))).StatusCode);
            var byDoctor = await JsonOkAsync(await doctorA.PostAsync(url, new StringContent(SharedDoctorCreates[name], Encoding.UTF8, "application/json")));
            Assert.True((await JsonOkAsync(await adminB.DeleteAsync($"{url}/{byDoctor["id"]}")))["deleted"]!.GetValue<bool>());
            var created = await JsonOkAsync(await adminB.PostAsync(url, new StringContent(create, Encoding.UTF8, "application/json")));
            var id = created["id"]!.ToString();
            var seenByA = await JsonOkAsync(await adminA.GetAsync($"{url}/{id}"));
            Assert.Equal(created.ToJsonString(), seenByA.ToJsonString());
            Assert.Equal(HttpStatusCode.Forbidden, (await technicianA.PutAsync($"{url}/{id}", new StringContent(update, Encoding.UTF8, "application/json"))).StatusCode);
            var updatedByDoctor = await JsonOkAsync(await doctorA.PutAsync($"{url}/{id}", new StringContent(update, Encoding.UTF8, "application/json")));
            Assert.Equal(HttpStatusCode.Forbidden, (await doctorA.DeleteAsync($"{url}/{id}")).StatusCode);
            Assert.Equal(updatedByDoctor.ToJsonString(), (await JsonOkAsync(await adminB.GetAsync($"{url}/{id}"))).ToJsonString());
            var updated = await JsonOkAsync(await adminB.PutAsync($"{url}/{id}", new StringContent(update, Encoding.UTF8, "application/json")));
            Assert.Equal(JsonNode.Parse(update)![field]!.ToJsonString(), updated[field]!.ToJsonString());
            Assert.Equal(updated.ToJsonString(), (await JsonOkAsync(await adminA.GetAsync($"{url}/{id}"))).ToJsonString());
            var deleted = await JsonOkAsync(await adminB.DeleteAsync($"{url}/{id}"));
            Assert.True(deleted["deleted"]!.GetValue<bool>());
            Assert.Equal(HttpStatusCode.NotFound, (await adminA.GetAsync($"{url}/{id}")).StatusCode);
        }
    }
}
