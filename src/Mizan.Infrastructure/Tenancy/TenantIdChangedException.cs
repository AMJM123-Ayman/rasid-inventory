namespace Mizan.Infrastructure.Tenancy;

public sealed class TenantIdChangedException(string message) : InvalidOperationException(message);
