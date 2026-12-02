// Нейтральні назви на екранах: службові слова стенда, «(mock)» і «Lockout» не мають потрапляти до інтерфейсу.
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

public class StandDisplayRepairTests
{
    [Theory]
    [InlineData("Стенд — прилади (емулятори)", true)]
    [InlineData("Демо Кур'єр", true)]
    [InlineData("lab-v2 gateway", true)]
    [InlineData("Шлюз приладів КДЛ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsServiceText_detects_service_words(string? text, bool expected) => Assert.Equal(expected, StandDisplayRepair.IsServiceText(text));

    [Fact]
    public void Clean_removes_mock_markers_and_translates_lockout()
    {
        Assert.Equal("Контроль Level 1", StandDisplayRepair.Clean("Контроль Level 1 (mock)"));
        Assert.Equal("QC-1234", StandDisplayRepair.Clean("QC-MOCK-1234"));
        Assert.Equal("Блокування ВКЯ: правило 1-3s", StandDisplayRepair.Clean("Lockout ВКЯ: правило 1-3s"));
        Assert.Equal("Звичайний текст", StandDisplayRepair.Clean("Звичайний текст"));
    }

    [Fact]
    public void Neutral_names_are_not_service_text()
    {
        Assert.False(StandDisplayRepair.IsServiceText(StandDisplayRepair.ConnectorName));
        Assert.False(StandDisplayRepair.IsServiceText(StandDisplayRepair.ConnectorHost));
        Assert.False(StandDisplayRepair.IsServiceText(StandDisplayRepair.CourierName));
    }
}
