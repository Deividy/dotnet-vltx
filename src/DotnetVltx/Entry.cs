using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace DotnetVltx;

// Port of src/core/entry.ts of https://github.com/brpvieira/vltx
//
// An entry is base64 of: 1 byte prefix, createdOn and modifiedOn (int64 big-endian, milliseconds since
// epoch), then the raw payload.
//
//   '$' Secret   RSA-OAEP-SHA256 of (16 random salt bytes + value)
//   '@' Large    rsaEncryptedKey (the AES-256 key as a '$' payload), iv (12 bytes), authTag (16 bytes),
//                then the AES-256-GCM cipher. For values over Vltx.MaxSecretBytes.

/// <summary>How an entry is encrypted.</summary>
public enum EntryType {
    /// <summary>RSA-OAEP-SHA256 (<c>$</c>), for values up to <see cref="Vltx.MaxSecretBytes"/> bytes.</summary>
    Secret,

    /// <summary>AES-256-GCM with an RSA wrapped key (<c>@</c>), for larger values.</summary>
    Large,
}

/// <summary>An encrypted secret of a vault, with the dates it was created and modified.</summary>
public abstract class BaseEntry {
    private bool _modified;

    /// <summary>The raw (encrypted) payload.</summary>
    protected byte[]? Raw { get; set; }

    /// <summary>Creates an entry; with no dates it is created now.</summary>
    protected BaseEntry(DateTimeOffset? createdOn = null, DateTimeOffset? modifiedOn = null, byte[]? raw = null) {
        CreatedOn = createdOn ?? Entry.Now();
        ModifiedOn = modifiedOn ?? CreatedOn;
        Raw = raw;
    }

    /// <summary>The kind of entry.</summary>
    public abstract EntryType Type { get; }

    /// <summary>The first byte of the serialized entry: <c>$</c> or <c>@</c>.</summary>
    public abstract char Prefix { get; }

    /// <summary>When the secret was added.</summary>
    public DateTimeOffset CreatedOn { get; }

    /// <summary>When the secret was last written.</summary>
    public DateTimeOffset ModifiedOn { get; private set; }

    /// <summary>True when the entry was written after it was loaded.</summary>
    public bool Modified => _modified;

    /// <summary>Marks the entry as written now.</summary>
    protected void Touch() {
        ModifiedOn = Entry.Now();
        _modified = true;
    }

    /// <summary>The raw (encrypted) payload; empty when nothing was set.</summary>
    public byte[] GetRaw() => Raw ?? [];

    /// <summary>Encrypts <paramref name="data"/> with the public key and stores it.</summary>
    public virtual void SetRaw(RSA publicKey, string data) {
        Touch();
        Raw = Entry.RsaEncrypt(publicKey, Encoding.UTF8.GetBytes(data));
    }

    /// <summary>The entry as it is stored in the vault file (base64).</summary>
    public string Serialize() => Entry.RawEntryToString(Prefix, CreatedOn, ModifiedOn, GetRaw());

    /// <summary>The decrypted value.</summary>
    public virtual byte[] Decrypt(RSA privateKey) => Entry.RsaDecrypt(GetRaw(), privateKey);
}

/// <summary>A secret encrypted with RSA-OAEP-SHA256 (<c>$</c>).</summary>
public sealed class SecretEntry : BaseEntry {
    /// <summary>The prefix of this kind of entry.</summary>
    public const char EntryPrefix = '$';

    /// <summary>Creates an entry; with no dates it is created now.</summary>
    public SecretEntry(DateTimeOffset? createdOn = null, DateTimeOffset? modifiedOn = null, byte[]? raw = null)
        : base(createdOn, modifiedOn, raw) { }

    /// <inheritdoc/>
    public override EntryType Type => EntryType.Secret;

    /// <inheritdoc/>
    public override char Prefix => EntryPrefix;

    /// <summary>Reads a serialized entry.</summary>
    public static SecretEntry Parse(string base64Str) {
        var (_, createdOn, modifiedOn, raw) = Entry.GetRawEntry(base64Str);
        return new SecretEntry(createdOn, modifiedOn, raw);
    }
}

/// <summary>A large secret: AES-256-GCM, with the AES key encrypted with RSA (<c>@</c>).</summary>
public sealed class LargeEntry : BaseEntry {
    /// <summary>The prefix of this kind of entry.</summary>
    public const char EntryPrefix = '@';

    /// <summary>Creates an entry; with no dates it is created now.</summary>
    public LargeEntry(DateTimeOffset? createdOn = null, DateTimeOffset? modifiedOn = null, byte[]? raw = null)
        : base(createdOn, modifiedOn, raw) { }

    /// <inheritdoc/>
    public override EntryType Type => EntryType.Large;

    /// <inheritdoc/>
    public override char Prefix => EntryPrefix;

    /// <inheritdoc/>
    public override void SetRaw(RSA publicKey, string data) {
        Touch();
        Raw = Entry.AesEncrypt(publicKey, Encoding.UTF8.GetBytes(data));
    }

