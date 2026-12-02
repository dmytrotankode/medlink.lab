using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace MedLink.LIS.Api.Infrastructure;

/// <summary>
/// Повідомлення валідації моделей мовою інтерфейсу (ApiText.resx) замість стандартних англійських текстів ASP.NET:
/// атрибути DataAnnotations (зокрема неявний Required для ненульових посилальних типів) і помилки прив'язки моделі.
/// </summary>
public static class ValidationLocalization
{
    /// <summary>Тексти для ErrorMessageResourceType атрибутів валідації (читаються в культурі запиту).</summary>
    public static class Texts
    {
        public static string Required => ApiText.Text("Errors.Validation.Required");
        public static string StringLength => ApiText.Text("Errors.Validation.StringLength");
        public static string MaxLength => ApiText.Text("Errors.Validation.MaxLength");
        public static string MinLength => ApiText.Text("Errors.Validation.MinLength");
        public static string Range => ApiText.Text("Errors.Validation.Range");
        public static string Format => ApiText.Text("Errors.Validation.Format");
    }

    public static void Configure(MvcOptions o)
    {
        o.ModelMetadataDetailsProviders.Add(new LocalizedValidationMetadataProvider());
        var m = o.ModelBindingMessageProvider;
        m.SetValueMustNotBeNullAccessor(_ => Texts.Required);
        m.SetMissingBindRequiredValueAccessor(_ => Texts.Required);
        m.SetMissingKeyOrValueAccessor(() => Texts.Required);
        m.SetMissingRequestBodyRequiredValueAccessor(() => ApiText.Text("Errors.Validation.BodyRequired"));
        m.SetAttemptedValueIsInvalidAccessor((_, _) => InvalidValue);
        m.SetNonPropertyAttemptedValueIsInvalidAccessor(_ => InvalidValue);
        m.SetUnknownValueIsInvalidAccessor(_ => InvalidValue);
        m.SetNonPropertyUnknownValueIsInvalidAccessor(() => InvalidValue);
        m.SetValueIsInvalidAccessor(_ => InvalidValue);
        m.SetValueMustBeANumberAccessor(_ => InvalidValue);
        m.SetNonPropertyValueMustBeANumberAccessor(() => InvalidValue);
    }

    private static string InvalidValue => ApiText.Text("Errors.Validation.InvalidValue");

    private static readonly Regex Cyrillic = new("[\\u0400-\\u04FF]", RegexOptions.Compiled);

    /// <summary>
    /// Текст помилки для відповіді 400: власні (українські) повідомлення залишаються, порожні та технічні англійські
    /// (винятки серіалізатора тощо) замінюються на «Некоректне значення».
    /// </summary>
    public static string Message(string? raw, string invalidValue) =>
        string.IsNullOrWhiteSpace(raw) || !Cyrillic.IsMatch(raw) ? invalidValue : raw;

    private sealed class LocalizedValidationMetadataProvider : IValidationMetadataProvider
    {
        public void CreateValidationMetadata(ValidationMetadataProviderContext context)
        {
            foreach (var a in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
            {
                if (!string.IsNullOrEmpty(a.ErrorMessageResourceName)) continue;
                string? key = a switch
                {
                    RequiredAttribute => nameof(Texts.Required),
                    StringLengthAttribute => nameof(Texts.StringLength),
                    MaxLengthAttribute => nameof(Texts.MaxLength),
                    MinLengthAttribute => nameof(Texts.MinLength),
                    RangeAttribute => nameof(Texts.Range),
                    RegularExpressionAttribute or EmailAddressAttribute or PhoneAttribute or UrlAttribute => nameof(Texts.Format),
                    _ => null
                };
                // власне ErrorMessage атрибута (вже українське) не чіпаємо
                if (key == null || HasCustomMessage(a)) continue;
                a.ErrorMessageResourceType = typeof(Texts);
                a.ErrorMessageResourceName = key;
            }
        }

        private static bool HasCustomMessage(ValidationAttribute a)
        {
            // ErrorMessage повертає null, якщо його не задано явно
            try { return !string.IsNullOrEmpty(a.ErrorMessage); } catch { return false; }
        }
    }
}
