namespace DotnetVltx.Tests;

[TestFixture]
public class KeyComparerTests {
    // Sorted by Node 23: keys.sort((a, b) => a.localeCompare(b)), as vltx does to write a vault.
    private static readonly string[] s_sortedByNode = [
        "_x", "-x", ".x", "10", "1a", "9", "a", "A", "a b", "a_b", "a-b", "a:b", "a.1", "a.b", "a@b", "a/b",
        "a+b", "a$b", "a1", "a10", "a9", "ab", "aB", "Ab", "API_KEY", "b", "B", "db_url", "DB_URL",
        "dev.dbPassword.aspnet", "prod.dbPassword.aspnet", "smtp.dlWebmaster.password", "x_y", "x.y.z",
        "xnSignedCookie.salt", "xy", "z", "Z",
    ];

    [Test]
    public void Keys_are_sorted_as_localeCompare_sorts_them() {
        var shuffled = s_sortedByNode.OrderBy(key => key, StringComparer.Ordinal).Reverse().ToArray();

        Assert.That(shuffled.OrderBy(key => key, KeyComparer.Instance), Is.EqualTo(s_sortedByNode));
    }

    [Test]
    public void The_order_is_total() {
        Assert.That(KeyComparer.Instance.Compare("a", "a"), Is.Zero);
        Assert.That(KeyComparer.Instance.Compare(null, "a"), Is.Negative);
        Assert.That(KeyComparer.Instance.Compare("a", null), Is.Positive);
        Assert.That(KeyComparer.Instance.Compare("é", "z"), Is.Positive, "not ASCII: after, by code");
        Assert.That(KeyComparer.Instance.Compare("aB", "Ab"), Is.EqualTo(-KeyComparer.Instance.Compare("Ab", "aB")));
    }
}
