namespace Rasid.Domain;

internal static class Text
{
    public static string Required(string? value, int maxLength, string paramName)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("A value is required.", paramName);
        }

        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Must be at most {maxLength} characters.", paramName);
        }

        return trimmed;
    }
}
