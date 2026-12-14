# Changelog

## Unreleased

## 2.0.0 (2026-12-14)

Same version as the vltx it reads and writes.

- The package is `Vltx` now (`dotnet add package Vltx`); `DotnetVltx` stays at 1.0.0. The code does
  not change: `using DotnetVltx;`.
- ISC license.
- `Write` never leaves half a vault (written aside, then moved over it), and refuses a vault with no
  public key.
- `Init` on a vault that exists refuses a key that is not its key, instead of saying it is fine.
- `Setup` from several threads gives one vault.
- Keys are written exactly as `JSON.stringify` writes them, whatever is in them.
- CLI: after `--` everything is a key or a value, `--help` included.

## 1.0.0 (2026-12-14)

The first release: [vltx](https://github.com/brpvieira/vltx) 2.0 in .NET.

- **`DotnetVltx`**, the library: `Vltx.Init`, `Open`, `OpenForReading`, `OpenForWriting`, `Setup`,
  `Set`, `Replace`, `Delete`, `Decrypt`... the names of the original.
- **`vltx`**, the CLI: `init`, `add`, `replace`, `get`, `list`, `delete`, with the options of the
  original. As a dotnet tool (`dotnet-vltx`) and as standalone binaries for Linux, macOS and Windows.
- **Same file format**: each one reads what the other writes, byte for byte (CI checks it against
  `@brpvieira/vltx` on every push).
- **`{vltx:key}` in your settings**: `builder.Configuration.AddVltx()` (.NET only).
