using Chakra.BuildingBlocks.Core.Common;
using Microsoft.Extensions.Options;

namespace Chakra.BuildingBlocks.Core.Options;

/// <summary>
/// Fail-fast validator ensuring <see cref="JwtOptions.Secret"/> is non-empty, meets minimum length,
/// and is not left as a template placeholder.
/// </summary>
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        if (ConfigurationSecrets.IsPlaceholder(options.Secret))
        {
            return ValidateOptionsResult.Fail(
                "JwtSettings:Secret must be replaced with a non-placeholder cryptographic key before startup.");
        }

        if (options.Secret.Length < 32)
        {
            return ValidateOptionsResult.Fail(
                "JwtSettings:Secret must be at least 32 characters long.");
        }

        return ValidateOptionsResult.Success;
    }
}
