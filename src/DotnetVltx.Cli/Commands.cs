using System.Text;

namespace DotnetVltx.Cli;

// Port of src/bin/commands.ts of https://github.com/brpvieira/vltx

internal static class Commands {
    public static int InitHandler(Arguments argv) {
        var cfg = ResolveConfig(argv);
        using var v = Vltx.Init(cfg.Filename!, cfg, cfg.Logger);

        Log.Normal($"Vault initialized:  {cfg.Filename}");
        Log.Normal($"Private key:        {cfg.PrivateKeyFilename}");
        return 0;
    }

    public static int AddHandler(Arguments argv) {
        var cfg = ResolveConfig(argv);
        using var v = Vltx.OpenForWriting(cfg);

        v.Set(argv.Key!, argv.Value!);
        v.Write();
        Log.Normal($"Added: {argv.Key}");
        return 0;
    }

    public static int DeleteHandler(Arguments argv) {
        var cfg = ResolveConfig(argv);
        using var v = Vltx.OpenForWriting(cfg);

        if (!v.Delete(argv.Key!)) {
            Log.Error($"Key not found: {argv.Key}");
            return 1;
        }

        v.Write();
        Log.Normal($"Deleted: {argv.Key}");
        return 0;
    }

    public static int ReplaceHandler(Arguments argv) {
        var cfg = ResolveConfig(argv);
        using var v = Vltx.OpenForWriting(cfg);

        v.Replace(argv.Key!, argv.Value!);
        v.Write();
        Log.Normal($"Replaced: {argv.Key}");
        return 0;
    }

    public static int GetHandler(Arguments argv) {
        var cfg = ResolveConfig(argv);
        using var v = Vltx.OpenForReading(cfg);

        var value = v.DecryptString(argv.Key!);
        if (value is null) {
            Log.Error($"Key not found: {argv.Key}");
            return 1;
        }

        Log.Normal(value);
        return 0;
    }

    public static int ListHandler(Arguments argv) {
        var cfg = ResolveConfig(argv);
        using var v = Vltx.OpenForWriting(cfg);

        Helpers.ListKeys(v);
        return 0;
    }

    private static VltxConfig ResolveConfig(Arguments argv) => Env.GetConfig(new VltxConfig {
        Filename = argv.VaultFile,
        PrivateKeyFilename = argv.KeyFile,
        Passphrase = argv.Passphrase ? ReadPassphrase() : null,
        Logger = Logger.Std,
    });

    private static string ReadPassphrase() =>
        Console.IsInputRedirected ? Console.In.ReadToEnd().TrimEnd() : PromptInteractive();

    // The prompt goes to stderr, and what is typed is not shown.
    private static string PromptInteractive() {
        Console.Error.Write("Passphrase: ");

        var passphrase = new StringBuilder();
        while (true) {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) {
                break;
            }

            if (key.Key == ConsoleKey.Backspace) {
                if (passphrase.Length > 0) {
                    passphrase.Length--;
                }
            } else if (!char.IsControl(key.KeyChar)) {
                passphrase.Append(key.KeyChar);
            }
        }

        Console.Error.WriteLine();
        return passphrase.ToString();
    }
}
