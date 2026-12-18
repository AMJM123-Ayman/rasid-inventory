namespace Rasid.Domain.Tenancy;

public sealed class Tenant
{
    public const int NameMaxLength = 100;

    private static readonly string[] Languages = ["ar", "en"];

    private Tenant()
    {
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public Country Country { get; private set; }
    public string Currency { get; private set; } = "";
    public decimal VatRate { get; private set; }
    public string TimeZone { get; private set; } = "";
    public string DefaultLanguage { get; private set; } = "";
    public bool IsDemo { get; private set; }

    /// <summary>The local day the demo company was filled. Null for real companies.</summary>
    public DateOnly? DemoSeededOn { get; private set; }

    public static Tenant Create(string name, Country country, string defaultLanguage)
    {
        var (currency, vatRate, timeZone) = Defaults(country);
        return new Tenant
        {
            Id = Guid.CreateVersion7(),
            Name = Text.Required(name, NameMaxLength, nameof(name)),
            Country = country,
            Currency = currency,
            VatRate = vatRate,
            TimeZone = timeZone,
            DefaultLanguage = Languages.Contains(defaultLanguage)
                ? defaultLanguage
                : throw new ArgumentException("Language must be ar or en.", nameof(defaultLanguage)),
        };
    }

    /// <summary>The sample company shown on the live demo. It is wiped and filled again on a later day.</summary>
    public static Tenant CreateDemo(string name, Country country, string defaultLanguage)
    {
        var tenant = Create(name, country, defaultLanguage);
        tenant.IsDemo = true;
        return tenant;
    }

    /// <summary>Set last, after every sample row is in: a fill that fails half way is redone on the next click.</summary>
    public void MarkDemoSeeded(DateOnly day) =>
        DemoSeededOn = IsDemo ? day : throw new InvalidOperationException("Only the demo company is filled with sample data.");

    /// <summary>Below 100: the database check is the same, and a 100% VAT rate is not a real one.</summary>
    public const decimal MaxVatRate = 99.99m;

    /// <summary>
    /// Country, currency and time zone stay as set at sign-up: issued invoices, invoice years and daily summaries
    /// were worked out with them. A new VAT rate applies to invoices issued from now on.
    /// </summary>
    public void UpdateSettings(string name, decimal vatRate, string defaultLanguage)
    {
        if (vatRate is < 0 or > MaxVatRate || decimal.Round(vatRate, 2) != vatRate)
        {
            throw new ArgumentOutOfRangeException(nameof(vatRate), vatRate, "VAT rate must be 0 to 99.99 with at most 2 decimals.");
        }

        Name = Text.Required(name, NameMaxLength, nameof(name));
        VatRate = vatRate;
        DefaultLanguage = Languages.Contains(defaultLanguage)
            ? defaultLanguage
            : throw new ArgumentException("Language must be ar or en.", nameof(defaultLanguage));
    }

    private static (string Currency, decimal VatRate, string TimeZone) Defaults(Country country) => country switch
    {
        Country.Egypt => ("EGP", 14m, "Africa/Cairo"),
        Country.SaudiArabia => ("SAR", 15m, "Asia/Riyadh"),
        _ => throw new ArgumentOutOfRangeException(nameof(country), country, "Unsupported country."),
    };
}
