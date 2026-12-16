using System.ComponentModel.DataAnnotations;
using System.Text;

namespace Rasid.Infrastructure.Identity;

public sealed class JwtOptions : IValidatableObject
{
    public const string Section = "Jwt";

    [Required]
    public string Issuer { get; set; } = "rasid";

    [Required]
    public string Audience { get; set; } = "rasid";

    [Required]
    public string SigningKey { get; set; } = "";

    [Range(5, 24 * 60)]
    public int LifetimeMinutes { get; set; } = 60;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // HS256 needs a key at least as long as its 256-bit output to be worth anything.
        if (Encoding.UTF8.GetByteCount(SigningKey) < 32)
        {
            yield return new ValidationResult("Jwt:SigningKey must be at least 32 bytes.", [nameof(SigningKey)]);
        }
    }
}
