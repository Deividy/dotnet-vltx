# Changelog

## Unreleased

- ISC license, as the original (1.0.0 was MIT).

## 1.0.0 (2026-12-14)

The first release: [vltx](https://github.com/brpvieira/vltx) 2.0 in .NET.

- **`DotnetVltx`**, the library: `Vltx.Init`, `Open`, `OpenForReading`, `OpenForWriting`, `Setup`,
  `Set`, `Replace`, `Delete`, `Decrypt`... the names of the original.
- **`vltx`**, the CLI: `init`, `add`, `replace`, `get`, `list`, `delete`, with the options of the
  original. As a dotnet tool (`dotnet-vltx`) and as standalone binaries for Linux, macOS and Windows.
- **Same file format**: each one reads what the other writes, byte for byte (CI checks it against
  `@brpvieira/vltx` on every push).
- **`{vltx:key}` in your settings**: `builder.Configuration.AddVltx()` (.NET only).
