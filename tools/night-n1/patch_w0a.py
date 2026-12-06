import sys, io
root = r'C:\__MEDLINK___\LABA_N1\src\MedLink.LIS.Api'

def edit(rel, pairs):
    p = root + '\\' + rel
    s = io.open(p, encoding='utf-8').read()
    for old, new in pairs:
        if s.count(old) != 1:
            print('ANCHOR FAIL', rel, s.count(old), repr(old[:80])); sys.exit(1)
        s = s.replace(old, new)
    io.open(p, 'w', encoding='utf-8', newline='').write(s)

nl = '\n'
# ---------------- entities
edit('Data\\Entities\\WorkflowEntities.cs', [
 ('    [MaxLength(64)] public string? InstrumentValue { get; set; }\n\n    [ForeignKey(nameof(OrderTestId))] public LabOrderTest? OrderTest { get; set; }',
  '    [MaxLength(64)] public string? InstrumentValue { get; set; }\n'
  '    /// <summary>Попередня перевірка (рішення 1 наради з ХОКЛ): OK — чисте; ATTENTION — спрацювало фіксоване правило (причини в AutoVerifyBlockReason); null — режим OFF.</summary>\n'
  '    [MaxLength(16)] public string? PrecheckStatus { get; set; }\n'
  '    public DateTime? PrecheckAt { get; set; }\n'
  '    /// <summary>Як верифіковано: SINGLE | ORDER | ORDER_CLEAN | BATCH | AUTO_RULES (автоверифікація в ефективному FULL).</summary>\n'
  '    [MaxLength(24)] public string? VerificationMode { get; set; }\n\n'
  '    [ForeignKey(nameof(OrderTestId))] public LabOrderTest? OrderTest { get; set; }'),
 ('    /// <summary>Повний текст висновку (не обрізаний, на відміну від StringValue).</summary>\n    public string? ReportText { get; set; }\n}\n\n[Table("lab_panic_call")]',
  '    /// <summary>Повний текст висновку (не обрізаний, на відміну від StringValue).</summary>\n    public string? ReportText { get; set; }\n'
  '    /// <summary>Спосіб верифікації (для дії VERIFIED / AUTO_VERIFIED).</summary>\n    [MaxLength(24)] public string? VerificationMode { get; set; }\n}\n\n[Table("lab_panic_call")]'),
 ('    [MaxLength(8)] public string? CallMethod { get; set; }\n}',
  '    [MaxLength(8)] public string? CallMethod { get; set; }\n'
  '    /// <summary>Спосіб сповіщення про критичне значення: PHONE | IN_PERSON | MIS | LIS | SMS | MESSENGER | OTHER (рішення 2 наради з ХОКЛ).</summary>\n'
  '    [MaxLength(16)] public string Method { get; set; } = "PHONE";\n'
  '    [MaxLength(64)] public string? RecipientEmployeeId { get; set; }\n'
  '    /// <summary>ORDERING_DOCTOR | DUTY_DOCTOR | DEPT_HEAD | NURSE | OTHER.</summary>\n'
  '    [MaxLength(24)] public string? RecipientRole { get; set; }\n'
  '    /// <summary>Серверний час внесення запису (NotifiedAt — фактичний час сповіщення).</summary>\n'
  '    public DateTime? RecordedAt { get; set; }\n'
  '    [MaxLength(64)] public string? AlertId { get; set; }\n'
  '    /// <summary>Записано після строку (виявлення + N хв).</summary>\n'
  '    public bool IsLate { get; set; }\n}'),
])

# ---------------- DTO + mapper
edit('Models\\Dtos.cs', [
 ('    public bool IsReflex { get; set; }\n    public string? AutoVerifyBlockReason { get; set; }\n',
  '    public bool IsReflex { get; set; }\n    public string? AutoVerifyBlockReason { get; set; }\n'
  '    /// <summary>Попередня перевірка: OK | ATTENTION | null (режим OFF).</summary>\n    public string? PrecheckStatus { get; set; }\n'
  '    /// <summary>Як верифіковано: SINGLE | ORDER | ORDER_CLEAN | BATCH | AUTO_RULES.</summary>\n    public string? VerificationMode { get; set; }\n'),
])
edit('Services\\DtoMapper.cs', [
 ('ResultSource = ResultSourceOf(r), InstrumentValue = r?.InstrumentValue,',
  'ResultSource = ResultSourceOf(r), InstrumentValue = r?.InstrumentValue, PrecheckStatus = r?.PrecheckStatus, VerificationMode = r?.VerificationMode,'),
])

