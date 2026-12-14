using System.Reflection;

namespace DotnetVltx.Cli;

/// <summary>What the command line asks for.</summary>
internal sealed record Arguments {
    public string Command { get; init; } = "";
    public string? VaultFile { get; init; }
    public string? KeyFile { get; init; }
    public bool Passphrase { get; init; }
    public int Verbose { get; init; } = 1;
    public bool Help { get; init; }
    public bool Version { get; init; }
    public string? Key { get; init; }
    public string? Value { get; init; }
}

/// <summary>A mistake in the command line: the message is shown with a hint to <c>--help</c>.</summary>
internal sealed class UsageException(string message) : Exception(message);

internal static class Cli {
    private sealed record CommandSpec(
        string Usage, string Description, string[] Positionals, bool KeyFileAndPassphrase,
        Func<Arguments, int> Handler);

    private static readonly Dictionary<string, CommandSpec> s_commands = new(StringComparer.Ordinal) {
        ["init"] = new("init", "Create a new vault, generating a key pair if needed",
            [], true, Commands.InitHandler),
        ["add"] = new("add <key> <value>", "Encrypt and add a new secret (fails if key exists)",
            ["key", "value"], false, Commands.AddHandler),
        ["delete"] = new("delete <key>", "Remove a secret from the vault",
            ["key"], false, Commands.DeleteHandler),
        ["replace"] = new("replace <key> <value>", "Encrypt and insert or overwrite a secret",
            ["key", "value"], false, Commands.ReplaceHandler),
        ["get"] = new("get <key>", "Decrypt and print a secret value",
            ["key"], true, Commands.GetHandler),
        ["list"] = new("list", "List all secret keys in the vault",
            [], false, Commands.ListHandler),
    };

    public static string Version =>
        typeof(Cli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0] ?? "0.0.0";

    public static int Run(string[] args) {
        try {
            if (args.Length == 0) {
                Console.WriteLine(Help());
                Log.Error("Please specify a command.");
                return 1;
            }

            var arguments = Parse(args);
            if (arguments.Version) {
                Console.WriteLine(Version);
                return 0;
            }

            if (arguments.Help) {
                Console.WriteLine(Help(arguments.Command));
                return 0;
            }

            Log.SetLogLevel(arguments.Verbose);
            return s_commands[arguments.Command].Handler(arguments);
        } catch (UsageException ex) {
            Log.Error(ex.Message);
            Console.Error.WriteLine("Try 'vltx --help'.");
            return 1;
        } catch (Exception ex) {
            Log.Error(ex.Message);
            return 1;
        }
    }

    internal static Arguments Parse(string[] args) {
        var arguments = new Arguments();
        var positionals = new List<string>();
        var optionsEnded = false;

        for (var i = 0; i < args.Length; i++) {
            var arg = args[i];

            // Everything after "--" is a key or a value, even when it starts with "-".
            if (optionsEnded || !arg.StartsWith('-') || arg == "-") {
                positionals.Add(arg);
                continue;
            }

            if (arg == "--") {
                optionsEnded = true;
                continue;
            }

            string name = arg;
            string? inline = null;
            if (arg.StartsWith("--", StringComparison.Ordinal) && arg.IndexOf('=') is > 0 and var equals) {
                name = arg[..equals];
                inline = arg[(equals + 1)..];
            }

            string Value() => inline
                ?? (i + 1 < args.Length ? args[++i] : throw new UsageException($"Missing value for {name}"));

            switch (name) {
                case "--vault-file" or "-f":
                    arguments = arguments with { VaultFile = Value() };
                    break;
                case "--key-file" or "-k":
                    arguments = arguments with { KeyFile = Value() };
                    break;
                case "--passphrase" or "-p":
                    arguments = arguments with { Passphrase = true };
                    break;
                case "--verbose" or "-v":
                    arguments = arguments with {
                        Verbose = int.TryParse(Value(), out var verbose)
                            ? verbose
                            : throw new UsageException("--verbose takes a number: debug = 3, info = 2, warn = 1, silent = 0"),
                    };
                    break;
                case "--help" or "-h":
                    arguments = arguments with { Help = true };
                    break;
                case "--version":
                    arguments = arguments with { Version = true };
                    break;
                default:
                    throw new UsageException($"Unknown argument: {name}");
            }
        }

        if (arguments.Help || arguments.Version) {
            return arguments with { Command = positionals.FirstOrDefault(s_commands.ContainsKey) ?? "" };
        }

        if (positionals.Count == 0) {
            throw new UsageException("Please specify a command.");
        }

        if (!s_commands.TryGetValue(positionals[0], out var command)) {
            throw new UsageException($"Unknown command: {positionals[0]}");
        }

        var given = positionals.Count - 1;
        if (given < command.Positionals.Length) {
            throw new UsageException(
                $"Not enough arguments: vltx {command.Usage} (missing {command.Positionals[given]})");
        }

        if (given > command.Positionals.Length) {
            throw new UsageException($"Too many arguments: vltx {command.Usage}");
        }

        if (!command.KeyFileAndPassphrase && (arguments.KeyFile is not null || arguments.Passphrase)) {
            throw new UsageException($"vltx {positionals[0]} needs no private key: remove --key-file / --passphrase");
        }

        return arguments with {
            Command = positionals[0],
            Key = given > 0 ? positionals[1] : null,
            Value = given > 1 ? positionals[2] : null,
        };
    }

    internal static string Help(string? command = null) {
        const string vaultFile = "  -f, --vault-file  Path to the vault JSON file [$VLTX_FILE]";
        const string keyFile = """
              -k, --key-file    Private key path (created if absent by init) [$VLTX_KEY_FILE]
              -p, --passphrase  Read passphrase from stdin (piped) or an interactive prompt;
                                prefer $VLTX_PASSPHRASE via .env to avoid shell history
            """;
        const string common = """
              -v, --verbose     Set output verbosity: debug = 3, info = 2, warn = 1, silent = 0
                                [default: 1]
              -h, --help        Show help
                  --version     Show version number
            """;

        if (!string.IsNullOrEmpty(command) && s_commands.TryGetValue(command, out var spec)) {
            return $"""
                vltx {spec.Usage}

                {spec.Description}

                Options:
                {vaultFile}
                {(spec.KeyFileAndPassphrase ? keyFile + "\n" : "")}{common}
                """;
        }

        var width = s_commands.Values.Max(c => c.Usage.Length);
        var commands = string.Join("\n", s_commands.Values.Select(
            c => $"  vltx {c.Usage.PadRight(width)}  {c.Description}"));

        return $"""
            vltx <command> [options]

            Commands:
            {commands}

            Options:
            {vaultFile}
            {keyFile}
            {common}
            vltx {Version} - https://github.com/Deividy/dotnet-vltx
            """;
    }
}
