using Rasid.Application.Security;
using Rasid.Domain.Tenancy;
using Xunit;
using static Rasid.Application.Security.Permission;

namespace Rasid.UnitTests.Security;

public sealed class RolePermissionsTests
{
    [Fact]
    public void Owner_has_every_permission()
    {
        Assert.True(RolePermissions.For(Role.Owner).SetEquals(Enum.GetValues<Permission>()));
    }

    [Fact]
    public void Storekeeper_permissions_match_the_spec_table()
    {
        Assert.True(RolePermissions.For(Role.Storekeeper).SetEquals(
            [ManageCatalog, ReadCatalog, PostStock, ReadStock, ReadLowStock]));
    }

    [Fact]
    public void Accountant_permissions_match_the_spec_table()
    {
        Assert.True(RolePermissions.For(Role.Accountant).SetEquals(
            [ReadCatalog, ReadStock, ManageCustomers, ManageInvoices, ReadSalesDashboard, ReadLowStock]));
    }
}
