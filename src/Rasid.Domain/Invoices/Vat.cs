namespace Rasid.Domain.Invoices;

public readonly record struct LineAmounts(decimal Total, decimal Vat, decimal Net);

/// <summary>Prices include VAT, so VAT is taken out of each line and rounded there (ADR 0007).</summary>
public static class Vat
{
    public const decimal MaxRate = 100m;

    public static LineAmounts Split(decimal quantity, decimal unitPrice, decimal rate)
    {
        if (rate < 0 || rate > MaxRate)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), $"VAT rate must be between 0 and {MaxRate}.");
        }

        var total = Round(quantity * unitPrice);
        var vat = Round(total * rate / (100m + rate));
        return new LineAmounts(total, vat, total - vat);
    }

    // AwayFromZero is how receipts round by hand: 0.005 becomes 0.01. .NET's default would make it 0.00.
    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
