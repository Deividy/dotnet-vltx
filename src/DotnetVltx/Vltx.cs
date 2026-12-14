using System.Collections;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DotnetVltx;

/// <summary>
/// A vltx vault: secrets encrypted with RSA in a file that is safe to commit. The public key, in the vault
/// file, adds secrets; only the private key reads them.
/// </summary>
/// <remarks>
/// <para>
/// A .NET port of <see href="https://github.com/brpvieira/vltx">vltx</see>, with the same
/// file format and the same names: a vault written by one is read by the other.
/// </para>
/// <para>
/// Use a factory: <see cref="OpenForReading"/> to decrypt, <see cref="OpenForWriting"/> to add or replace
/// secrets (no private key needed), <see cref="Init"/> to create a vault, or <see cref="Setup"/> for the
/// vault of the environment, once per process.
/// </para>
/// <para>
/// The vault is a map of key to entry: enumerating it gives the encrypted entries, never the values. Use
/// <see cref="Decrypt"/> for a value.
/// </para>
/// </remarks>
public sealed class Vltx : IEnumerable<KeyValuePair<string, BaseEntry>>, IDisposable {
    /// <summary>
    /// The largest value (UTF-8 bytes) stored as an RSA secret; larger values are stored with AES-256-GCM.
    /// </summary>
    public const int MaxSecretBytes = 430;

    /// <summary>How a secret is referenced inside another value: <c>{vltx:key}</c>. See <see cref="Resolve"/>.</summary>
    public const string ReferenceStart = "{vltx:";

    private const char ReferenceEnd = '}';
    private const string DefaultAlias = "vltx";

    private static readonly Dictionary<string, Vltx> s_vaults = new(StringComparer.Ordinal);

    private readonly Dictionary<string, BaseEntry> _secrets = new(StringComparer.Ordinal);
    private readonly Logger _logger;
    private readonly object _lock = new();
    private RSA? _publicKey;
    private RSA? _privateKey;

    /// <summary>
    /// Creates a vault: reads <see cref="VltxConfig.Filename"/> when the file exists, then loads the private
    /// key, when the options have one. Prefer a factory: <see cref="OpenForReading"/>,
    /// <see cref="OpenForWriting"/>, <see cref="Open"/>, <see cref="Init"/>.
    /// </summary>
    public Vltx(VltxConfig opts) {
        ArgumentNullException.ThrowIfNull(opts);

        _logger = opts.Logger ?? Logger.Noop;
        if (!string.IsNullOrEmpty(opts.Filename)) {
            Filename = opts.Filename;
            TryRead();
        }

        try {
            Unlock(opts);
        } catch {
            Dispose();
            throw;
        }
    }

    /// <summary>The vault file.</summary>
    public string? Filename { get; }

    /// <summary>True when the vault file was read.</summary>
    public bool Loaded { get; private set; }

    /// <summary>The public key, from the vault file or from the private key.</summary>
    public RSA? PublicKey => _publicKey;

    /// <summary>True when secrets can be added: the vault has a public key.</summary>
    public bool CanEncrypt => _publicKey is not null;

    /// <summary>True when secrets can be read: the vault has a private key.</summary>
    public bool CanDecrypt => _privateKey is not null;

    /// <summary>True when the private key and the public key are a matching pair.</summary>
    public bool KeyPairMatches =>
        _privateKey is not null && _publicKey is not null && Rsa.CheckKeyPairMatches(_privateKey, _publicKey);

    /// <summary>The number of secrets.</summary>
    public int Size => _secrets.Count;

    /// <summary>
    /// The secret of a key as text, or an empty string for an unknown key: <c>var secret =
    /// Vltx.Setup().TagFunction;</c> then <c>secret("DB_URL")</c>.
    /// </summary>
    public Func<string, string> TagFunction => key =>
        string.IsNullOrEmpty(key) ? "" : DecryptString(key) ?? "";

    // -- keys ---------------------------------------------------------------------------------------------

