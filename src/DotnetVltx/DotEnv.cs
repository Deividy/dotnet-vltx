namespace DotnetVltx;

/// <summary>
/// A small <c>.env</c> reader, for <c>VLTX_FILE</c>, <c>VLTX_KEY_FILE</c> and <c>VLTX_PASSPHRASE</c>: the
/// vltx CLI loads the <c>.env</c> of the current directory, and .NET has no dotenv of its own.
/// </summary>
public static class DotEnv {
    /// <summary>The default name of the file.</summary>
    public const string DefaultFilename = ".env";

    /// <summary>
    /// Loads a <c>.env</c> file into the environment of the process, as <c>dotenv.config()</c>: a variable
    /// that is already set is kept. A missing file is fine.
    /// </summary>
    /// <param name="filename">Default: <c>.env</c> in the current directory.</param>
    /// <returns>What the file has.</returns>
    public static IReadOnlyDictionary<string, string> Config(string? filename = null) {
        var values = Parse(filename ?? Path.Combine(Directory.GetCurrentDirectory(), DefaultFilename));

        foreach (var (name, value) in values) {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))) {
                Environment.SetEnvironmentVariable(name, value);
            }
        }

        return values;
    }

    /// <summary>
    /// Reads the <c>NAME=value</c> lines of a <c>.env</c> file (quotes, <c>export</c> and <c>#</c> comment
    /// lines allowed) without changing the environment. A missing file is empty.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Parse(string filename) {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(filename)) {
            return values;
        }

        foreach (var line in File.ReadLines(filename)) {
            var entry = line.Trim();
            if (entry.StartsWith("export ", StringComparison.Ordinal)) {
                entry = entry["export ".Length..].TrimStart();
            }

            var equals = entry.IndexOf('=');
            if (equals <= 0 || entry.StartsWith('#')) {
                continue;
            }

            var value = entry[(equals + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0]) {
                value = value[1..^1];
            }

            values[entry[..equals].Trim()] = value;
        }

        return values;
    }
}
