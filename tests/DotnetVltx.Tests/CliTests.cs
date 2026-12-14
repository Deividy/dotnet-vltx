using DotnetVltx.Cli;

namespace DotnetVltx.Tests;

[TestFixture]
[NonParallelizable] // redirects the console
public class CliTests : TempFolderTests {
    private TextWriter _out = null!;
    private TextWriter _error = null!;
    private TextReader _in = null!;
    private StringWriter _stdout = null!;
    private StringWriter _stderr = null!;

    [SetUp]
    public void RedirectConsole() {
        (_out, _error, _in) = (Console.Out, Console.Error, Console.In);
        Console.SetOut(_stdout = new StringWriter());
        Console.SetError(_stderr = new StringWriter());
    }

    [TearDown]
    public void RestoreConsole() {
        Console.SetOut(_out);
        Console.SetError(_error);
        Console.SetIn(_in);
        Log.SetLogLevel(LogLevel.Info);
    }

    private int Run(params string[] args) {
        _stdout.GetStringBuilder().Clear();
        _stderr.GetStringBuilder().Clear();
        return DotnetVltx.Cli.Cli.Run(args);
    }

    private string Stdout => _stdout.ToString().ReplaceLineEndings("\n");

    private string Stderr => _stderr.ToString().ReplaceLineEndings("\n");

    [Test]
    public void The_commands_of_the_original_cli() {
        var cfg = Fixtures.Copy(Folder);
        string[] vault = ["-f", cfg.Filename!];
        string[] key = ["--key-file", cfg.PrivateKeyFilename!];

        Assert.That(Run(["add", "db.url", "postgres://user:pass@host/db", .. vault]), Is.Zero);
        Assert.That(Stdout, Is.EqualTo("Added: db.url\n"));

        Assert.That(Run(["add", "db.url", "again", .. vault]), Is.EqualTo(1));
        Assert.That(Stderr, Does.Contain("Replace()"));

        Assert.That(Run(["replace", "db.url", "postgres://new", $"--vault-file={cfg.Filename}"]), Is.Zero);
        Assert.That(Stdout, Is.EqualTo("Replaced: db.url\n"));

        Assert.That(Run(["get", "db.url", .. vault, .. key]), Is.Zero);
        Assert.That(Stdout, Is.EqualTo("postgres://new\n"));

        Assert.That(Run(["list", .. vault]), Is.Zero);
        var lines = Stdout.Split('\n');
        Assert.That(lines[0], Is.EqualTo($"{cfg.Filename}  (4 secrets)"));
        Assert.That(lines[1], Does.Match(@"^KEY +TYPE +CREATED +MODIFIED$"));
        Assert.That(lines[3], Does.Match(@"^big\.value +Large   \d{4}-\d\d-\d\d \d\d:\d\d:\d\d  \d{4}-\d\d-\d\d \d\d:\d\d:\d\d$"));
        Assert.That(lines[4], Does.StartWith("db.url "));
        Assert.That(Stdout, Does.Not.Contain("postgres"), "list never decrypts");

        Assert.That(Run(["delete", "db.url", .. vault]), Is.Zero);
        Assert.That(Stdout, Is.EqualTo("Deleted: db.url\n"));
        Assert.That(Run(["delete", "db.url", .. vault]), Is.EqualTo(1));
        Assert.That(Stderr, Does.Contain("Key not found: db.url"));
        Assert.That(Run(["get", "db.url", .. vault, .. key]), Is.EqualTo(1));
        Assert.That(Stderr, Does.Contain("Key not found: db.url"));
    }

    [Test]
    public void Init_creates_a_vault_and_the_passphrase_can_be_piped() {
        string[] files = ["-f", InFolder("my.vault"), "-k", InFolder("my.rsa")];

        Console.SetIn(new StringReader("piped passphrase\n"));
        Assert.That(Run(["init", "--passphrase", .. files]), Is.Zero);
        Assert.That(Stdout, Does.Contain($"Vault initialized:  {InFolder("my.vault")}")
            .And.Contain($"Private key:        {InFolder("my.rsa")}"));
        Assert.That(File.ReadAllText(InFolder("my.rsa")), Does.StartWith("-----BEGIN ENCRYPTED PRIVATE KEY-----"));

        Assert.That(Run(["list", "-f", InFolder("my.vault")]), Is.Zero);
        Assert.That(Stdout, Does.Contain("(0 secrets)").And.Contain("(empty)"));

        Assert.That(Run(["add", "-f", InFolder("my.vault"), "--", "-k", "--starts-with-dashes"]), Is.Zero);

        Console.SetIn(new StringReader("piped passphrase\n"));
        Assert.That(Run(["get", "-p", .. files, "--", "-k"]), Is.Zero, Stderr);
        Assert.That(Stdout, Is.EqualTo("--starts-with-dashes\n"));

        Console.SetIn(new StringReader("wrong\n"));
        Assert.That(Run(["get", "-p", .. files, "--", "-k"]), Is.EqualTo(1));
    }