    /// <summary>Loads the private key of the options, when they have one; without one the vault only encrypts.</summary>
    /// <exception cref="CryptographicException">The key cannot be read (not a key, wrong passphrase).</exception>
    public Vltx SetPrivateKey(VltxConfig opts) {
        ArgumentNullException.ThrowIfNull(opts);

        var keyStr = "";
        if (!string.IsNullOrEmpty(opts.PrivateKey)) {
            _logger.Debug?.Invoke("Private key loaded from string.");
            keyStr = opts.PrivateKey;
        } else if (!string.IsNullOrEmpty(opts.PrivateKeyFilename)) {
            _logger.Debug?.Invoke($"Reading private key from {opts.PrivateKeyFilename}.");
            keyStr = File.ReadAllText(opts.PrivateKeyFilename);
        }

        if (keyStr.Length == 0) {
            _logger.Info?.Invoke("Private key not available, encrypt-only vault.");
            return this;
        }

        var privateKey = Rsa.ParsePrivateKey(keyStr, opts.Passphrase);
        lock (_lock) {
            _privateKey?.Dispose();
            _privateKey = privateKey;
        }

        return this;
    }

    /// <summary>Sets the public key. The vault owns the key from here on.</summary>
    public Vltx SetPublicKey(RSA key) {
        ArgumentNullException.ThrowIfNull(key);

        _logger.Debug?.Invoke("Public key loaded.");
        if (!ReferenceEquals(_publicKey, key)) {
            _publicKey?.Dispose();
        }

        _publicKey = key;
        return this;
    }

    /// <summary>Forgets the private key: the vault can no longer decrypt.</summary>
    public Vltx Lock() {
        lock (_lock) {
            _privateKey?.Dispose();
            _privateKey = null;
        }

        _logger.Info?.Invoke("Vault locked");
        return this;
    }

    /// <summary>Loads the private key; with no public key yet, it is taken from the private key.</summary>
    public Vltx Unlock(VltxConfig opts) {
        SetPrivateKey(opts);
        if (_privateKey is not null && _publicKey is null) {
            _logger.Debug?.Invoke("Deriving public key from private key.");
            SetPublicKey(Rsa.DerivePublicKey(_privateKey));
        }

        _logger.Info?.Invoke("Vault unlocked");
        return this;
    }

    // -- file ---------------------------------------------------------------------------------------------

    /// <summary>Reads a vault file: its public key and its secrets (still encrypted).</summary>
    /// <param name="filename">Default: <see cref="Filename"/>.</param>
    /// <exception cref="InvalidDataException">Not a vault file.</exception>
    public Vltx Read(string? filename = null) {
        filename ??= Filename;
        if (string.IsNullOrEmpty(filename)) {
            throw new InvalidOperationException("No filename available");
        }

        Loaded = false;
        var raw = File.ReadAllText(filename);
        _logger.Info?.Invoke($"Read {filename}");

        try {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("publicKey", out var publicKey)
                || publicKey.ValueKind != JsonValueKind.String
                || publicKey.GetString() is not { Length: > 0 } publicKeyStr) {
                throw new InvalidDataException("Vault file is missing or has an invalid publicKey");
            }

            if (!root.TryGetProperty("secrets", out var secrets) || secrets.ValueKind != JsonValueKind.Object) {
                throw new InvalidDataException("Vault file is missing secrets");
            }

            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var secret in secrets.EnumerateObject()) {
                entries[secret.Name] = secret.Value.ValueKind == JsonValueKind.String
                    ? secret.Value.GetString()!
                    : throw new InvalidDataException($"Vault file has an invalid secret: {secret.Name}");
            }

            // Both are read before the vault changes: a file that is not a vault leaves it as it was.
            var key = Rsa.ParsePublicKey(publicKeyStr);
            try {
                Load(entries);
            } catch {
                key.Dispose();
                throw;
            }

