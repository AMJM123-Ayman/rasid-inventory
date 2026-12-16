using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Rasid.Infrastructure.Persistence;

public static class DbUpdateExceptionExtensions
{
    // 2601: duplicate key in a unique index. 2627: duplicate key in a unique constraint.
    public static bool IsUniqueViolation(this DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };
}
