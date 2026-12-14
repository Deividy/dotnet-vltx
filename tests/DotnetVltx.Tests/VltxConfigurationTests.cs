using Microsoft.Extensions.Configuration;

namespace DotnetVltx.Tests;

[TestFixture]
public class VltxConfigurationTests {
    private static ConfigurationManager Settings(params (string Key, string? Value)[] settings) {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(settings.ToDictionary(setting => setting.Key, setting => setting.Value));
        return configuration;
    }

    [Test]
    public void References_are_replaced_in_any_setting() {
        var configuration = Settings(
            ("Smtp:Password", "{vltx:mailer.apiKey}"),
            ("ConnectionStrings:db", "Server=db;User Id=app;Password={vltx:prod.dbPassword};Database={vltx:prod.dbPassword}"),
            ("App:PublicHostName", "https://example"));

        configuration.AddVltx(Fixtures.Plain);

        Assert.That(configuration["Smtp:Password"], Is.EqualTo("smtp-secret ção"));
        Assert.That(configuration.GetConnectionString("db"),
            Is.EqualTo("Server=db;User Id=app;Password=p@ss;word;Database=p@ss;word"));
        Assert.That(configuration["App:PublicHostName"], Is.EqualTo("https://example"));
    }

    [Test]
    public void No_reference_does_not_open_the_vault() {
        var configuration = Settings(("Smtp:Password", "plain"));
        var nowhere = new VltxConfig { Filename = "/nonexistent/.vltx", PrivateKeyFilename = "/nonexistent/key" };

        Assert.DoesNotThrow(() => configuration.AddVltx(nowhere));
        Assert.That(configuration["Smtp:Password"], Is.EqualTo("plain"));
    }

    [Test]
    public void Unknown_key_stops_the_start() {
        var configuration = Settings(("Smtp:Password", "{vltx:nope}"));

        var ex = Assert.Throws<InvalidOperationException>(() => configuration.AddVltx(Fixtures.Plain));

        Assert.That(ex!.Message, Does.Contain("Smtp:Password").And.Contain("nope"));
    }

    [Test]
    public void A_missing_vault_or_key_stops_the_start() {
        var configuration = Settings(("Smtp:Password", "{vltx:mailer.apiKey}"));

        Assert.Throws<FileNotFoundException>(
            () => configuration.AddVltx(Fixtures.Plain with { Filename = Fixtures.Path("nope.vltx") }));
        Assert.Throws<FileNotFoundException>(
            () => configuration.AddVltx(Fixtures.Plain with { PrivateKeyFilename = Fixtures.Path("nope.rsa") }));
    }
}