            SetPublicKey(key);
        } catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException) {
            throw new InvalidDataException($"{filename} is not a vltx vault: {ex.Message}", ex);
        } catch (InvalidDataException ex) when (!ex.Message.StartsWith(filename, StringComparison.Ordinal)) {
            throw new InvalidDataException($"{filename}: {ex.Message}", ex);
        }

        Loaded = true;
        return this;
    }

    /// <summary>As <see cref="Read"/>, but a file that does not exist is fine: the vault stays empty.</summary>
    public Vltx TryRead(string? filename = null) {
        try {
            Read(filename);
        } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
            _logger.Warn?.Invoke($"{filename ?? Filename} not found.");
        }

        return this;
    }

    /// <summary>Writes the vault file.</summary>
    /// <param name="filename">Default: <see cref="Filename"/>.</param>
    /// <exception cref="InvalidOperationException">The vault has no public key.</exception>
    public Vltx Write(string? filename = null) {
        filename ??= Filename;
        if (string.IsNullOrEmpty(filename)) {
            throw new InvalidOperationException("No filename available");
        }

        if (!CanEncrypt) {
            throw new InvalidOperationException("Public key is required to write the vault");
        }

        // Written aside and moved over the vault: a crash in the middle never leaves half a vault.
        if (File.Exists(filename) && File.ResolveLinkTarget(filename, returnFinalTarget: true) is { } target) {
            filename = target.FullName;
        }

        var temp = $"{filename}.{Guid.NewGuid():N}.tmp";
        try {
            File.WriteAllText(temp, ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, filename, overwrite: true);
        } finally {
            File.Delete(temp);
        }

        return this;
    }

    /// <summary>Replaces the secrets of the vault with serialized entries (key to base64 entry).</summary>
    public Vltx Load(IEnumerable<KeyValuePair<string, string>> secrets) {
        ArgumentNullException.ThrowIfNull(secrets);

        var entries = secrets.Select(secret => KeyValuePair.Create(secret.Key, Entry.Parse(secret.Value))).ToList();

        _secrets.Clear();
        foreach (var (key, entry) in entries) {
            _secrets[key] = entry;
        }

        _logger.Info?.Invoke($"Loaded {Size} secrets into vault.");
        return this;
    }

    /// <summary>
    /// The vault as it is written: <c>{ "publicKey": ..., "secrets": { key: entry } }</c>, keys sorted, 4
    /// spaces, byte for byte what the vltx CLI writes.
    /// </summary>
    public string ToJson() {
        var json = new StringBuilder();
        json.Append("{\n    \"publicKey\": ");
        json.Append(_publicKey is null ? "null" : JsonString(Rsa.ExportPublicKey(_publicKey)));
        json.Append(",\n    \"secrets\": {");

        var first = true;
        foreach (var (key, entry) in _secrets.OrderBy(secret => secret.Key, KeyComparer.Instance)) {
            json.Append(first ? "\n" : ",\n");
            json.Append("        ").Append(JsonString(key)).Append(": ").Append(JsonString(entry.Serialize()));
            first = false;
        }

        json.Append(first ? "}\n}" : "\n    }\n}");
        return json.ToString();
    }

    // -- secrets ------------------------------------------------------------------------------------------

    /// <summary>The decrypted secret, or null when the vault has no such key. Keys are case-sensitive.</summary>
    /// <exception cref="InvalidOperationException">The vault has no private key.</exception>
    /// <exception cref="CryptographicException">The entry is corrupt, or of another key.</exception>
    public byte[]? Decrypt(string key) {
        if (!CanDecrypt) {
            throw new InvalidOperationException("A private key is needed to read secrets.");
        }

        var entry = Get(key);
        if (entry is null) {
            return null;
        }

        try {
            // An RSA instance is not safe to use from several threads at once.
            lock (_lock) {
                return entry.Decrypt(_privateKey ?? throw new InvalidOperationException(
                    "A private key is needed to read secrets."));
            }
        } catch (CryptographicException ex) {
            throw new CryptographicException($"Unable to decrypt {key}: {ex.Message}", ex);
        }
    }

    /// <summary>The decrypted secret as text (UTF-8), or null when the vault has no such key.</summary>
    public string? DecryptString(string key) => Decrypt(key) is { } value ? Encoding.UTF8.GetString(value) : null;

    /// <summary>
    /// Replaces every <c>{vltx:key}</c> in <paramref name="value"/> with its secret; a value can mix text and
    /// references, e.g. <c>Server=db;Password={vltx:db.password}</c>.
    /// </summary>
    /// <exception cref="KeyNotFoundException">The key of a reference is not in the vault.</exception>
    /// <exception cref="FormatException">A reference is not closed.</exception>
    public string Resolve(string value) {
        ArgumentNullException.ThrowIfNull(value);

        var start = value.IndexOf(ReferenceStart, StringComparison.Ordinal);
        while (start >= 0) {
            var end = value.IndexOf(ReferenceEnd, start);
            if (end < 0) {
                throw new FormatException($"Unclosed {ReferenceStart}...{ReferenceEnd} reference");
            }

            var key = value[(start + ReferenceStart.Length)..end];
            var secret = DecryptString(key) ?? throw new KeyNotFoundException($"Key not found: {key}");

            value = string.Concat(value.AsSpan(0, start), secret, value.AsSpan(end + 1));

            // Search on after the secret: a secret is never read as a reference.
            start = value.IndexOf(ReferenceStart, start + secret.Length, StringComparison.Ordinal);
        }

        return value;
    }

    /// <summary>Removes every secret (from the vault in memory: <see cref="Write"/> saves it).</summary>
    public void Clear() {
        _secrets.Clear();
        _logger.Debug?.Invoke("Vault cleared");
    }

    /// <summary>Removes a secret; false when the vault has no such key.</summary>
    public bool Delete(string key) {
        if (_secrets.Remove(key)) {
            _logger.Info?.Invoke($"Deleted {key} from vault.");
            return true;
        }

        _logger.Warn?.Invoke($"{key} not found in vault.");
        return false;
    }

    /// <summary>Calls <paramref name="callback"/> with each entry and its key.</summary>
    public void ForEach(Action<BaseEntry, string> callback) {
        ArgumentNullException.ThrowIfNull(callback);

        foreach (var (key, entry) in _secrets.ToList()) {
            callback(entry, key);
        }
    }

    /// <summary>The (encrypted) entry of a key, or null. For the value: <see cref="Decrypt"/>.</summary>
    public BaseEntry? Get(string key) {
        if (_secrets.TryGetValue(key, out var entry)) {
            return entry;
        }

        _logger.Warn?.Invoke($"{key} not found in vault.");
        return null;
    }

    /// <summary>True when the vault has the key.</summary>
    public bool Has(string key) => _secrets.ContainsKey(key);

    /// <summary>Encrypts and adds a secret. Refuses a key the vault already has: see <see cref="Replace"/>.</summary>
    /// <exception cref="InvalidOperationException">The key exists, or the vault has no public key.</exception>
    public Vltx Set(string key, string value) {
        ThrowIfExists(key);
        return DoSet(key, Encrypt(value));
    }

    /// <summary>Adds an entry that is already encrypted. Refuses a key the vault already has.</summary>
    public Vltx Set(string key, BaseEntry value) {
        ThrowIfExists(key);
        return DoSet(key, value);
    }

    /// <summary>Encrypts and adds or overwrites a secret.</summary>
    /// <exception cref="InvalidOperationException">The vault has no public key.</exception>
    public Vltx Replace(string key, string value) => DoSet(key, Encrypt(value));

    /// <summary>The entries with their keys.</summary>
    public IEnumerable<KeyValuePair<string, BaseEntry>> Entries() => _secrets.ToList();

    /// <summary>The keys.</summary>
    public IEnumerable<string> Keys() => _secrets.Keys.ToList();

    /// <summary>The (encrypted) entries.</summary>
    public IEnumerable<BaseEntry> Values() => _secrets.Values.ToList();

    /// <summary>The entry of a key; when the vault has none, <paramref name="value"/> is encrypted and added.</summary>
    public BaseEntry GetOrInsert(string key, string value) {
        if (!Has(key)) {
            Set(key, value);
        }

        return _secrets[key];
    }

    /// <summary>The entry of a key; when the vault has none, the entry of <paramref name="callback"/> is added.</summary>
    public BaseEntry GetOrInsertComputed(string key, Func<string, BaseEntry> callback) {
        ArgumentNullException.ThrowIfNull(callback);

        if (!Has(key)) {
            Set(key, callback(key));
        }

        return _secrets[key];
    }

    /// <summary>The entries with their keys (encrypted: no value is decrypted).</summary>
    public IEnumerator<KeyValuePair<string, BaseEntry>> GetEnumerator() => Entries().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Releases the keys.</summary>
    public void Dispose() {
        lock (_lock) {
            _privateKey?.Dispose();
            _privateKey = null;
        }

        _publicKey?.Dispose();
        _publicKey = null;
    }

    // -- factories ----------------------------------------------------------------------------------------

    /// <summary>
    /// Creates a vault file. The private key file is created (4096 bit RSA, only readable by its owner) when
    /// it does not exist; with a passphrase in the options, protected by it.
    /// </summary>
    /// <exception cref="ArgumentException">No private key in the options.</exception>
    /// <exception cref="CryptographicException">The vault exists and the key is not its key.</exception>
    public static Vltx Init(string filename, VltxConfig privateKeyOpts, Logger? logger = null) {
        ArgumentException.ThrowIfNullOrEmpty(filename);
        ArgumentNullException.ThrowIfNull(privateKeyOpts);

        if (string.IsNullOrEmpty(privateKeyOpts.PrivateKey) && string.IsNullOrEmpty(privateKeyOpts.PrivateKeyFilename)) {
            throw new ArgumentException(
                "Either PrivateKey or PrivateKeyFilename must be provided to initialize a vault",
                nameof(privateKeyOpts));
        }

        logger?.Info?.Invoke($"Initializing vault: {filename}");

        var privateKeyFilename = privateKeyOpts.PrivateKeyFilename;
        if (!string.IsNullOrEmpty(privateKeyFilename) && !File.Exists(privateKeyFilename)) {
            logger?.Warn?.Invoke($"{privateKeyFilename} not found.");
            var (privateKey, _) = Rsa.GenerateRsaKeyPair(privateKeyOpts.Passphrase);
            WritePrivateKey(privateKeyFilename, privateKey);
            logger?.Warn?.Invoke($"New {privateKeyFilename} created.");
        }

        var v = new Vltx(privateKeyOpts with { Filename = filename, Logger = logger ?? privateKeyOpts.Logger });

        // A vault that is already there keeps its secrets, so the key must be its key.
        if (!v.KeyPairMatches) {
            v.Dispose();
            throw new CryptographicException("Private key does not match vault's public key");
        }

        v.Write();
        logger?.Info?.Invoke($"Vault written to {filename}.");
        return v;
    }

    /// <summary>Opens a vault file, with whatever keys the options have.</summary>
    /// <exception cref="FileNotFoundException">The vault file does not exist.</exception>
    public static Vltx Open(VltxConfig opts) {
        ArgumentNullException.ThrowIfNull(opts);

        var v = new Vltx(opts);
        if (!string.IsNullOrEmpty(opts.Filename) && !v.Loaded) {
            v.Dispose();
            throw NotFound(opts.Filename);
        }

        return v;
    }

    /// <summary>
    /// Opens a vault file to add, replace or delete secrets, with the public key of the file: no private key
    /// is loaded, nothing can be decrypted. Then <see cref="Write"/>.
    /// </summary>
    /// <exception cref="FileNotFoundException">The vault file does not exist.</exception>
    public static Vltx OpenForWriting(VltxConfig opts) {
        ArgumentNullException.ThrowIfNull(opts);

        if (string.IsNullOrEmpty(opts.Filename)) {
            throw new ArgumentException("A filename is required to open the vault", nameof(opts));
        }

        var v = new Vltx(new VltxConfig { Filename = opts.Filename, Logger = opts.Logger });
        if (!v.Loaded) {
            v.Dispose();
            throw NotFound(opts.Filename);
        }

        return v;
    }

    /// <summary>Opens a vault file with its private key, to decrypt.</summary>
    /// <exception cref="FileNotFoundException">The vault file, or the key file, does not exist.</exception>
    /// <exception cref="CryptographicException">
    /// The key cannot be read (not a key, wrong passphrase), or is not the key of this vault.
    /// </exception>
    public static Vltx OpenForReading(VltxConfig opts) {
        ArgumentNullException.ThrowIfNull(opts);

        if (string.IsNullOrEmpty(opts.Filename)) {
            throw new ArgumentException("A filename is required to open the vault", nameof(opts));
        }

        if (string.IsNullOrEmpty(opts.PrivateKeyFilename) && string.IsNullOrEmpty(opts.PrivateKey)) {
            throw new ArgumentException("A private key is required to open the vault", nameof(opts));
        }

        var v = new Vltx(opts);
        try {
            if (!v.Loaded) {
                throw NotFound(opts.Filename);
            }

            if (!v.CanDecrypt) {
                throw new CryptographicException("Unable to open vault, check private key and passphrase");
            }

            if (!v.KeyPairMatches) {
                throw new CryptographicException("Private key does not match vault's public key");
            }
        } catch {
            v.Dispose();
            throw;
        }

        return v;
    }

    // -- setup --------------------------------------------------------------------------------------------

    /// <summary>
    /// The vault of the process: created on the first call and kept, so call it wherever a secret is needed.
    /// The options left out come from the environment (<see cref="Env.GetConfig"/>): <c>VLTX_FILE</c>,
    /// <c>VLTX_KEY_FILE</c>, <c>VLTX_PASSPHRASE</c>, then <c>.vltx</c> and <c>.vltx.rsa</c> in the current
    /// directory.
    /// </summary>
    /// <param name="args">
    /// The options. A second call with the same <see cref="VltxConfig.Alias"/> returns the first vault,
    /// whatever its other options.
    /// </param>
    public static Vltx Setup(VltxConfig? args = null) {
        var alias = string.IsNullOrEmpty(args?.Alias) ? DefaultAlias : args.Alias;

        lock (s_vaults) {
            if (!s_vaults.TryGetValue(alias, out var v)) {
                v = new Vltx(Env.GetConfig(args));
                s_vaults[alias] = v;
            }

            return v;
        }
    }

    /// <summary>
    /// Forgets a vault of <see cref="Setup"/>: the next call with the alias creates a new one. Returns the
    /// vault, or null.
    /// </summary>
    public static Vltx? Remove(string alias) {
        lock (s_vaults) {
            return s_vaults.Remove(alias, out var v) ? v : null;
        }
    }

    /// <summary>Forgets every vault of <see cref="Setup"/> (for tests).</summary>
    public static void ClearAll() {
        lock (s_vaults) {
            s_vaults.Clear();
        }
    }

    // -- private ------------------------------------------------------------------------------------------

    private static FileNotFoundException NotFound(string filename) =>
        new($"Unable to open vault. {filename} does not exist", filename);

    private void ThrowIfExists(string key) {
        if (Has(key)) {
            throw new InvalidOperationException(
                "Attempting to replace existing entry through Set(), use Replace() instead");
        }
    }

    // A LargeEntry for values over MaxSecretBytes.
    private BaseEntry Encrypt(string value) {
        ArgumentNullException.ThrowIfNull(value);

        if (_publicKey is null) {
            throw new InvalidOperationException("Public key is required to update the vault");
        }

        BaseEntry entry = Encoding.UTF8.GetByteCount(value) > MaxSecretBytes ? new LargeEntry() : new SecretEntry();
        entry.SetRaw(_publicKey, value);
        return entry;
    }

    private Vltx DoSet(string key, BaseEntry entry) {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(entry);

        if (_publicKey is null) {
            throw new InvalidOperationException("Public key is required to update the vault");
        }

        _secrets[key] = entry;
        _logger.Info?.Invoke($"{key} added to vault.");
        return this;
    }

    private static void WritePrivateKey(string filename, string privateKey) {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using var stream = new FileStream(filename, options);
        stream.Write(Encoding.ASCII.GetBytes(privateKey));
    }

    // As JSON.stringify: only what JSON needs is escaped ("+" and "/" of base64 stay as they are).
    private static string JsonString(string value) {
        var json = new StringBuilder("\"");
        foreach (var c in value) {
            json.Append(c switch {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\b' => "\\b",
                '\f' => "\\f",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                < ' ' => $"\\u{(int) c:x4}",
                _ => c.ToString(),
            });
        }

        return json.Append('"').ToString();
    }
}
