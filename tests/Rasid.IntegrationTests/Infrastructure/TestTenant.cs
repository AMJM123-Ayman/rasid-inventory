using Rasid.Application.Abstractions;
using Rasid.Domain.Tenancy;

namespace Rasid.IntegrationTests.Infrastructure;

internal sealed class TestTenant : ICurrentTenant
{
    private readonly Guid _tenantId;

    private TestTenant(Guid tenantId) => _tenantId = tenantId;

    public static TestTenant None { get; } = new(Guid.Empty);

    public static TestTenant For(Guid tenantId) => new(tenantId);

    public bool HasTenant => _tenantId != Guid.Empty;

    public Guid TenantId => HasTenant ? _tenantId : throw new InvalidOperationException("No company in context.");

    public bool HasUser => false;

    public Guid UserId => Guid.Empty;

    public Role Role => Role.Owner;
}
