using System.Security.Cryptography;

namespace DotnetVltx;

// Port of src/core/rsa.ts of https://github.com/brpvieira/vltx

/// <summary>The RSA keys of a vault.</summary>
/// <remarks>
/// The private key is PKCS#8 PEM (with a passphrase: encrypted with AES-256-CBC). The public key, as it is in
/// the vault file, is base64 of PKCS#1 DER.
/// </remarks>
public static class Rsa {
    /// <summary>The size of a generated key, in bits.</summary>
    public const int ModulusLength = 4096;

    // As OpenSSL 3 (and so Node) writes an encrypted PKCS#8 key.
    private const int Pbkdf2Iterations = 2048;

    /// <summary>Generates a key pair: the private key as PEM, the public key as it is in a vault file.</summary>
    /// <param name="passphrase">Protects the private key, when given.</param>
    public static (string PrivateKey, string PublicKey) GenerateRsaKeyPair(string? passphrase = null) {
        using var rsa = RSA.Create(ModulusLength);

        var privateKey = string.IsNullOrEmpty(passphrase)
            ? rsa.ExportPkcs8PrivateKeyPem()
            : rsa.ExportEncryptedPkcs8PrivateKeyPem(passphrase, new PbeParameters(
                PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, Pbkdf2Iterations));

        return (privateKey + "\n", ExportPublicKey(rsa));
    }

    /// <summary>Reads the public key of a vault file.</summary>
    /// <exception cref="FormatException">Not base64.</exception>
    /// <exception cref="CryptographicException">Not an RSA public key.</exception>
    public static RSA ParsePublicKey(string str) {
        var rsa = RSA.Create();
        try {
            rsa.ImportRSAPublicKey(Convert.FromBase64String(str), out _);
            return rsa;
        } catch {
            rsa.Dispose();
            throw;
        }
    }

    /// <summary>Reads a private key (PEM).</summary>
    /// <exception cref="CryptographicException">
    /// Not an RSA private key, a wrong passphrase, or a key with a passphrase and none given.
    /// </exception>
    public static RSA ParsePrivateKey(string str, string? passphrase = null) {
        var rsa = RSA.Create();
        try {
            if (!str.Contains("ENCRYPTED", StringComparison.Ordinal)) {
                rsa.ImportFromPem(str);
            } else if (string.IsNullOrEmpty(passphrase)) {
                throw new CryptographicException(
                    $"The private key is protected by a passphrase: set {Env.PassphraseVariable}.");
            } else {
                rsa.ImportFromEncryptedPem(str, passphrase);
            }

            return rsa;
        } catch (ArgumentException ex) {
            rsa.Dispose();
            throw new CryptographicException("Not an RSA private key (PEM).", ex);
        } catch {
            rsa.Dispose();
            throw;
        }
    }

    /// <summary>The public key of a private key.</summary>
    public static RSA DerivePublicKey(RSA privateKey) {
        var rsa = RSA.Create();
        try {
            rsa.ImportParameters(privateKey.ExportParameters(includePrivateParameters: false));
            return rsa;
        } catch {
            rsa.Dispose();
            throw;
        }
    }

    /// <summary>True when the two keys are one pair: what the private key signs, the public key verifies.</summary>
    public static bool CheckKeyPairMatches(RSA privateKey, RSA publicKey) {
        try {
            var testData = RandomNumberGenerator.GetBytes(32);
            var signature = privateKey.SignData(testData, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return publicKey.VerifyData(testData, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        } catch (CryptographicException) {
            return false;
        }
    }

    /// <summary>A public key as it is in a vault file.</summary>
    internal static string ExportPublicKey(RSA publicKey) => Convert.ToBase64String(publicKey.ExportRSAPublicKey());
}
