namespace DotnetVltx;

/// <summary>
/// The order of the keys in a vault file. vltx sorts them with <c>localeCompare</c>; this gives the same
/// order for ASCII keys on every machine (no ICU needed): punctuation, digits, then letters, ignoring case
/// (<c>a</c> before <c>A</c> when that is the only difference). So a vault written here and one written by
/// the vltx CLI have their lines in the same place, and a diff shows only the secret that changed.
/// </summary>
internal sealed class KeyComparer : IComparer<string> {
    public static readonly KeyComparer Instance = new();

    // The punctuation of ASCII as ICU (and so localeCompare) orders it.
    private const string Punctuation = " _-,;:!?.'\"()[]{}@*/\\&#%`^+<=>|~$";

    public int Compare(string? x, string? y) {
        if (ReferenceEquals(x, y)) {
            return 0;
        }

        if (x is null) {
            return -1;
        }

        if (y is null) {
            return 1;
        }

        var length = Math.Min(x.Length, y.Length);
        for (var i = 0; i < length; i++) {
            var order = Rank(x[i]).CompareTo(Rank(y[i]));
            if (order != 0) {
                return order;
            }
        }

        if (x.Length != y.Length) {
            return x.Length.CompareTo(y.Length);
        }

        // Only the case differs: lower case first, at the first difference.
        for (var i = 0; i < length; i++) {
            if (x[i] != y[i]) {
                return char.IsAsciiLetterLower(x[i]) ? -1 : 1;
            }
        }

        return 0;
    }

    private static int Rank(char c) {
        if (char.IsAsciiLetter(c)) {
            return 200 + char.ToLowerInvariant(c);
        }

        if (char.IsAsciiDigit(c)) {
            return 100 + c;
        }

        var punctuation = Punctuation.IndexOf(c);
        return punctuation >= 0 ? punctuation : 1000 + c;
    }
}
