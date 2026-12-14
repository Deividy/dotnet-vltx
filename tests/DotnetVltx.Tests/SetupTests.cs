namespace DotnetVltx.Tests;

[TestFixture]
[NonParallelizable] // changes the environment of the process
public class SetupTests : TempFolderTests {
    private static readonly string[] s_variables = [Env.FileVariable, Env.KeyFileVariable, Env.PassphraseVariable];

    private readonly Dictionary<string, string?> _saved = [];

    [SetUp]
    public void ClearEnvironment() {
        foreach (var name in s_variables) {
            _saved[name] = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, null);
        }

        Vltx.ClearAll();
    }

    [TearDown]
    public void RestoreEnvironment() {
        foreach (var (name, value) in _saved) {
            Environment.SetEnvironmentVariable(name, value);
        }

        Vltx.ClearAll();
    }

    [Test]
    public void Defaults_are_the_cli_files_in_the_current_directory() {
        var cfg = Env.GetConfig();

        Assert.That(cfg.Filename, Is.EqualTo(Path.Combine(Directory.GetCurrentDirectory(), ".vltx")));
        Assert.That(cfg.PrivateKeyFilename, Is.EqualTo(Path.Combine(Directory.GetCurrentDirectory(), ".vltx.rsa")));
        Assert.That(cfg.Passphrase, Is.Null);
    }

    [Test]
    public void The_environment_fills_in_what_the_options_leave_out() {
        Environment.SetEnvironmentVariable("VLTX_FILE", "env.vault");
        Environment.SetEnvironmentVariable("VLTX_KEY_FILE", "env.rsa");
        Environment.SetEnvironmentVariable("VLTX_PASSPHRASE", "env");

        Assert.That(Env.GetConfig(), Is.EqualTo(new VltxConfig {
            Filename = "env.vault", PrivateKeyFilename = "env.rsa", Passphrase = "env",
        }));
        Assert.That(Env.GetConfig(new VltxConfig { Filename = "mine.vault", Passphrase = "mine", Alias = "a" }),
            Is.EqualTo(new VltxConfig {
                Filename = "mine.vault", PrivateKeyFilename = "env.rsa", Passphrase = "mine", Alias = "a",
            }));
    }

    [Test]
    public void Setup_gives_the_vault_of_the_environment_once() {
        Environment.SetEnvironmentVariable("VLTX_FILE", Fixtures.Path("passphrase.vltx"));
        Environment.SetEnvironmentVariable("VLTX_KEY_FILE", Fixtures.Path("passphrase.vltx.rsa"));
        Environment.SetEnvironmentVariable("VLTX_PASSPHRASE", Fixtures.Passphrase);

        var first = Vltx.Setup();
        var secret = first.TagFunction;

        Assert.That(secret("prod.dbPassword"), Is.EqualTo("p@ss;word"));
        Assert.That(Vltx.Setup(), Is.SameAs(first));
        Assert.That(Vltx.Setup(new VltxConfig { Filename = "ignored: same alias" }), Is.SameAs(first));
    }

    [Test]
    public void Setup_keeps_a_vault_per_alias() {
        var plain = Vltx.Setup(Fixtures.Plain with { Alias = "plain" });
        var other = Vltx.Setup(Fixtures.WithPassphrase with { Alias = "other" });

        Assert.That(other, Is.Not.SameAs(plain));
        Assert.That(Vltx.Setup(new VltxConfig { Alias = "plain" }), Is.SameAs(plain));

        Assert.That(Vltx.Remove("plain"), Is.SameAs(plain));
        Assert.That(Vltx.Remove("plain"), Is.Null);
        Assert.That(Vltx.Setup(Fixtures.Plain with { Alias = "plain" }), Is.Not.SameAs(plain));

        Vltx.ClearAll();
        Assert.That(Vltx.Remove("other"), Is.Null);
    }

    [Test]
    public void Setup_from_several_threads_gives_one_vault() {
        var vaults = new Vltx[32];

        Parallel.For(0, vaults.Length, i => vaults[i] = Vltx.Setup(Fixtures.Plain));

        Assert.That(vaults.Distinct().Count(), Is.EqualTo(1));
    }

    [Test]
    public void Setup_with_a_key_that_cannot_be_read_keeps_nothing() {
        Assert.Catch<System.Security.Cryptography.CryptographicException>(
            () => Vltx.Setup(Fixtures.WithPassphrase with { Passphrase = "nope" }));

        Assert.That(Vltx.Remove("vltx"), Is.Null);
        Assert.That(Vltx.Setup(Fixtures.WithPassphrase).DecryptString("prod.dbPassword"), Is.EqualTo("p@ss;word"));
    }

    [Test]
    public void A_dotenv_value_can_have_an_equals_sign_and_the_last_one_wins() {
        File.WriteAllText(InFolder(".env"), "URL=postgres://u:p@h/db?a=b&c=d\nSAME=1\nSAME=2\n=nothing\n");

        var values = DotEnv.Parse(InFolder(".env"));

        Assert.That(values, Has.Count.EqualTo(2));
        Assert.That(values["URL"], Is.EqualTo("postgres://u:p@h/db?a=b&c=d"));
        Assert.That(values["SAME"], Is.EqualTo("2"));
    }

    [Test]
    public void The_dotenv_file_is_loaded_into_the_environment() {
        Environment.SetEnvironmentVariable("VLTX_FILE", "already set");
        File.WriteAllText(InFolder(".env"), """
            # the vault
            OTHER=1
            VLTX_FILE=dotenv.vault
            export VLTX_KEY_FILE="/keys/with spaces.rsa"
              VLTX_PASSPHRASE = 'single'
            EMPTY=
            not a variable
            """);

        var values = DotEnv.Config(InFolder(".env"));

        Assert.That(values, Has.Count.EqualTo(5));
        Assert.That(values["EMPTY"], Is.Empty);
        Assert.That(Env.GetConfig(), Is.EqualTo(new VltxConfig {
            Filename = "already set", PrivateKeyFilename = "/keys/with spaces.rsa", Passphrase = "single",
        }), "a variable that is already set is kept");

        Environment.SetEnvironmentVariable("OTHER", null);
        Environment.SetEnvironmentVariable("EMPTY", null);
    }

    [Test]
    public void A_missing_dotenv_file_is_fine() {
        Assert.That(DotEnv.Config(InFolder("nope.env")), Is.Empty);
        Assert.That(DotEnv.Parse(InFolder("nope.env")), Is.Empty);
    }

    [Test]
    public void The_key_and_the_passphrase_are_not_printed() {
        var text = new VltxConfig { Filename = ".vltx", PrivateKey = "PEM-CONTENT", Passphrase = "hunter2" }.ToString();

        Assert.That(text, Does.Not.Contain("hunter2").And.Not.Contain("PEM-CONTENT"));
        Assert.That(text, Does.Contain(".vltx"));
    }
}
