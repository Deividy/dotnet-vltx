namespace DotnetVltx;

// Port of src/core/env.ts of https://github.com/brpvieira/vltx

/// <summary>The options of a vault from the environment, as the vltx CLI reads them.</summary>
public static class Env {
    /// <summary>The variable with the path of the vault file.</summary>
    public const string FileVariable = "VLTX_FILE";

    /// <summary>The variable with the path of the private key file.</summary>
    public const string KeyFileVariable = "VLTX_KEY_FILE";

    /// <summary>The variable with the passphrase of the private key.</summary>
    public const string PassphraseVariable = "VLTX_PASSPHRASE";

    /// <summary>The default name of the vault file.</summary>
    public const string DefaultFilename = ".vltx";

    /// <summary>The default name of the private key file.</summary>
    public const string DefaultPrivateKeyFilename = ".vltx.rsa";

    /// <summary>
    /// Fills in what <paramref name="overrides"/> leaves out: the vault file is <c>Filename</c>, then
    /// <c>VLTX_FILE</c>, then <c>.vltx</c> in the current directory; the key file is
    /// <c>PrivateKeyFilename</c>, then <c>VLTX_KEY_FILE</c>, then <c>.vltx.rsa</c>; the passphrase is
    /// <c>Passphrase</c>, then <c>VLTX_PASSPHRASE</c>.
    /// </summary>
    public static VltxConfig GetConfig(VltxConfig? overrides = null) {
        overrides ??= new VltxConfig();
        var cwd = Directory.GetCurrentDirectory();

        return overrides with {
            Filename = NotEmpty(overrides.Filename)
                ?? Variable(FileVariable)
                ?? Path.Combine(cwd, DefaultFilename),
            PrivateKeyFilename = NotEmpty(overrides.PrivateKeyFilename)
                ?? Variable(KeyFileVariable)
                ?? Path.Combine(cwd, DefaultPrivateKeyFilename),
            Passphrase = NotEmpty(overrides.Passphrase) ?? Variable(PassphraseVariable),
        };
    }

    private static string? Variable(string name) => NotEmpty(Environment.GetEnvironmentVariable(name));

    private static string? NotEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
