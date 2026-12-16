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

    private static (string Currency, decimal VatRate, string TimeZone) Defaults(Country country) => country switch
    {
        Country.Egypt => ("EGP", 14m, "Africa/Cairo"),
        Country.SaudiArabia => ("SAR", 15m, "Asia/Riyadh"),
        _ => throw new ArgumentOutOfRangeException(nameof(country), country, "Unsupported country."),
    };
}
