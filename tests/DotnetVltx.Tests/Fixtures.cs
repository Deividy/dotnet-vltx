namespace DotnetVltx.Tests;

/// <summary>
/// Vaults and keys written by the real vltx CLI 2.0 (Node): what <c>npx @brpvieira/vltx</c> writes, this port
/// must read. Test keys only.
/// </summary>
internal static class Fixtures {
    public const string Passphrase = "test-passphrase";

    public static readonly string Big = new string('x', 300) + "-large-entry-" + new string('y', 300) + " çã€";

    public static string Path(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public static VltxConfig Plain => new() {
        Filename = Path("plain.vltx"),
        PrivateKeyFilename = Path("plain.vltx.rsa"),
    };

    public static VltxConfig WithPassphrase => new() {
        Filename = Path("passphrase.vltx"),
        PrivateKeyFilename = Path("passphrase.vltx.rsa"),
        Passphrase = Passphrase,
    };

    /// <summary>A copy of the plain vault that a test can write to.</summary>
    public static VltxConfig Copy(string folder) {
        var filename = System.IO.Path.Combine(folder, ".vltx");
        File.Copy(Path("plain.vltx"), filename);
        return Plain with { Filename = filename };
    }
}

/// <summary>A folder for the files of a test, deleted after it.</summary>
public abstract class TempFolderTests {
    protected string Folder { get; private set; } = null!;

    [SetUp]
    public void CreateFolder() => Folder = Directory.CreateTempSubdirectory("vltx-tests-").FullName;

    [TearDown]
    public void DeleteFolder() => Directory.Delete(Folder, recursive: true);

    protected string InFolder(string name) => Path.Combine(Folder, name);
}
