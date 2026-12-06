// Коннектор: активні контрольні матеріали ВКЯ приладу з цілями в одиницях приладу (GET connector/qc/materials).
// Прилад (і емулятор стенду) запускає контроль саме тими лотами, які зареєстровані в ЛІС, — інакше ЛІС відхиляє контроль
// з причиною «Лот ВКЯ … не знайдено» (AcceptResultsAsync, гілка IsQc).
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed partial class ConnectorService
{
    public async Task<List<AnalyzerQcMaterialDto>> QcMaterialsAsync(LabConnectorInstallation c, string? analyzerId)
    {
        if (string.IsNullOrWhiteSpace(analyzerId)) throw ValidationException.Field("analyzerId", "Вкажіть аналізатор");
        var analyzer = await _db.Analyzers.AsNoTracking().Include(a => a.ParameterMap).FirstOrDefaultAsync(a => a.Id == analyzerId)
                       ?? throw NotFoundException.For("Аналізатор", analyzerId);
        if (analyzer.ConnectorId != null && analyzer.ConnectorId != c.Id) throw new ForbiddenConnectorException("Аналізатор належить іншій інсталяції коннектора");
        var today = DateTime.UtcNow.Date;
        var materials = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets)
            .Where(m => m.AnalyzerId == analyzer.Id && m.IsActive && m.RecordState != RecordStates.Deleted)
            .OrderBy(m => m.Level).ThenBy(m => m.LotNumber).ToListAsync();
        var map = analyzer.ParameterMap.Where(p => p.IsEnabled && p.RecordState != RecordStates.Deleted).ToList();
        var list = new List<AnalyzerQcMaterialDto>();
        foreach (var m in materials.Where(m => m.ExpiryDate == default || m.ExpiryDate >= today))
        {
            var targets = new List<AnalyzerQcTargetDto>();
            foreach (var t in m.Targets.Where(t => t.RecordState != RecordStates.Deleted && t.TargetSd > 0))
            {
                // канал приладу для показника; значення приладу × Factor + Offset = значення ЛІС, тож ціль перераховується назад
                var row = map.OrderBy(p => p.Priority ?? int.MaxValue).FirstOrDefault(p => p.TestCode == t.TestCode);
                if (row == null) continue;
                var factor = row.Factor == 0 ? 1 : row.Factor;
                targets.Add(new AnalyzerQcTargetDto
                {
                    AnalyzerCode = row.AnalyzerCode, TestCode = t.TestCode, Mean = (t.TargetMean - row.Offset) / factor, Sd = Math.Abs(t.TargetSd / factor), Unit = t.Unit
                });
            }
            if (targets.Count > 0)
                list.Add(new AnalyzerQcMaterialDto { Lot = m.LotNumber, Level = m.Level, Name = m.Name, ExpiryDate = m.ExpiryDate == default ? null : m.ExpiryDate, Targets = targets });
        }
        return list;
    }
}
