namespace Rasid.Web.Infrastructure;

/// <summary>Reads the base64 row version a client sends back with an edit.</summary>
public static class RowVersion
{
    public static bool TryParse(string? value, out byte[] version)
    {
        version = new byte[8];
        // SQL Server rowversion is 8 bytes; base64 of that is 12 characters, so anything long is not one.
        return value is { Length: > 0 and <= 32 }
            && Convert.TryFromBase64String(value, version, out var written)
            && written == 8;
    }
}