# ---------------- pipeline
edit('Services\\ResultPipelineService.cs', [
 # ApplyAsync: позначка й рішення політики
 ('        result.IsAutoVerified = decision.Approved;\n        result.AutoVerifyBlockReason = decision.Approved ? null : (decision.Summary.Length > 500 ? decision.Summary.Substring(0, 497) + "..." : decision.Summary);\n',
  ''),
 ('        if (valueChanged) result.IsCorrected = true;\n        else if (isNewMeasurement) { result.IsCorrected = false; result.InstrumentValue = null; }\n',
  '        if (valueChanged) result.IsCorrected = true;\n        else if (isNewMeasurement) { result.IsCorrected = false; result.InstrumentValue = null; }\n'
  '        // Політика верифікації: PRECHECK лише позначає; AUTO_VERIFIED — лише в ефективному FULL без фіксованих правил Ф1–Ф13\n'
  '        result.VerificationMode = null;\n'
  '        var autoVerify = await ApplyPolicyAsync(test, result, decision, now);\n'),
 ('        else if (decision.Approved)\n        {\n            test.Status = OrderTestStatuses.AutoVerified;',
  '        else if (autoVerify)\n        {\n            test.Status = OrderTestStatuses.AutoVerified;'),
 # VerifyAsync: критичне — політика замість 409
 ('''        if (ResultFlags.IsCritical(result.Flag) && string.IsNullOrWhiteSpace(req.Comment))
            throw ValidationException.Field("comment", $"Критичне значення {test.TestCode} ({result.Flag}): коментар лікаря обов'язковий");
        if (ResultFlags.IsCritical(result.Flag) && !await ProgressiveReleaseService.HasConfirmedPanicCallAsync(_db, result.Id))
            throw new ConflictException($"Верифікація неможлива: для критичного результату ({test.TestCode}) не зареєстровано телефонний дзвінок лікарю. " +
                                        "Відкрийте екран «Валідація та критичні значення», натисніть «Дзвінок» біля критичного результату, вкажіть лікаря, телефон і підтвердіть повторення значення — після цього повторіть верифікацію.")
            { Code = "PANIC_CALL_REQUIRED" };
''',
  '        await EnsureVerifyPolicyAsync(test, result, req);\n'),
 ('            result.VerificationComment = req.Comment;\n            result.IsAutoVerified = false;\n',
  '            result.VerificationComment = req.Comment;\n            result.IsAutoVerified = false;\n            result.VerificationMode = _pendingVerifyMode ?? VerificationModes.Single;\n'),
 ('Action = "VERIFIED", NumericValue = result.NumericValue, StringValue = result.StringValue, Flag = result.Flag, ActorId = _current.EmployeeId, Comment = req.Comment, SnapshotJson = Snapshot(result) });',
  'Action = "VERIFIED", NumericValue = result.NumericValue, StringValue = result.StringValue, Flag = result.Flag, ActorId = _current.EmployeeId, Comment = req.Comment, SnapshotJson = Snapshot(result), VerificationMode = result.VerificationMode });'),
 # VerifyBatch: спосіб BATCH
 ('            try { await VerifyAsync(id, new VerifyRequest { Comment = req.Comment }); verified.Add(id); }\n            catch (LisException ex) { skipped.Add(new { id, code = ex.Code ?? "REJECTED", reason = ex.Message }); }\n',
  '            try { _pendingVerifyMode = VerificationModes.Batch; await VerifyAsync(id, new VerifyRequest { Comment = req.Comment }); verified.Add(id); }\n            catch (LisException ex) { skipped.Add(new { id, code = ex.Code ?? "REJECTED", reason = ex.Message }); }\n            finally { _pendingVerifyMode = null; }\n'),
 # AutoVerifyAsync: лише вибрані; PRECHECK перераховує позначки
 ('''        var q = RowQuery().Where(t => t.Result != null && (t.Status == OrderTestStatuses.Resulted || t.Status == OrderTestStatuses.NeedsReview));
        if (ids != null && ids.Count > 0) q = q.Where(t => ids.Contains(t.Id));
''',
  '''        ids = (ids ?? new List<string>()).Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
        if (ids.Count == 0) throw new ValidationException("Оберіть результати для перевірки", new Dictionary<string, string[]> { ["orderTestIds"] = new[] { "Оберіть результати для перевірки" } }) { Code = "SELECTION_REQUIRED" };
        var q = RowQuery().Where(t => t.Result != null && (t.Status == OrderTestStatuses.Resulted || t.Status == OrderTestStatuses.NeedsReview) && ids.Contains(t.Id));
        var now = DateTime.UtcNow;
        int ok = 0, attention = 0;
'''),
 ('''            if (decision.Approved)
            {
                t.Status = OrderTestStatuses.AutoVerified; r.IsAutoVerified = true; r.VerifiedAt = DateTime.UtcNow; r.AutoVerifyBlockReason = null;''',
  '''            var auto = await ApplyPolicyAsync(t, r, decision, now);
            if (r.PrecheckStatus == Core.Clinical.PrecheckStatuses.Ok) ok++; else if (r.PrecheckStatus != null) attention++;
            if (auto)
            {
                t.Status = OrderTestStatuses.AutoVerified; r.IsAutoVerified = true; r.VerifiedAt = DateTime.UtcNow; r.AutoVerifyBlockReason = null;'''),
 ('Action = "AUTO_VERIFIED", NumericValue = r.NumericValue, Flag = r.Flag, ActorId = _current.EmployeeId });',
  'Action = "AUTO_VERIFIED", NumericValue = r.NumericValue, Flag = r.Flag, ActorId = _current.EmployeeId, VerificationMode = VerificationModes.AutoRules });'),
 ('            else { r.AutoVerifyBlockReason = decision.Summary; blocked.Add(new { id = t.Id, t.TestCode, reason = decision.Summary }); }',
  '            else if (r.AutoVerifyBlockReason != null) blocked.Add(new { id = t.Id, t.TestCode, reason = r.AutoVerifyBlockReason });'),
 ('        return new { verified = verified.Count, verifiedIds = verified, blocked };\n    }\n}',
  '        return new { evaluated = tests.Count, ok, attention, autoVerified = verified.Count, verified = verified.Count, verifiedIds = verified, blocked };\n    }\n}'),
])
print('OK')
