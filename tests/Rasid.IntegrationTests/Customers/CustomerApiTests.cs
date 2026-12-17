using System.Net;
using Rasid.Application.Common;
using Rasid.Application.Customers;
using Rasid.IntegrationTests.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Customers;

[Collection(ApiCollection.Name)]
public sealed class CustomerApiTests(RasidApiFactory factory)
{
    [Fact]
    public async Task Customer_is_created_and_found_by_name_or_phone()
    {
        var company = await TestCompany.CreateAsync(factory);
        await company.Owner.PostJsonAsync("/api/v1/customers", new { name = "ورشة الأمل", phone = "01001234567" });
        await company.Owner.PostJsonAsync("/api/v1/customers", new { name = "Nile Motors" });

        var byName = await (await company.Owner.GetPathAsync("/api/v1/customers?q=الأمل")).ReadAsync<PagedResult<CustomerDto>>();
        var byPhone = await (await company.Owner.GetPathAsync("/api/v1/customers?q=1234")).ReadAsync<PagedResult<CustomerDto>>();

        Assert.Equal("ورشة الأمل", Assert.Single(byName.Items).Name);
        Assert.Equal("01001234567", Assert.Single(byPhone.Items).Phone);
    }

    [Fact]
    public async Task Stale_edit_is_409_and_a_missing_name_is_400()
    {
        var company = await TestCompany.CreateAsync(factory);
        var customer = await (await company.Owner.PostJsonAsync("/api/v1/customers", new { name = "Nile Motors" })).ReadAsync<CustomerDto>();
        await company.Owner.PutJsonAsync($"/api/v1/customers/{customer.Id}", new { name = "Nile Motors Co", version = customer.Version });

        var stale = await company.Owner.PutJsonAsync($"/api/v1/customers/{customer.Id}", new { name = "Old", version = customer.Version });
        var noName = await company.Owner.PostJsonAsync("/api/v1/customers", new { name = " " });

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noName.StatusCode);
    }
}
