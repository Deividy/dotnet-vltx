using Microsoft.Extensions.Configuration;

namespace DotnetVltx;

/// <summary><c>{vltx:key}</c> references in the settings of an app (not in the original: .NET only).</summary>
public static class VltxConfigurationExtensions {
    /// <summary>
    /// Replaces every <c>{vltx:key}</c> in the settings with that secret of the vault, e.g.
    /// <c>"Password": "{vltx:smtp.password}"</c> or <c>"Server=db;Password={vltx:db.password}"</c>.
    /// </summary>
    /// <remarks>
    /// Call it after every other source: it reads the settings as they are now, and adds the resolved values
    /// on top of them. With no reference in the settings the vault is not opened (no key needed). A reference
    /// that cannot be resolved throws: an app must not start with a missing secret.
    /// </remarks>
    /// <param name="configuration">The settings, e.g. <c>builder.Configuration</c>.</param>
    /// <param name="opts">
    /// The vault. What is left out comes from the environment (<see cref="Env.GetConfig"/>).
    /// </param>
    /// <exception cref="InvalidOperationException">A reference cannot be resolved.</exception>
    public static IConfigurationManager AddVltx(this IConfigurationManager configuration, VltxConfig? opts = null) {
        ArgumentNullException.ThrowIfNull(configuration);

        var references = configuration.AsEnumerable()
            .Where(setting => setting.Value?.Contains(Vltx.ReferenceStart, StringComparison.Ordinal) == true)
            .ToList();
        if (references.Count == 0) {
            return configuration;
        }

        using var vault = Vltx.OpenForReading(Env.GetConfig(opts));

        var resolved = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in references) {
            try {
                resolved[setting.Key] = vault.Resolve(setting.Value!);
            } catch (Exception ex) when (ex is KeyNotFoundException or FormatException) {
                throw new InvalidOperationException($"vltx: {setting.Key}: {ex.Message}", ex);
            }
        }

        configuration.AddInMemoryCollection(resolved);
        return configuration;
    }
}
