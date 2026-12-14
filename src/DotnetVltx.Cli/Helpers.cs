using System.Globalization;

namespace DotnetVltx.Cli;

// Port of src/bin/helpers.ts of https://github.com/brpvieira/vltx

internal static class Helpers {
    private const int DateLength = 19; // 'YYYY-MM-DD HH:MM:SS'

    /// <summary>The keys of a vault with their type and dates (UTC). No value is decrypted.</summary>
    public static void ListKeys(Vltx v) {
        var entries = v.Entries().OrderBy(entry => entry.Key, KeyComparer.Instance).ToList();
        var n = entries.Count;

        Log.Normal($"{v.Filename}  ({n} {(n == 1 ? "secret" : "secrets")})");
        if (n == 0) {
            Log.Normal("  (empty)");
            return;
        }

        const string hKey = "KEY", hType = "TYPE", hCreated = "CREATED", hModified = "MODIFIED";

        var wKey = Math.Max(hKey.Length, entries.Max(entry => entry.Key.Length));
        var wType = Math.Max(hType.Length, entries.Max(entry => entry.Value.Type.ToString().Length));
        var wCreated = Math.Max(hCreated.Length, DateLength);

        string Row(string key, string type, string created, string modified) =>
            $"{key.PadRight(wKey)}  {type.PadRight(wType)}  {created.PadRight(wCreated)}  {modified}";

        Log.Normal(Row(hKey, hType, hCreated, hModified));
        Log.Normal(new string('─', wKey + 2 + wType + 2 + wCreated + 2 + Math.Max(hModified.Length, DateLength)));

        foreach (var (key, entry) in entries) {
            Log.Normal(Row(key, entry.Type.ToString(), FormatDate(entry.CreatedOn), FormatDate(entry.ModifiedOn)));
        }
    }

    private static string FormatDate(DateTimeOffset date) =>
        date.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}
