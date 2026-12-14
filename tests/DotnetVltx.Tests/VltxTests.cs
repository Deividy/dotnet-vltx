using System.Security.Cryptography;
using System.Text;

namespace DotnetVltx.Tests;

[TestFixture]
public class VltxTests : TempFolderTests {
    // -- reading what Node wrote ------------------------------------------------------------------------

    [Test]
    public void Decrypts_small_and_large_entries_written_by_node(
        [Values("plain", "passphrase")] string name) {
        using var v = Vltx.OpenForReading(name == "plain" ? Fixtures.Plain : Fixtures.WithPassphrase);

        Assert.That(v.DecryptString("mailer.apiKey"), Is.EqualTo("smtp-secret ção"));
        Assert.That(v.DecryptString("big.value"), Is.EqualTo(Fixtures.Big), "'@' entry (AES-256-GCM)");
        Assert.That(v.Decrypt("prod.dbPassword"), Is.EqualTo(Encoding.UTF8.GetBytes("p@ss;word")));
        Assert.That(v.Decrypt("missing"), Is.Null);
    }

    [Test]
    public void Writes_a_vault_byte_for_byte_as_node([Values("plain", "passphrase")] string name) {
        using var v = Vltx.OpenForWriting(new VltxConfig { Filename = Fixtures.Path(name + ".vltx") });

        Assert.That(v.ToJson(), Is.EqualTo(File.ReadAllText(Fixtures.Path(name + ".vltx"))));
    }

    [Test]
    public void The_vault_is_a_map_of_encrypted_entries() {
        using var v = Vltx.OpenForReading(Fixtures.Plain);

        Assert.That(v.Size, Is.EqualTo(3));
        Assert.That(v.Keys(), Is.EquivalentTo(new[] { "big.value", "mailer.apiKey", "prod.dbPassword" }));
        Assert.That(v.Has("mailer.apiKey"), Is.True);
        Assert.That(v.Has("MAILER.APIKEY"), Is.False, "keys are case-sensitive");
        Assert.That(v.Get("mailer.apiKey"), Is.InstanceOf<SecretEntry>());
        Assert.That(v.Get("big.value"), Is.InstanceOf<LargeEntry>());
        Assert.That(v.Get("missing"), Is.Null);
        Assert.That(v.Select(entry => entry.Key), Is.EquivalentTo(v.Keys()));
        Assert.That(v.Values().Count(), Is.EqualTo(3));
        Assert.That(v.Entries().Select(entry => entry.Value), Is.EquivalentTo(v.Values()));

        var seen = new List<string>();
        v.ForEach((entry, key) => seen.Add($"{key}:{entry.Type}"));
        Assert.That(seen, Does.Contain("big.value:Large").And.Contain("mailer.apiKey:Secret"));
    }

    [Test]
    public void Decrypts_from_several_threads() {
        using var v = Vltx.OpenForReading(Fixtures.Plain);

        Parallel.For(0, 32, i => {
            var large = i % 2 == 1;
            Assert.That(v.DecryptString(large ? "big.value" : "mailer.apiKey"),
                Is.EqualTo(large ? Fixtures.Big : "smtp-secret ção"));
        });
    }

    [Test]
    public void The_tag_function_gives_the_secret_or_an_empty_string() {
        using var v = Vltx.OpenForReading(Fixtures.Plain);
        var secret = v.TagFunction;

        Assert.That(secret("prod.dbPassword"), Is.EqualTo("p@ss;word"));
        Assert.That(secret("missing"), Is.Empty);
        Assert.That(secret(""), Is.Empty);
    }

    // -- opening ----------------------------------------------------------------------------------------

    [Test]
    public void A_key_with_a_passphrase_needs_it() {
        var ex = Assert.Catch<CryptographicException>(
            () => Vltx.OpenForReading(Fixtures.WithPassphrase with { Passphrase = null }));

        Assert.That(ex!.Message, Does.Contain("VLTX_PASSPHRASE"));
        Assert.Catch<CryptographicException>(
            () => Vltx.OpenForReading(Fixtures.WithPassphrase with { Passphrase = "nope" }));
    }

    [Test]
    public void The_key_of_another_vault_fails_on_open() {
        var ex = Assert.Catch<CryptographicException>(() => Vltx.OpenForReading(
            Fixtures.WithPassphrase with { Filename = Fixtures.Path("plain.vltx") }));

        Assert.That(ex!.Message, Is.EqualTo("Private key does not match vault's public key"));
    }

