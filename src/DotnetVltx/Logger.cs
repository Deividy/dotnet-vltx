namespace DotnetVltx;

// Port of src/core/logger.ts of https://github.com/brpvieira/vltx

/// <summary>The levels of <see cref="Log"/>.</summary>
public enum LogLevel {
    /// <summary>Every internal step.</summary>
    Debug = 0,

    /// <summary>File reads, key loads, secret counts.</summary>
    Info = 1,

    /// <summary>Something to look at.</summary>
    Warn = 2,

    /// <summary>Something failed.</summary>
    Error = 3,

    /// <summary>The output of a command: always written.</summary>
    Normal = 4,
}

/// <summary>
/// Where a vault says what it does: give the handlers you want. See <see cref="Noop"/> and <see cref="Std"/>.
/// </summary>
public sealed record Logger {
    /// <summary>Every internal step.</summary>
    public Action<string>? Debug { get; init; }

    /// <summary>File reads, key loads, secret counts.</summary>
    public Action<string>? Info { get; init; }

    /// <summary>Something to look at.</summary>
    public Action<string>? Warn { get; init; }

    /// <summary>Something failed.</summary>
    public Action<string>? Error { get; init; }

    /// <summary>The output of a command.</summary>
    public Action<string>? Normal { get; init; }

    /// <summary>Says nothing (the default of a vault).</summary>
    public static Logger Noop { get; } = new();

    /// <summary>Writes to the console through <see cref="Log"/> (what the CLI uses).</summary>
    public static Logger Std { get; } = new() {
        Debug = Log.Debug,
        Info = Log.Info,
        Warn = Log.Warn,
        Error = Log.Error,
        Normal = Log.Normal,
    };
}

/// <summary>The console log of the CLI: errors to stderr, the rest to stdout, above a level.</summary>
public static class Log {
    private const string Reset = "\x1b[0m";

    private static int s_threshold = (int) LogLevel.Info;

    /// <summary>Sets the lowest level that is written.</summary>
    public static void SetLogLevel(LogLevel level) => s_threshold = (int) level;

    /// <summary>
    /// Sets the level as the <c>--verbose</c> option of the CLI: debug = 3, info = 2, warn = 1, silent = 0.
    /// </summary>
    public static void SetLogLevel(int verbosity) => s_threshold = (int) LogLevel.Error - verbosity;

    /// <summary>Every internal step.</summary>
    public static void Debug(string message) => DoLog(LogLevel.Debug, message);

    /// <summary>File reads, key loads, secret counts.</summary>
    public static void Info(string message) => DoLog(LogLevel.Info, message);

    /// <summary>Something to look at.</summary>
    public static void Warn(string message) => DoLog(LogLevel.Warn, message);

    /// <summary>Something failed (stderr).</summary>
    public static void Error(string message) => DoLog(LogLevel.Error, message);

    /// <summary>The output of a command: always written.</summary>
    public static void Normal(string message) => DoLog(LogLevel.Normal, message);

    private static void DoLog(LogLevel level, string message) {
        if ((int) level < s_threshold) {
            return;
        }

        var isError = level == LogLevel.Error;
        var stream = isError ? Console.Error : Console.Out;
        var useTty = !(isError ? Console.IsErrorRedirected : Console.IsOutputRedirected);

        if (level == LogLevel.Normal) {
            stream.WriteLine(message);
        } else if (useTty) {
            var (text, symbolColor, symbol) = level switch {
                LogLevel.Debug => ("\x1b[2;39m", "\x1b[1;39m", "·"),
                LogLevel.Info => ("\x1b[0;36m", "\x1b[1;96m", "ℹ"),
                LogLevel.Warn => ("\x1b[33m", "\x1b[1;93m", "⚠"),
                _ => ("\x1b[31m", "\x1b[1;91m", "✖"),
            };
            stream.WriteLine($"{symbolColor}{symbol}{Reset} {text}{message}{Reset}");
        } else {
            stream.WriteLine($"[{level.ToString().ToUpperInvariant()}] {message}");
        }
    }
}
