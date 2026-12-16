using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace Rasid.Web.Infrastructure;

/// <summary>MVC's own "the value is not valid" messages, in the page language instead of English.</summary>
public sealed class TranslatedBindingMessages(IStringLocalizerFactory factory) : IConfigureOptions<MvcOptions>
{
    public void Configure(MvcOptions options)
    {
        var text = factory.Create(typeof(SharedResource));
        var messages = options.ModelBindingMessageProvider;
        messages.SetAttemptedValueIsInvalidAccessor((_, field) => text["NotValid", field]);
        messages.SetNonPropertyAttemptedValueIsInvalidAccessor(_ => text["NotValidValue"]);
        messages.SetUnknownValueIsInvalidAccessor(field => text["NotValid", field]);
        messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => text["NotValidValue"]);
        messages.SetValueIsInvalidAccessor(_ => text["NotValidValue"]);
        messages.SetValueMustBeANumberAccessor(field => text["NotValid", field]);
        messages.SetNonPropertyValueMustBeANumberAccessor(() => text["NotValidValue"]);
        messages.SetValueMustNotBeNullAccessor(field => text["Required", field]);
        messages.SetMissingBindRequiredValueAccessor(field => text["Required", field]);
        messages.SetMissingKeyOrValueAccessor(() => text["NotValidValue"]);
        messages.SetMissingRequestBodyRequiredValueAccessor(() => text["NotValidValue"]);
    }
}