    [Test]
    public void The_private_key_can_be_given_as_text() {
        using var v = Vltx.OpenForReading(new VltxConfig {
            Filename = Fixtures.Path("plain.vltx"),
            PrivateKey = File.ReadAllText(Fixtures.Path("plain.vltx.rsa")),
        });

        Assert.That(v.DecryptString("prod.dbPassword"), Is.EqualTo("p@ss;word"));
    }

    [Test]
    public void Opening_needs_a_file_that_exists() {
        var missing = new VltxConfig { Filename = InFolder("nope.vltx"), PrivateKeyFilename = Fixtures.Path("plain.vltx.rsa") };

        Assert.Throws<FileNotFoundException>(() => Vltx.Open(missing));
        Assert.Throws<FileNotFoundException>(() => Vltx.OpenForWriting(missing));
        Assert.Throws<FileNotFoundException>(() => Vltx.OpenForReading(missing));
        Assert.Throws<FileNotFoundException>(
            () => Vltx.OpenForReading(Fixtures.Plain with { PrivateKeyFilename = InFolder("nope.rsa") }));

        Assert.Throws<ArgumentException>(() => Vltx.OpenForWriting(new VltxConfig()));
        Assert.Throws<ArgumentException>(() => Vltx.OpenForReading(new VltxConfig()));
        Assert.Throws<ArgumentException>(
            () => Vltx.OpenForReading(new VltxConfig { Filename = Fixtures.Path("plain.vltx") }));
    }

    [TestCase("not json")]
    [TestCase("[]")]
    [TestCase("""{ "secrets": {} }""")]
    [TestCase("""{ "publicKey": "", "secrets": {} }""")]
    [TestCase("""{ "publicKey": "not base64!", "secrets": {} }""")]
    [TestCase("""{ "publicKey": "AAAA", "secrets": {} }""")]
    [TestCase("""{ "publicKey": "AAAA" }""")]
    public void A_file_that_is_not_a_vault_fails_clearly(string content) {
        var filename = InFolder("bad.vltx");
        File.WriteAllText(filename, content);

        var ex = Assert.Throws<InvalidDataException>(() => Vltx.OpenForWriting(new VltxConfig { Filename = filename }));

        Assert.That(ex!.Message, Does.StartWith(filename));
    }

    [Test]
    public void A_corrupt_entry_fails_with_its_key() {
        var cfg = Fixtures.Copy(Folder);
        var vault = File.ReadAllText(cfg.Filename!);
        var position = vault.IndexOf("\"mailer.apiKey\": \"", StringComparison.Ordinal) + 120;
        File.WriteAllText(cfg.Filename!,
            vault[..position] + (vault[position] == 'A' ? 'B' : 'A') + vault[(position + 1)..]);

        using var v = Vltx.OpenForReading(cfg);
        var ex = Assert.Catch<CryptographicException>(() => v.Decrypt("mailer.apiKey"));

        Assert.That(ex!.Message, Does.Contain("mailer.apiKey"));
        Assert.That(v.DecryptString("prod.dbPassword"), Is.EqualTo("p@ss;word"), "the other entries still read");
    }

    // -- writing ----------------------------------------------------------------------------------------

    [Test]
    public void Adds_secrets_with_the_public_key_only() {
        var cfg = Fixtures.Copy(Folder);
        var large = new string('z', Vltx.MaxSecretBytes + 1);
        var largest = new string('z', Vltx.MaxSecretBytes - 1) + "é";

        using (var v = Vltx.OpenForWriting(cfg)) {
            Assert.That(v.CanEncrypt, Is.True);
            Assert.That(v.CanDecrypt, Is.False);
            Assert.Throws<InvalidOperationException>(() => v.Decrypt("mailer.apiKey"));

            v.Set("new.secret", "hunter2 ção").Set("new.large", large).Set("new.largest", largest).Write();

            Assert.That(v.Get("new.secret"), Is.InstanceOf<SecretEntry>());
            Assert.That(v.Get("new.large"), Is.InstanceOf<LargeEntry>());
            Assert.That(v.Get("new.largest"), Is.InstanceOf<LargeEntry>(), "the limit is in bytes, not characters");
            Assert.That(v.Get("new.secret")!.Modified, Is.True);
            Assert.That(v.Get("mailer.apiKey")!.Modified, Is.False);
        }

        using var read = Vltx.OpenForReading(cfg);
        Assert.That(read.Size, Is.EqualTo(6));
        Assert.That(read.DecryptString("new.secret"), Is.EqualTo("hunter2 ção"));
        Assert.That(read.DecryptString("new.large"), Is.EqualTo(large));
        Assert.That(read.DecryptString("new.largest"), Is.EqualTo(largest));
        Assert.That(read.DecryptString("mailer.apiKey"), Is.EqualTo("smtp-secret ção"), "the others are untouched");
        Assert.That(read.Get("new.secret")!.CreatedOn, Is.EqualTo(DateTimeOffset.UtcNow).Within(TimeSpan.FromMinutes(1)));
    }

