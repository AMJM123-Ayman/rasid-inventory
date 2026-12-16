using System.Collections.Frozen;
using Rasid.Domain.Tenancy;
using static Rasid.Application.Security.Permission;

namespace Rasid.Application.Security;

/// <summary>The one place that says which role may do what. Endpoints ask for a permission, never a role.</summary>
public static class RolePermissions
{
    private static readonly FrozenDictionary<Role, FrozenSet<Permission>> Map = new Dictionary<Role, FrozenSet<Permission>>
    {
        [Role.Owner] = Enum.GetValues<Permission>().ToFrozenSet(),
        [Role.Storekeeper] = new[] { ManageCatalog, ReadCatalog, PostStock, ReadStock, ReadLowStock }.ToFrozenSet(),
        [Role.Accountant] = new[] { ReadCatalog, ReadStock, ManageCustomers, ManageInvoices, ReadSalesDashboard, ReadLowStock }.ToFrozenSet(),
    }.ToFrozenDictionary();

    public static IReadOnlySet<Permission> For(Role role) => Map[role];
}
