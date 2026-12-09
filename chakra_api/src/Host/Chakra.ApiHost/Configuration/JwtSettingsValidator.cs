using Chakra.BuildingBlocks.Core.Common;
using Microsoft.Extensions.Options;

namespace Chakra.ApiHost.Configuration;

/// <summary>
/// Fail-fast validator ensuring <see cref="JwtSettings.Secret"/> is not left as a template placeholder.
/// </summary>
public sealed class JwtSettingsValidator : IValidateOptions<JwtSettings>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, JwtSettings options)
    {
        if (ConfigurationSecrets.IsPlaceholder(options.Secret))
        {
            return ValidateOptionsResult.Fail(
                "JwtSettings:Secret must be replaced with a non-placeholder cryptographic key before startup.");
        }

        return ValidateOptionsResult.Success;
    }
}
