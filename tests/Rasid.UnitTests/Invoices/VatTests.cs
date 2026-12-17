using System.Globalization;
using Rasid.Domain.Invoices;
using Xunit;

namespace Rasid.UnitTests.Invoices;

public sealed class VatTests
{
    [Theory]
    [InlineData("1", "114", "14", "114", "14", "100")]
    [InlineData("1", "115", "15", "115", "15", "100")]
    [InlineData("1", "10", "14", "10", "1.23", "8.77")] // 10 * 14 / 114 = 1.2280...
    [InlineData("3", "950", "14", "2850", "350", "2500")]
    [InlineData("2.5", "95.5", "14", "238.75", "29.32", "209.43")] // 238.75 * 14 / 114 = 29.3201...
    [InlineData("4", "50", "0", "200", "0", "200")]
    public void Splits_a_price_that_includes_vat(string qty, string price, string rate, string total, string vat, string net)
    {
        var amounts = Vat.Split(D(qty), D(price), D(rate));

        Assert.Equal(new LineAmounts(D(total), D(vat), D(net)), amounts);
    }

    [Theory]
    [InlineData("0.5", "0.01", "0.01")] // 0.005: to-even rounding would give 0.00
    [InlineData("1.5", "0.03", "0.05")] // 0.045: to-even rounding would give 0.04
    public void Half_a_piaster_rounds_up(string qty, string price, string total)
    {
        Assert.Equal(D(total), Vat.Split(D(qty), D(price), 0).Total);
    }

    [Fact]
    public void Net_and_vat_always_add_up_to_the_line_total()
    {
        for (var cents = 1; cents <= 5000; cents++)
        {
            var amounts = Vat.Split(1, cents / 100m, 14);
            Assert.Equal(amounts.Total, amounts.Net + amounts.Vat);
        }
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("101")]
    public void Refuses_a_rate_outside_0_to_100(string rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Vat.Split(1, 10, D(rate)));
    }

    // InlineData cannot hold decimals; a double such as 0.03 would arrive as 0.0299999...
    private static decimal D(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
