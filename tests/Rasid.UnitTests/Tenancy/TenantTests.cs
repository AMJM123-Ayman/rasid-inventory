using Rasid.Domain.Tenancy;
using Rasid.Domain.Warehouses;
using Xunit;

namespace Rasid.UnitTests.Tenancy;

public sealed class TenantTests
{
    [Fact]
    public void Egyptian_company_defaults()
    {
        var tenant = Tenant.Create("El Nour Trading", Country.Egypt, "ar");

        Assert.Equal("EGP", tenant.Currency);
        Assert.Equal(14m, tenant.VatRate);
        Assert.Equal("Africa/Cairo", tenant.TimeZone);
    }

    [Fact]
    public void Saudi_company_defaults()
    {
        var tenant = Tenant.Create("Al Waha Supplies", Country.SaudiArabia, "en");

        Assert.Equal("SAR", tenant.Currency);
        Assert.Equal(15m, tenant.VatRate);
        Assert.Equal("Asia/Riyadh", tenant.TimeZone);
    }

    [Fact]
    public void Company_name_is_trimmed()
    {
        Assert.Equal("El Nour", Tenant.Create("  El Nour ", Country.Egypt, "ar").Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Company_needs_a_name(string name)
    {
        Assert.Throws<ArgumentException>(() => Tenant.Create(name, Country.Egypt, "ar"));
    }

    [Fact]
    public void Only_arabic_and_english_are_supported()
    {
        Assert.Throws<ArgumentException>(() => Tenant.Create("El Nour", Country.Egypt, "fr"));
    }

    [Fact]
    public void Warehouse_code_is_trimmed_and_upper_cased()
    {
        Assert.Equal("WH-1", Warehouse.Create(" wh-1 ", "Main").Code);
    }

    [Fact]
    public void Warehouse_rejects_empty_name()
    {
        Assert.Throws<ArgumentException>(() => Warehouse.Create("WH-1", "  "));
    }

    [Fact]
    public void Warehouse_rejects_a_code_longer_than_20()
    {
        Assert.Throws<ArgumentException>(() => Warehouse.Create(new string('A', 21), "Main"));
    }

    [Fact]
    public void New_warehouse_is_active()
    {
        Assert.True(Warehouse.Create("WH-1", "Main").IsActive);
    }
}
