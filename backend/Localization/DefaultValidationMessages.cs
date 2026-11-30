using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace Storefront.Api.Localization
{
    /// <summary>
    /// A message, in Portuguese and translatable, for every validation attribute
    /// that was written without one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A bare <c>[MaxLength(100)]</c> answers with .NET's own sentence, in English,
    /// whatever the shop's language: "The field StoreName must be a string or array
    /// type with a maximum length of '100'." Only attributes that carry an
    /// <c>ErrorMessage</c> go through the localizer, so each one without gets its
    /// kind's sentence here - looked up in SharedResource like any other.
    /// </para>
    /// <para>
    /// None of them names the field: .NET would fill in the property's name, in
    /// English and in PascalCase. The response's errors are keyed by field
    /// already, and the admin screen puts the field's own label in front.
    /// </para>
    /// </remarks>
    public sealed class DefaultValidationMessages : IValidationMetadataProvider
    {
        // In each, {1} is the attribute's first argument - the length, the
        // minimum - and {2} its second; {0}, the field's name, is left out.

        /// <summary>The sentence for a <see cref="RequiredAttribute"/>.</summary>
        public const string Required = "Campo obrigatório.";

        /// <summary>The sentence for a <see cref="MaxLengthAttribute"/> or <see cref="StringLengthAttribute"/>.</summary>
        public const string MaxLength = "Use no máximo {1} caracteres.";

        /// <summary>The sentence for a <see cref="MinLengthAttribute"/> - on this API, a list of items.</summary>
        public const string MinLength = "Informe ao menos {1} item(ns).";

        /// <summary>The sentence for a <see cref="RangeAttribute"/>.</summary>
        public const string Range = "Informe um valor entre {1} e {2}.";

        /// <summary>The sentence for any other attribute.</summary>
        public const string Invalid = "Valor inválido.";

        /// <summary>Every sentence above, for the test that checks each is translated.</summary>
        public static readonly IReadOnlyList<string> All = [Required, MaxLength, MinLength, Range, Invalid];

        public void CreateValidationMetadata(ValidationMetadataProviderContext context)
        {
            foreach (var attribute in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
            {
                if (attribute.ErrorMessage != null || attribute.ErrorMessageResourceName != null)
                    continue;

                attribute.ErrorMessage = attribute switch
                {
                    RequiredAttribute => Required,
                    MaxLengthAttribute or StringLengthAttribute => MaxLength,
                    MinLengthAttribute => MinLength,
                    RangeAttribute => Range,
                    _ => Invalid,
                };
            }
        }
    }
}
