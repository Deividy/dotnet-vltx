namespace DotnetVltx;

/// <summary>
/// The options of a vault: the vault file, the private key and a logger. As <c>VltxConfig</c> of vltx.
/// </summary>
public sealed record VltxConfig {
    /// <summary>The vault file (safe to commit).</summary>
    public string? Filename { get; init; }

    /// <summary>The RSA private key file (never commit it). Needed to read secrets.</summary>
    public string? PrivateKeyFilename { get; init; }

    /// <summary>The RSA private key (PEM), instead of <see cref="PrivateKeyFilename"/>.</summary>
    public string? PrivateKey { get; init; }

    /// <summary>The passphrase of the private key, when it has one.</summary>
    public string? Passphrase { get; init; }

    /// <summary>Where the vault says what it does. Default: nowhere.</summary>
    public Logger? Logger { get; init; }

    /// <summary>The name of the vault in <see cref="Vltx.Setup"/>. Default: <c>vltx</c>.</summary>
    public string? Alias { get; init; }

    // The key and its passphrase must not end up in a log through the record's ToString().
    private bool PrintMembers(System.Text.StringBuilder builder) {
        builder.Append("Filename = ").Append(Filename);
        builder.Append(", PrivateKeyFilename = ").Append(PrivateKeyFilename);
        builder.Append(", PrivateKey = ").Append(PrivateKey is null ? "(none)" : "***");
        builder.Append(", Passphrase = ").Append(Passphrase is null ? "(none)" : "***");
        builder.Append(", Alias = ").Append(Alias);
        return true;
    }
}