    [Test]
    public void The_largest_rsa_secret_fits() {
        var cfg = Fixtures.Copy(Folder);
        var value = new string('z', Vltx.MaxSecretBytes);

        using var v = Vltx.OpenForReading(cfg);
        v.Set("max", value);

        Assert.That(v.Get("max"), Is.InstanceOf<SecretEntry>());
        Assert.That(v.DecryptString("max"), Is.EqualTo(value));
    }

    [Test]
    public void Set_refuses_an_existing_key_and_replace_overwrites_it() {
        using var v = Vltx.OpenForReading(Fixtures.Copy(Folder));

        var ex = Assert.Throws<InvalidOperationException>(() => v.Set("mailer.apiKey", "other"));
        Assert.That(ex!.Message, Does.Contain("Replace()"));
        Assert.That(v.DecryptString("mailer.apiKey"), Is.EqualTo("smtp-secret ção"));

        v.Replace("mailer.apiKey", "other").Replace("brand.new", "value");

        Assert.That(v.DecryptString("mailer.apiKey"), Is.EqualTo("other"));
        Assert.That(v.DecryptString("brand.new"), Is.EqualTo("value"));
    }

    [Test]
    public void The_same_value_is_never_the_same_entry() {
        using var v = Vltx.OpenForWriting(Fixtures.Copy(Folder));

        v.Set("a", "same").Set("b", "same");

        Assert.That(v.Get("a")!.GetRaw(), Is.Not.EqualTo(v.Get("b")!.GetRaw()), "random salt");
    }

    [Test]
    public void Deletes_and_clears() {
        var cfg = Fixtures.Copy(Folder);
        using (var v = Vltx.OpenForWriting(cfg)) {
            Assert.That(v.Delete("mailer.apiKey"), Is.True);
            Assert.That(v.Delete("mailer.apiKey"), Is.False);
            v.Write();
        }

        using var read = Vltx.OpenForReading(cfg);
        Assert.That(read.Keys(), Is.EquivalentTo(new[] { "big.value", "prod.dbPassword" }));

        read.Clear();
        Assert.That(read.Size, Is.Zero);
        Assert.That(read.ToJson(), Does.EndWith("\"secrets\": {}\n}"));
    }

    [Test]
    public void Get_or_insert() {
        using var v = Vltx.OpenForReading(Fixtures.Copy(Folder));
        var existing = v.Get("mailer.apiKey");

        Assert.That(v.GetOrInsert("mailer.apiKey", "ignored"), Is.SameAs(existing));
        Assert.That(v.GetOrInsertComputed("mailer.apiKey", _ => new SecretEntry()), Is.SameAs(existing));

        v.GetOrInsert("inserted", "value");
        var computed = v.GetOrInsertComputed("computed", key => {
            var entry = new SecretEntry();
            entry.SetRaw(v.PublicKey!, key + "!");
            return entry;
        });

        Assert.That(v.DecryptString("inserted"), Is.EqualTo("value"));
        Assert.That(v.DecryptString("computed"), Is.EqualTo("computed!"));
        Assert.That(v.Get("computed"), Is.SameAs(computed));
    }

    [Test]
    public void A_locked_vault_does_not_decrypt() {
        using var v = Vltx.OpenForReading(Fixtures.Plain);

        v.Lock();
        Assert.That(v.CanDecrypt, Is.False);
        Assert.That(v.KeyPairMatches, Is.False);
        Assert.Throws<InvalidOperationException>(() => v.Decrypt("mailer.apiKey"));

        v.Unlock(Fixtures.Plain);
        Assert.That(v.KeyPairMatches, Is.True);
        Assert.That(v.DecryptString("prod.dbPassword"), Is.EqualTo("p@ss;word"));
    }

    // -- init -------------------------------------------------------------------------------------------

