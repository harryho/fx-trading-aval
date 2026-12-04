# FXPA — fx-trading-avalonia

*The cross-platform FXPA. A rewrite of [fx-trading-dotnet](https://github.com/harryho/fx-trading-dotnet)
(WinForms on .NET 10, Windows-only) onto **Avalonia 12 with a SkiaSharp-rendered chart control on .NET 10**.*

> **Status: pre-M0 scaffold.** Repository scaffold and source analysis are in
> place; implementation has not started. Current state and next action live in
> the maintainer's local working notes (on disk, not in git).

## Lineage

FXPA began as a 2008 WinForms prototype (`fx-trading-platform-prototype`), was
revived in place on .NET 10 as `fx-trading-dotnet` (published, Windows-first),
and this repository carries the same product to Windows, macOS and Linux. The
Windows sibling remains the shipped product while this rewrite catches up.

| Family member | Stack | Role |
|---|---|---|
| `fx-trading-platform-prototype` | WinForms / .NET FX 3.5 (2008) | archived origin |
| `fx-trading-dotnet` | WinForms / .NET 10 | **shipped product** (Windows) |
| `fx-trading-avalonia` | Avalonia 12 + SkiaSharp / .NET 10 | this repo — cross-platform rewrite |
| `fx-trading-rust` | Rust + Tauri 2 + React | sibling rewrite (paused) |

## Scope

The source contract is fx-trading-dotnet's live behaviour: offline bundled
historical data (`.cdl`), the full TA-Lib indicator catalogue, candlestick
charting with panes / zoom / pan / drawing objects, a session workspace with
orders and statistics panels, and simulated order execution only. No live
broker, no server, no telemetry. Scope is governed by the source contract: capabilities are `port / NEW / drop /
defer`, never invented.

## License

MIT — Copyright (c) 2005-2026 Harry Ho. Third-party components carried over from
the source (TA-Lib, SharpZipLib) keep their own licences; see the source repo's
[THIRD-PARTY-NOTICES.md](https://github.com/harryho/fx-trading-dotnet/blob/main/THIRD-PARTY-NOTICES.md).
