using System.Security.Cryptography;

namespace DotnetVltx.Tests;

[TestFixture]
public class EntryTests {
    private RSA _privateKey = null!;
    private RSA _publicKey = null!;

    [OneTimeSetUp]
    public void ReadKeys() {
        _privateKey = Rsa.ParsePrivateKey(File.ReadAllText(Fixtures.Path("plain.vltx.rsa")));
        _publicKey = Rsa.DerivePublicKey(_privateKey);
    }

    [OneTimeTearDown]
    public void DisposeKeys() {
        _privateKey.Dispose();
        _publicKey.Dispose();
    }

    [Test]
    public void An_entry_keeps_its_dates_through_serialize_and_parse() {
        var createdOn = DateTimeOffset.FromUnixTimeMilliseconds(1_750_000_000_123);
        var modifiedOn = createdOn.AddDays(3);
        var entry = new SecretEntry(createdOn, modifiedOn, [1, 2, 3]);

        var parsed = Entry.Parse(entry.Serialize());

        Assert.That(parsed, Is.InstanceOf<SecretEntry>());
        Assert.That(parsed.CreatedOn, Is.EqualTo(createdOn));
        Assert.That(parsed.ModifiedOn, Is.EqualTo(modifiedOn));
        Assert.That(parsed.GetRaw(), Is.EqualTo(new byte[] { 1, 2, 3 }));
        Assert.That(parsed.Modified, Is.False);
        Assert.That(parsed.Serialize(), Is.EqualTo(entry.Serialize()));
    }

    [Test]
    public void The_prefix_says_the_kind_of_entry() {
        var secret = new SecretEntry();
        var large = new LargeEntry();
        secret.SetRaw(_publicKey, "small");
        large.SetRaw(_publicKey, "large");

        Assert.That(Convert.FromBase64String(secret.Serialize())[0], Is.EqualTo((byte) '$'));
        Assert.That(Convert.FromBase64String(large.Serialize())[0], Is.EqualTo((byte) '@'));
        Assert.That(Entry.Parse(large.Serialize()), Is.InstanceOf<LargeEntry>());
        Assert.That(LargeEntry.Parse(large.Serialize()).Decrypt(_privateKey), Is.EqualTo("large"u8.ToArray()));
        Assert.That(SecretEntry.Parse(secret.Serialize()).Decrypt(_privateKey), Is.EqualTo("small"u8.ToArray()));
    }

    [Test]
    public void A_new_entry_is_created_now_and_setting_it_modifies_it() {
        var entry = new SecretEntry();
        Assert.That(entry.GetRaw(), Is.Empty);
        Assert.That(entry.ModifiedOn, Is.EqualTo(entry.CreatedOn));
        Assert.That(entry.CreatedOn.Millisecond * 10_000, Is.EqualTo(entry.CreatedOn.Ticks % 10_000_000), "milliseconds, as a JS Date");

        entry.SetRaw(_publicKey, "value");

        Assert.That(entry.ModifiedOn, Is.GreaterThanOrEqualTo(entry.CreatedOn));
        Assert.That(entry.GetRaw(), Has.Length.EqualTo(512), "one RSA 4096 block");
    }

    [Test]
    public void A_tampered_large_entry_does_not_decrypt() {
        var entry = new LargeEntry();
        entry.SetRaw(_publicKey, new string('x', 1000));
        var raw = entry.GetRaw();
        raw[^1] ^= 1;

        Assert.That(() => new LargeEntry(raw: raw).Decrypt(_privateKey), Throws.InstanceOf<CryptographicException>());
        Assert.That(() => new LargeEntry(raw: raw[..100]).Decrypt(_privateKey), Throws.InstanceOf<CryptographicException>());
    }

    [TestCase("")]
    [TestCase("not base64!")]
    [TestCase("JAAA")] // too short
    [TestCase("IwAAAaJ1HwX3AAABonUfBfcB")] // '#': an unknown kind
    public void What_is_not_an_entry_fails(string str) {
        Assert.Throws<FormatException>(() => Entry.Parse(str));
    }

    [Test]
    public void The_keys_of_a_generated_pair_match([Values(null, "a passphrase")] string? passphrase) {
        var (privatePem, publicBase64) = Rsa.GenerateRsaKeyPair(passphrase);

        using var privateKey = Rsa.ParsePrivateKey(privatePem, passphrase);
        using var publicKey = Rsa.ParsePublicKey(publicBase64);
        using var derived = Rsa.DerivePublicKey(privateKey);

        Assert.That(privateKey.KeySize, Is.EqualTo(Rsa.ModulusLength));
        Assert.That(Rsa.CheckKeyPairMatches(privateKey, publicKey), Is.True);
        Assert.That(Rsa.CheckKeyPairMatches(privateKey, derived), Is.True);
        Assert.That(Rsa.CheckKeyPairMatches(privateKey, _publicKey), Is.False);
        Assert.That(Rsa.CheckKeyPairMatches(publicKey, publicKey), Is.False, "no private key: no match");
        Assert.That(Rsa.ExportPublicKey(derived), Is.EqualTo(publicBase64));
    }

    [Test]
    public void What_is_not_a_key_fails() {
        Assert.Throws<CryptographicException>(() => Rsa.ParsePrivateKey("not a key"));
        Assert.Throws<FormatException>(() => Rsa.ParsePublicKey("not base64!"));
        Assert.Throws<CryptographicException>(() => Rsa.ParsePublicKey("AAAA"));
    }
}
