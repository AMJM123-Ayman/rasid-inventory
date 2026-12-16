namespace Rasid.Domain;

/// <summary>Checks for numbers that are stored as decimal(18,2) money and decimal(18,3) quantities.</summary>
public static class Amounts
{
    public static decimal Money(decimal value, decimal max, string paramName)
    {
        if (value < 0 || value > max || decimal.Round(value, 2) != value)
        {
            throw new ArgumentOutOfRangeException(paramName, $"Must be between 0 and {max} with at most 2 decimals.");
        }

        return value;
    }

    public static decimal Quantity(decimal value, decimal max, string paramName, bool allowZero = false)
    {
        if (value < 0 || (value == 0 && !allowZero) || value > max || decimal.Round(value, 3) != value)
        {
            throw new ArgumentOutOfRangeException(paramName, $"Must be {(allowZero ? "0" : "more than 0")} to {max} with at most 3 decimals.");
        }

        return value;
    }
}