    /// <inheritdoc/>
    public override byte[] Decrypt(RSA privateKey) => Entry.AesDecrypt(GetRaw(), privateKey);

    /// <summary>Reads a serialized entry.</summary>
    public static LargeEntry Parse(string base64Str) {
        var (_, createdOn, modifiedOn, raw) = Entry.GetRawEntry(base64Str);
        return new LargeEntry(createdOn, modifiedOn, raw);
    }
}

/// <summary>Reads serialized entries.</summary>
public static class Entry {
    private const int HeaderLength = 17;
    private const int SaltLength = 16;
    private const int AesKeyLength = 32;
    private const int IvLength = 12;
    private const int AuthTagLength = 16;

    /// <summary>Reads a serialized entry of any kind.</summary>
    /// <exception cref="FormatException">Not an entry, or an entry of an unknown kind.</exception>
    public static BaseEntry Parse(string base64Str) {
        var (prefix, createdOn, modifiedOn, raw) = GetRawEntry(base64Str);
        return prefix switch {
            SecretEntry.EntryPrefix => new SecretEntry(createdOn, modifiedOn, raw),
            LargeEntry.EntryPrefix => new LargeEntry(createdOn, modifiedOn, raw),
            _ => throw new FormatException($"Unknown entry type: {prefix}"),
        };
    }

    // Entries keep milliseconds, as a JavaScript Date.
    internal static DateTimeOffset Now() =>
        DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    internal static (char Prefix, DateTimeOffset CreatedOn, DateTimeOffset ModifiedOn, byte[] Raw) GetRawEntry(
        string base64Str) {
        var buf = Convert.FromBase64String(base64Str);
        if (buf.Length < HeaderLength) {
            throw new FormatException("Entry too short");
        }

        try {
            return (
                (char) buf[0],
                DateTimeOffset.FromUnixTimeMilliseconds(BinaryPrimitives.ReadInt64BigEndian(buf.AsSpan(1))),
                DateTimeOffset.FromUnixTimeMilliseconds(BinaryPrimitives.ReadInt64BigEndian(buf.AsSpan(9))),
                buf[HeaderLength..]);
        } catch (ArgumentOutOfRangeException ex) {
            throw new FormatException("Entry with invalid dates", ex);
        }
    }

    internal static string RawEntryToString(char prefix, DateTimeOffset createdOn, DateTimeOffset modifiedOn,
        byte[] raw) {
        var payload = new byte[HeaderLength + raw.Length];
        payload[0] = (byte) prefix;
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(1), createdOn.ToUnixTimeMilliseconds());
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(9), modifiedOn.ToUnixTimeMilliseconds());
        raw.CopyTo(payload, HeaderLength);
        return Convert.ToBase64String(payload);
    }

    internal static byte[] RsaEncrypt(RSA publicKey, ReadOnlySpan<byte> data) {
        var payload = new byte[SaltLength + data.Length];
        RandomNumberGenerator.Fill(payload.AsSpan(0, SaltLength));
        data.CopyTo(payload.AsSpan(SaltLength));
        return publicKey.Encrypt(payload, RSAEncryptionPadding.OaepSHA256);
    }

    internal static byte[] RsaDecrypt(ReadOnlySpan<byte> raw, RSA privateKey) {
        var decrypted = privateKey.Decrypt(raw.ToArray(), RSAEncryptionPadding.OaepSHA256);
        if (decrypted.Length < SaltLength) {
            throw new CryptographicException("Secret too short");
        }

        return decrypted[SaltLength..];
    }

    internal static byte[] AesEncrypt(RSA publicKey, ReadOnlySpan<byte> data) {
        var aesKey = RandomNumberGenerator.GetBytes(AesKeyLength);
        var iv = RandomNumberGenerator.GetBytes(IvLength);
        var authTag = new byte[AuthTagLength];
        var cipher = new byte[data.Length];

        using (var gcm = new AesGcm(aesKey, AuthTagLength)) {
            gcm.Encrypt(iv, data, cipher, authTag);
        }

        // wrapAESPayload: rsaEncryptedKey, iv, authTag, cipher.
        return [.. RsaEncrypt(publicKey, aesKey), .. iv, .. authTag, .. cipher];
    }

    internal static byte[] AesDecrypt(ReadOnlySpan<byte> raw, RSA privateKey) {
        // unwrapAESPayload: the RSA encrypted AES key is as long as the RSA key (512 bytes with the 4096 bit
        // key of vltx).
        var keyLength = privateKey.KeySize / 8;
        if (raw.Length < keyLength + IvLength + AuthTagLength) {
            throw new CryptographicException("Large entry too short");
        }

        var aesKey = RsaDecrypt(raw[..keyLength], privateKey);
        var iv = raw.Slice(keyLength, IvLength);
        var authTag = raw.Slice(keyLength + IvLength, AuthTagLength);
        var cipher = raw[(keyLength + IvLength + AuthTagLength)..];

        var decrypted = new byte[cipher.Length];
        using var gcm = new AesGcm(aesKey, AuthTagLength);
        gcm.Decrypt(iv, cipher, authTag, decrypted);
        return decrypted;
    }
}