    [Test]
    public void Init_creates_the_vault_and_the_key([Values(null, "a passphrase")] string? passphrase) {
        var cfg = new VltxConfig {
            Filename = InFolder(".vltx"), PrivateKeyFilename = InFolder(".vltx.rsa"), Passphrase = passphrase,
        };

        using (var v = Vltx.Init(cfg.Filename, cfg)) {
            Assert.That(v.KeyPairMatches, Is.True);
            Assert.That(v.PublicKey!.KeySize, Is.EqualTo(4096));
            v.Set("first", "secret").Write();
        }

        var key = File.ReadAllText(cfg.PrivateKeyFilename);
        Assert.That(key, Does.StartWith(passphrase is null
            ? "-----BEGIN PRIVATE KEY-----" : "-----BEGIN ENCRYPTED PRIVATE KEY-----"));
        if (!OperatingSystem.IsWindows()) {
            Assert.That(File.GetUnixFileMode(cfg.PrivateKeyFilename),
                Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite), "only its owner reads the key");
        }

        using var read = Vltx.OpenForReading(cfg);
        Assert.That(read.DecryptString("first"), Is.EqualTo("secret"));

        // Init again: the key and the secrets are kept.
        using var again = Vltx.Init(cfg.Filename, cfg);
        Assert.That(File.ReadAllText(cfg.PrivateKeyFilename), Is.EqualTo(key));
        Assert.That(again.DecryptString("first"), Is.EqualTo("secret"));
    }

    [Test]
    public void Init_needs_a_private_key() {
        Assert.Throws<ArgumentException>(() => Vltx.Init(InFolder(".vltx"), new VltxConfig()));
        Assert.That(File.Exists(InFolder(".vltx")), Is.False);
    }

    // -- the file ---------------------------------------------------------------------------------------

    [Test]
    public void Keys_are_written_as_json_stringify_writes_them() {
        using var v = Vltx.OpenForWriting(Fixtures.Copy(Folder));
        v.Clear();
        v.Set("ção \"q\" \\ / + <>&' \u2028 \t é€😀", "value");

        // JSON.stringify of the same key, by Node.
        Assert.That(v.ToJson(), Does.Contain("        \"ção \\\"q\\\" \\\\ / + <>&' \u2028 \\t é€😀\": \""));
    }

    [Test]
    public void Any_key_and_any_value_come_back([Values("", " ", "línea 1\nline 2\t\"quoted\" \\ 😀", "{vltx:x}")] string value) {
        var cfg = Fixtures.Copy(Folder);
        const string key = "a key: with \"quotes\", a \\ and 😀";

        using (var v = Vltx.OpenForWriting(cfg)) {
            v.Set(key, value).Write();
        }

        using var read = Vltx.OpenForReading(cfg);
        Assert.That(read.DecryptString(key), Is.EqualTo(value));
    }

    [Test]
    public void Write_replaces_the_file_and_leaves_nothing_behind() {
        var cfg = Fixtures.Copy(Folder);

        using var v = Vltx.OpenForWriting(cfg);
        v.Set("new", "secret").Write();

        Assert.That(Directory.GetFiles(Folder).Select(Path.GetFileName), Is.EqualTo(new[] { ".vltx" }));
        Assert.That(File.ReadAllText(cfg.Filename!), Is.EqualTo(v.ToJson()));
        Assert.That(File.ReadAllBytes(cfg.Filename!)[0], Is.EqualTo((byte) '{'), "no BOM");
    }

    [Test]
    public void Write_follows_a_link_to_the_vault() {
        if (OperatingSystem.IsWindows()) {
            Assert.Ignore("links need a privilege on Windows");
        }

        var cfg = Fixtures.Copy(Folder);
        var link = InFolder("link.vltx");
        File.CreateSymbolicLink(link, cfg.Filename!);

        using var v = Vltx.OpenForWriting(new VltxConfig { Filename = link });
        v.Set("through.link", "secret").Write();

        Assert.That(new FileInfo(link).LinkTarget, Is.Not.Null, "still a link");
        Assert.That(File.ReadAllText(cfg.Filename!), Does.Contain("through.link"));
    }

    [Test]
    public void Write_can_go_to_another_file() {
        using var v = Vltx.OpenForReading(Fixtures.Plain);

        v.Write(InFolder("copy.vltx"));

        Assert.That(File.ReadAllText(InFolder("copy.vltx")), Is.EqualTo(File.ReadAllText(Fixtures.Path("plain.vltx"))));
    }

    [Test]
    public void A_vault_without_keys_is_not_written() {
        using var v = new Vltx(new VltxConfig { Filename = InFolder("empty.vltx") });

        Assert.That(v.CanEncrypt, Is.False);
        Assert.Throws<InvalidOperationException>(() => v.Set("key", "value"));
        Assert.Throws<InvalidOperationException>(() => v.Write());
        Assert.That(File.Exists(InFolder("empty.vltx")), Is.False);
    }

    [Test]
    public void Reading_what_is_not_a_vault_leaves_the_vault_as_it_was() {
        var bad = InFolder("bad.vltx");
        var badEntry = File.ReadAllText(Fixtures.Path("passphrase.vltx")).Replace("\"mailer.apiKey\": \"", "\"mailer.apiKey\": \"!");
        File.WriteAllText(bad, badEntry);

        using var v = Vltx.OpenForReading(Fixtures.Plain);
        Assert.Throws<InvalidDataException>(() => v.Read(bad));

        Assert.That(v.KeyPairMatches, Is.True, "the public key of the bad file was not taken");
        Assert.That(v.DecryptString("prod.dbPassword"), Is.EqualTo("p@ss;word"));
        Assert.Throws<FormatException>(() => v.Load(new Dictionary<string, string> { ["a"] = "not an entry" }));
        Assert.That(v.Size, Is.EqualTo(3));
    }

    [Test]
    public void Init_refuses_a_vault_of_another_key() {
        var cfg = Fixtures.Copy(Folder);
        var before = File.ReadAllText(cfg.Filename!);

        var ex = Assert.Catch<CryptographicException>(() => Vltx.Init(cfg.Filename!, Fixtures.WithPassphrase));

        Assert.That(ex!.Message, Is.EqualTo("Private key does not match vault's public key"));
        Assert.That(File.ReadAllText(cfg.Filename!), Is.EqualTo(before));
    }

    [Test]
    public void Resolves_references_side_by_side() {
        using var v = Vltx.OpenForReading(Fixtures.Plain);

        Assert.That(v.Resolve("{vltx:prod.dbPassword}{vltx:prod.dbPassword}"), Is.EqualTo("p@ss;wordp@ss;word"));
        Assert.That(v.Resolve("{vltx:prod.dbPassword} {not a reference} }"), Is.EqualTo("p@ss;word {not a reference} }"));
        Assert.Throws<KeyNotFoundException>(() => v.Resolve("{vltx:}"));
        Assert.Throws<KeyNotFoundException>(() => v.Resolve("{vltx:PROD.DBPASSWORD}"), "case-sensitive");
    }

    // -- references -------------------------------------------------------------------------------------

    [Test]
    public void Resolves_references_inside_a_value() {
        using var v = Vltx.OpenForReading(Fixtures.Plain);

        Assert.That(v.Resolve("no reference"), Is.EqualTo("no reference"));
        Assert.That(v.Resolve("{vltx:prod.dbPassword}"), Is.EqualTo("p@ss;word"));
        Assert.That(
            v.Resolve("Server=db;Password={vltx:prod.dbPassword};Database={vltx:prod.dbPassword}"),
            Is.EqualTo("Server=db;Password=p@ss;word;Database=p@ss;word"));
    }

    [Test]
    public void A_secret_is_never_read_as_a_reference() {
        using var v = Vltx.OpenForReading(Fixtures.Copy(Folder));
        v.Set("tricky", "{vltx:prod.dbPassword}");

        Assert.That(v.Resolve("a={vltx:tricky};b={vltx:prod.dbPassword}"),
            Is.EqualTo("a={vltx:prod.dbPassword};b=p@ss;word"));
    }

    [Test]
    public void A_reference_that_cannot_be_resolved_throws() {
        using var v = Vltx.OpenForReading(Fixtures.Plain);

        Assert.That(Assert.Throws<KeyNotFoundException>(() => v.Resolve("{vltx:nope}"))!.Message, Does.Contain("nope"));
        Assert.Throws<FormatException>(() => v.Resolve("{vltx:mailer.apiKey"));
    }

    // -- logger -----------------------------------------------------------------------------------------

    [Test]
    public void Says_what_it_does_to_the_logger() {
        var lines = new List<string>();
        var logger = new Logger { Debug = lines.Add, Info = lines.Add, Warn = lines.Add };

        using var v = Vltx.OpenForReading(Fixtures.Plain with { Logger = logger });
        v.Get("missing");

        Assert.That(lines, Does.Contain("Loaded 3 secrets into vault.")
            .And.Contain("Vault unlocked").And.Contain("missing not found in vault."));
        Assert.That(string.Join("\n", lines), Does.Not.Contain("p@ss"));
    }
}
