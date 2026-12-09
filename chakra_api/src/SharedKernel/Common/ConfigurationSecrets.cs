namespace SharedKernel.Common;

/// <summary>
/// Helper for detecting placeholder or default secret values in configuration.
/// </summary>
public static class ConfigurationSecrets
{
    /// <summary>
    /// Determines whether a configured secret value is empty or uses a template placeholder.
    /// </summary>
    /// <param name="value">Configured secret value.</param>
    /// <returns><c>true</c> if the value is a placeholder or empty; otherwise <c>false</c>.</returns>
    public static bool IsPlaceholder(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            || value.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("placeholder", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("DevelopmentOnly", StringComparison.OrdinalIgnoreCase)
            || value.Equals("sk-...", StringComparison.OrdinalIgnoreCase);
    }
}