    [Test]
    public void Verbose_says_more_and_zero_says_less() {
        var cfg = Fixtures.Copy(Folder);

        Assert.That(Run("list", "-f", cfg.Filename!, "-v", "3"), Is.Zero);
        Assert.That(Stdout, Does.Contain("[DEBUG] Public key loaded.").And.Contain("[INFO] Loaded 3 secrets into vault."));

        Assert.That(Run("delete", "nope", "-f", cfg.Filename!, "--verbose=0"), Is.EqualTo(1));
        Assert.That(Stdout, Is.Empty);
        Assert.That(Stderr, Is.EqualTo("[ERROR] Key not found: nope\n"));
    }

    [TestCase(new string[0], "Please specify a command.")]
    [TestCase(new[] { "-v", "1" }, "Please specify a command.")]
    [TestCase(new[] { "bogus" }, "Unknown command: bogus")]
    [TestCase(new[] { "get" }, "missing key")]
    [TestCase(new[] { "add", "key" }, "missing value")]
    [TestCase(new[] { "list", "extra" }, "Too many arguments")]
    [TestCase(new[] { "list", "--nope" }, "Unknown argument: --nope")]
    [TestCase(new[] { "list", "-f" }, "Missing value for -f")]
    [TestCase(new[] { "list", "-v", "loud" }, "--verbose takes a number")]
    [TestCase(new[] { "add", "key", "value", "-p" }, "needs no private key")]
    public void A_mistake_in_the_command_line_fails_with_a_hint(string[] args, string message) {
        Assert.That(Run(args), Is.EqualTo(1));
        Assert.That(Stderr, Does.Contain(message));
    }

    [Test]
    public void A_value_after_two_dashes_is_never_an_option() {
        var cfg = Fixtures.Copy(Folder);

        Assert.That(Run("add", "-f", cfg.Filename!, "--", "flag", "--help"), Is.Zero);
        Assert.That(Stdout, Is.EqualTo("Added: flag\n"));
        Assert.That(Run("replace", "-f", cfg.Filename!, "--", "flag", "--version"), Is.Zero);
        Assert.That(Run("get", "-f", cfg.Filename!, "-k", cfg.PrivateKeyFilename!, "flag"), Is.Zero);
        Assert.That(Stdout, Is.EqualTo("--version\n"));
    }

    [Test]
    public void An_empty_value_is_a_value() {
        var cfg = Fixtures.Copy(Folder);

        Assert.That(Run("add", "empty", "", "-f", cfg.Filename!), Is.Zero);
        Assert.That(Run("get", "empty", "-f", cfg.Filename!, "-k", cfg.PrivateKeyFilename!), Is.Zero);
        Assert.That(Stdout, Is.EqualTo("\n"));
    }

    [Test]
    public void Init_on_a_vault_of_another_key_fails_and_changes_nothing() {
        var cfg = Fixtures.Copy(Folder);
        var before = File.ReadAllText(cfg.Filename!);

        Assert.That(Run("init", "-f", cfg.Filename!, "-k", InFolder("new.rsa")), Is.EqualTo(1));
        Assert.That(Stderr, Does.Contain("Private key does not match vault's public key"));
        Assert.That(File.ReadAllText(cfg.Filename!), Is.EqualTo(before));
    }

    [Test]
    public void The_variables_say_where_the_vault_is() {
        var cfg = Fixtures.Copy(Folder);
        var saved = (Environment.GetEnvironmentVariable("VLTX_FILE"), Environment.GetEnvironmentVariable("VLTX_KEY_FILE"));
        try {
            Environment.SetEnvironmentVariable("VLTX_FILE", cfg.Filename);
            Environment.SetEnvironmentVariable("VLTX_KEY_FILE", cfg.PrivateKeyFilename);

            Assert.That(Run("get", "prod.dbPassword"), Is.Zero);
            Assert.That(Stdout, Is.EqualTo("p@ss;word\n"));
            Assert.That(Run("get", "prod.dbPassword", "-f", InFolder("nope.vltx")), Is.EqualTo(1), "an option wins");
        } finally {
            Environment.SetEnvironmentVariable("VLTX_FILE", saved.Item1);
            Environment.SetEnvironmentVariable("VLTX_KEY_FILE", saved.Item2);
        }
    }

    [Test]
    public void Help_and_version() {
        Assert.That(Run("--help"), Is.Zero);
        Assert.That(Stdout, Does.Contain("vltx <command> [options]").And.Contain("vltx replace <key> <value>")
            .And.Contain("https://github.com/Deividy/dotnet-vltx"));

        Assert.That(Run("get", "-h"), Is.Zero);
        Assert.That(Stdout, Does.StartWith("vltx get <key>").And.Contain("--passphrase"));

        Assert.That(Run("list", "--help"), Is.Zero);
        Assert.That(Stdout, Does.Not.Contain("--passphrase"));

        Assert.That(Run("--version"), Is.Zero);
        Assert.That(Stdout, Does.Match(@"^\d+\.\d+\.\d+"));
    }
}
