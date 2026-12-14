# dotnet-vltx

[![ci](https://github.com/Deividy/dotnet-vltx/actions/workflows/ci.yml/badge.svg)](https://github.com/Deividy/dotnet-vltx/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/DotnetVltx.svg)](https://www.nuget.org/packages/DotnetVltx)
[![license](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

[vltx](https://github.com/brpvieira/vltx) for .NET. Your secrets, encrypted with
RSA, in a file you can commit; the library to read them in your app, and the
`vltx` CLI to manage them.

Same file format, same API, same commands as the original; a vault written by
one is read by the other.

---

## Why?

We all know the drill; the app needs a database password, an API key, a
cookie salt... and they end up in a `.env` that someone sends over chat, in a
CI variable nobody remembers who set, or (we have all seen it) in the repo, in
clear.

[vltx](https://github.com/brpvieira/vltx), by
[Bernardo Vieira](https://github.com/brpvieira), solves it in the simplest way
I know: an RSA key pair. The **public key** lives in the vault file with the
encrypted secrets, so anyone on the team can add a secret. The **private key**
stays on the machines that run the app, and only it reads them.

```
┌─────────────────────────────────┐     ┌──────────────────┐
│  .vltx  (commit to git)         │     │  .vltx.rsa       │
│                                 │     │  (keep private)  │
│  publicKey: "MIICCgKCAgEA..."   │     │                  │
│  secrets:                       │  ←  │  4096-bit RSA    │
│    DB_URL:  "a8Kx2..."          │     │  private key     │
│    API_KEY: "mN7pQ..."          │     │                  │
└─────────────────────────────────┘     └──────────────────┘
        safe to distribute                  decrypt only
```

The secrets are versioned with the code that uses them, they are reviewed in a
pull request like everything else, and a deploy needs one key file; that's it.

The original is a Node.js module. We had a .NET app that had to read the same
vault as our Node apps, so I ported it; and then the rest of it, so a .NET
project needs nothing else.

**No magic, no service to run, no dependency to trust with your secrets.**
It's `System.Security.Cryptography` and a JSON file.

## Install

The library:

```bash
dotnet add package DotnetVltx
```

The CLI, as a dotnet tool:

```bash
dotnet tool install -g dotnet-vltx
```

or as a standalone binary (one file, no .NET needed), for Linux and macOS:

```bash
curl -fsSL https://raw.githubusercontent.com/Deividy/dotnet-vltx/main/install.sh | sh
```

Windows, or by hand: grab yours from the
[releases](https://github.com/Deividy/dotnet-vltx/releases/latest).

Already using the Node one? Keep it, `npx @brpvieira/vltx` and this `vltx`
work on the same files.

## Managing secrets

### Create a vault

```bash
vltx init
```

Creates `.vltx` (the vault) and `.vltx.rsa` (your private key, 4096-bit RSA) in
the current directory. **The key never goes to git**:

```bash
echo ".vltx.rsa" >> .gitignore
```

Other paths, and a passphrase on the key (asked at a prompt, or piped; never
an argument, so it stays out of your shell history):

```bash
vltx init --vault-file secrets/prod.vault --key-file ~/.keys/prod.rsa
vltx init --passphrase
pbpaste | vltx init --passphrase
```

### Add, replace, delete

Only the vault file is needed, the public key is in it:

```bash
vltx add DB_URL "postgres://user:pass@host/db"
vltx add API_KEY "sk-live-abc123"

vltx replace API_KEY "sk-live-newkey456"    # add refuses to overwrite
vltx delete API_KEY
```

Values up to 430 bytes are encrypted with RSA-OAEP-SHA256; larger ones with
AES-256-GCM and an RSA wrapped key. No size limit.

### List

```bash
vltx list
```

```
.vltx  (2 secrets)
KEY      TYPE    CREATED              MODIFIED
───────────────────────────────────────────────────────
API_KEY  Secret  2026-06-14 10:30:00  2026-06-14 10:30:00
DB_URL   Secret  2026-06-14 10:31:00  2026-06-14 10:31:00
```

Nothing is decrypted by `list`. Dates are UTC.

### Read

This one needs the private key:

```bash
vltx get DB_URL
vltx get DB_URL --key-file ~/.keys/prod.rsa --passphrase
```

### All commands

```
vltx init                   Create a new vault, generating a key pair if needed
vltx add <key> <value>      Encrypt and add a new secret (fails if key exists)
vltx delete <key>           Remove a secret from the vault
vltx replace <key> <value>  Encrypt and insert or overwrite a secret
vltx get <key>              Decrypt and print a secret value
vltx list                   List all secret keys in the vault

  -f, --vault-file  Path to the vault JSON file [$VLTX_FILE]
  -k, --key-file    Private key path (created if absent by init) [$VLTX_KEY_FILE]
  -p, --passphrase  Read passphrase from stdin (piped) or an interactive prompt
  -v, --verbose     debug = 3, info = 2, warn = 1 (default), silent = 0
```

### Environment variables

| Variable          | Purpose                        | Default     |
|-------------------|--------------------------------|-------------|
| `VLTX_FILE`       | Path to the vault file         | `.vltx`     |
| `VLTX_KEY_FILE`   | Path to the private key file   | `.vltx.rsa` |
| `VLTX_PASSPHRASE` | Passphrase for the private key | (none)      |

The CLI also reads them from a `.env` in the current directory. In your app,
`DotEnv.Config()` does the same.

## Using secrets in your app

### In your settings

Put a reference wherever the secret goes, alone or inside a value:

```json
{
    "Smtp": { "Password": "{vltx:smtp.password}" },
    "ConnectionStrings": {
        "db": "Server=db01;User Id=app;Password={vltx:prod.db.password}"
    }
}
```

and resolve them at startup, after every other source:

```csharp
using DotnetVltx;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddVltx();
```

`appsettings.json` goes to git with no secret in it, and the rest of the app
reads its settings as always. With no reference, the vault is not even opened
(a dev machine needs no key). A reference that cannot be resolved throws; an
app must not start with a missing secret.

The vault is the one of the environment (the table above). Or tell it:

```csharp
builder.Configuration.AddVltx(new VltxConfig {
    Filename = Path.Combine(AppContext.BaseDirectory, ".vltx"),
    PrivateKeyFilename = "/var/keys/prod.rsa",
});
```

### In your code

Call `Setup` once and keep the function it gives you:

```csharp
using DotnetVltx;

var secret = Vltx.Setup().TagFunction;   // .vltx and .vltx.rsa, or the environment

var db = new Database(secret("DB_URL"));
var client = new ApiClient(secret("API_KEY"));
```

It returns the secret, or an empty string for an unknown key. `Setup` keeps
the vault for the life of the process: calling it again returns the same one
(`Vltx.Remove(alias)` and `Vltx.ClearAll()` forget them, for your tests).

Or open a vault yourself:

```csharp
using var vault = Vltx.OpenForReading(new VltxConfig {
    Filename = "secrets/prod.vault",
    PrivateKeyFilename = "/run/secrets/vault.rsa",
    Passphrase = Environment.GetEnvironmentVariable("VLTX_PASSPHRASE"),   // optional
});

string? dbUrl = vault.DecryptString("DB_URL");   // null when there is no such key
byte[]? raw = vault.Decrypt("DB_URL");
```

and write to it, no private key needed:

```csharp
using var vault = Vltx.OpenForWriting(new VltxConfig { Filename = "secrets/prod.vault" });

vault.Set("DB_URL", "postgres://user:pass@host/db");   // throws if it exists
vault.Replace("API_KEY", "sk-live-newkey456");
vault.Delete("OLD_KEY");
vault.Write();
```

A vault is a map of key to *encrypted* entry: `Keys()`, `Has()`, `Get()`,
`Size`, `foreach`... never give you a value. Only `Decrypt` does.

## Same as the original

The names are the ones of [vltx](https://github.com/brpvieira/vltx), in .NET
casing; if you know one, you know the other.

| vltx (Node)                         | dotnet-vltx                              |
|-------------------------------------|------------------------------------------|
| `setup()`, `remove()`, `clearAll()` | `Vltx.Setup()`, `Vltx.Remove()`, `Vltx.ClearAll()` |
| ``secret`DB_URL` `` (`tagFunction`) | `secret("DB_URL")` (`TagFunction`)       |
| `Vltx.init()`                       | `Vltx.Init()`                            |
| `Vltx.open()`                       | `Vltx.Open()`                            |
| `Vltx.openForReading()`             | `Vltx.OpenForReading()`                  |
| `Vltx.openForWriting()`             | `Vltx.OpenForWriting()`                  |
| `decrypt(key)?.toString('utf8')`    | `DecryptString(key)` (`Decrypt` gives the bytes) |
| `set`, `replace`, `delete`, `get`, `has`, `keys`, `values`, `entries`, `forEach`, `clear`, `size` | `Set`, `Replace`, `Delete`, `Get`, `Has`, `Keys`, `Values`, `Entries`, `ForEach`, `Clear`, `Size` |
| `read`, `tryRead`, `write`, `load`, `toJSON` | `Read`, `TryRead`, `Write`, `Load`, `ToJson` |
| `lock`, `unlock`, `canEncrypt`, `canDecrypt`, `keyPairMatches` | `Lock`, `Unlock`, `CanEncrypt`, `CanDecrypt`, `KeyPairMatches` |
| `MAX_SECRET_BYTES`                  | `Vltx.MaxSecretBytes`                    |
| `VltxConfig`, the `Logger`          | `VltxConfig`, `Logger`                   |
| `SecretEntry`, `LargeEntry`         | `SecretEntry`, `LargeEntry`              |
| `dotenv.config()`                   | `DotEnv.Config()`                        |

What .NET has that the original does not: `{vltx:key}` references
(`AddVltx`, `vault.Resolve(value)`), because that is how a .NET app reads its
settings.

What is different, on purpose: opening a vault that is not there, or with a
key that is not its key, throws a typed exception (`FileNotFoundException`,
`CryptographicException`) and the vault is `IDisposable` (it holds the keys).

### The file format

For the curious, and for whoever ports it next. The vault is JSON:

```json
{
    "publicKey": "<PKCS#1 DER, base64>",
    "secrets": {
        "DB_URL": "<entry, base64>"
    }
}
```

An entry is 1 byte of prefix, `createdOn` and `modifiedOn` (int64 big-endian,
milliseconds since epoch), then the payload:

| Prefix | Type   | Payload |
|--------|--------|---------|
| `$`    | Secret | RSA-OAEP-SHA256 of (16 random salt bytes + value) |
| `@`    | Large  | the AES-256 key as a `$` payload (512 bytes), IV (12), auth tag (16), AES-256-GCM cipher |

The private key is PKCS#8 PEM; with a passphrase, encrypted with AES-256-CBC.

The tests read vaults written by the Node CLI, and CI runs both CLIs against
each other on every push
([`scripts/interop.sh`](scripts/interop.sh)): each one reads what the other
writes, and they write the same bytes.

## Development

```bash
scripts/test.sh                 # build + tests
scripts/interop.sh              # this CLI and the Node one read each other (needs node)
scripts/publish-binaries.sh     # the standalone binaries of every platform, in dist/bin
scripts/pack.sh                 # the NuGet packages, in dist/nuget
scripts/release.sh patch        # test, bump, tag, push; CI does the rest (or minor, major, 1.2.3)
```

A release is a tag: `scripts/release.sh` bumps the version, moves the notes of
[CHANGELOG.md](CHANGELOG.md) under it, commits, tags and pushes. The
[release workflow](.github/workflows/release.yml) then builds the binaries,
creates the GitHub release and publishes `DotnetVltx` and `dotnet-vltx` to
NuGet (trusted publishing; no API key stored anywhere).

.NET 8 and 10. No dependency but `Microsoft.Extensions.Configuration`.

## Credits

[vltx](https://github.com/brpvieira/vltx) is the work of
[Bernardo Vieira](https://github.com/brpvieira): the idea, the format, the API
and the CLI are his (ISC license). This is the port; if it's useful to you, go
give the original a star.

## License

MIT; do whatever you want with it.

---

*May the speedy force be with you.* ✌️

[youtube.com/ligeiro](https://youtube.com/ligeiro)
