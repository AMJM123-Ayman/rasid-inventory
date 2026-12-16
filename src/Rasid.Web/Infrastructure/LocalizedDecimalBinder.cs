using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Binders;

namespace Rasid.Web.Infrastructure;

/// <summary>
/// Reads numbers typed on an Arabic keyboard: ٠-٩ and ۰-۹ digits, the Arabic decimal mark ٫ and thousands mark ٬.
/// Without this "١٢" in a quantity box is rejected as not a number.
/// </summary>
public sealed class LocalizedDecimalBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var value = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (value == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, value);
        var text = Normalize(value.FirstValue);
        if (text.Length == 0)
        {
            // Empty box: null for decimal?, and [Required] reports it in the page language.
            return Task.CompletedTask;
        }

        if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
        {
            bindingContext.Result = ModelBindingResult.Success(number);
        }
        else
        {
            bindingContext.ModelState.TryAddModelError(
                bindingContext.ModelName,
                bindingContext.ModelMetadata.ModelBindingMessageProvider.AttemptedValueIsInvalidAccessor(value.FirstValue ?? "", bindingContext.ModelMetadata.GetDisplayName()));
        }

        return Task.CompletedTask;
    }

    public static string Normalize(string? input)
    {
        var builder = new StringBuilder(input?.Length ?? 0);
        foreach (var c in (input ?? "").Trim())
        {
            builder.Append(c switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (c - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (c - '\u06F0')),
                '\u066B' => '.',
                // A Latin comma is left in, so "1,5" is refused instead of quietly becoming 15.
                '\u066C' or ' ' => '\0',
                _ => c,
            });
        }

        return builder.Replace("\0", "").ToString();
    }
}

public sealed class LocalizedDecimalBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.UnderlyingOrModelType == typeof(decimal) && context.BindingInfo.BindingSource != BindingSource.Body
            ? new LocalizedDecimalBinder()
            : null;
}
