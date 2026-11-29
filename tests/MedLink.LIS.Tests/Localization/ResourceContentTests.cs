using MedLink.LIS.Api.Localization;

namespace MedLink.LIS.Tests.Localization;

public class ResourceContentTests
{
    [Theory]
    [InlineData("Errors.NotFound.Title", "Не знайдено")]
    [InlineData("Errors.NotFound.Detail", "Об'єкт не знайдено")]
    [InlineData("Errors.TenantRequired.Title", "Організацію не визначено")]
    [InlineData("Errors.SaveFailed.Title", "Помилка збереження")]
    [InlineData("Errors.Internal.Title", "Внутрішня помилка сервера")]
    [InlineData("Errors.Validation.Detail", "Перевірте поля запиту")]
    [InlineData("Errors.Unauthorized.Title", "Не авторизовано")]
    [InlineData("Errors.OperationDenied.Title", "Операція відхилена")]
    public void Important_key_keeps_its_exact_wording(string key, string expected) =>
        Assert.Equal(expected, ApiText.Text(key));

    [Fact]
    public void Format_substitutes_both_arguments_of_the_operation_denied_detail()
    {
        var text = ApiText.Format("Errors.OperationDenied.Detail", "Лікар", "Замовлення");
        Assert.Equal("Користувач з профілем \"Лікар\" не має прав на здійснення функції «Замовлення»", text);
    }

    [Fact]
    public void Save_failed_detail_names_the_next_step_for_the_user() =>
        Assert.Equal("Не вдалося зберегти дані. Перевірте введені значення або зверніться до адміністратора.", ApiText.Errors.SaveFailedDetail);
}
