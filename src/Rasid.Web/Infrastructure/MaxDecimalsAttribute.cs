using System.ComponentModel.DataAnnotations;

namespace Rasid.Web.Infrastructure;

/// <summary>Money is stored with 2 decimals and quantities with 3; more would be rounded away silently.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class MaxDecimalsAttribute(int places) : ValidationAttribute("{0} has too many decimals.")
{
    public int Places { get; } = places;

    public override bool IsValid(object? value) => value is not decimal d || decimal.Round(d, Places) == d;

    public override string FormatErrorMessage(string name) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, ErrorMessageString, name, Places);
}
