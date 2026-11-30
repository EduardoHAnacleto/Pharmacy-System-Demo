using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.Extensions.Localization;

namespace Storefront.Api.Localization
{
    /// <summary>
    /// The model binder's own messages, and a body that does not parse, in the
    /// request's language.
    /// </summary>
    /// <remarks>
    /// DefaultValidationMessages covers the validation attributes. These are the
    /// errors before validation: "The value 'abc' is not valid for Price.", and
    /// System.Text.Json's "The JSON value could not be converted to
    /// System.Decimal. Path: $.deliveryFee | LineNumber: 0 ..." - English whatever
    /// the shop's language, and the second one an internal detail. Like the
    /// others, none names the field; the response keys each error by it.
    /// </remarks>
    public static class LocalizedModelBinding
    {
        /// <summary>Replaces each of .NET's model-binding sentences with a translatable one.</summary>
        public static void UseLocalizedMessages(
            this DefaultModelBindingMessageProvider messages, IStringLocalizer localizer)
        {
            messages.SetMissingBindRequiredValueAccessor(_ => localizer["Campo obrigatório."]);
            messages.SetMissingKeyOrValueAccessor(() => localizer["Campo obrigatório."]);
            messages.SetMissingRequestBodyRequiredValueAccessor(() => localizer["O corpo da requisição é obrigatório."]);
            messages.SetValueMustNotBeNullAccessor(_ => localizer["Campo obrigatório."]);
            messages.SetAttemptedValueIsInvalidAccessor((value, _) => localizer["O valor '{0}' é inválido.", value]);
            messages.SetNonPropertyAttemptedValueIsInvalidAccessor(value => localizer["O valor '{0}' é inválido.", value]);
            messages.SetUnknownValueIsInvalidAccessor(_ => localizer["Valor inválido."]);
            messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => localizer["Valor inválido."]);
            messages.SetValueIsInvalidAccessor(value => localizer["O valor '{0}' é inválido.", value]);
            messages.SetValueMustBeANumberAccessor(_ => localizer["Informe um número."]);
            messages.SetNonPropertyValueMustBeANumberAccessor(() => localizer["Informe um número."]);
        }

        /// <summary>
        /// MVC's own 400 for an invalid model, with one change: an error that carries
        /// no message reads "Valor inválido." in the request's language, instead of
        /// MVC's fixed English "The input was not valid.".
        /// </summary>
        /// <remarks>
        /// A JSON body that does not parse is such an error: with
        /// <c>AllowInputFormatterExceptionMessages</c> off (Program.cs), System.Text.Json's
        /// own text - a type name, a byte position - is kept out of the response.
        /// </remarks>
        public static IActionResult InvalidModelState(ActionContext context)
        {
            var services = context.HttpContext.RequestServices;
            var localizer = services.GetRequiredService<IStringLocalizer<SharedResource>>();

            foreach (var entry in context.ModelState.Values)
            {
                for (var i = 0; i < entry.Errors.Count; i++)
                {
                    if (string.IsNullOrEmpty(entry.Errors[i].ErrorMessage))
                        entry.Errors[i] = new ModelError(localizer["Valor inválido."]);
                }
            }

            var problem = services.GetRequiredService<ProblemDetailsFactory>()
                .CreateValidationProblemDetails(context.HttpContext, context.ModelState);

            return new BadRequestObjectResult(problem)
            {
                ContentTypes = { "application/problem+json", "application/problem+xml" },
            };
        }
    }
}
