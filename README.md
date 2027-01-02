# FXPA — fx-trading-aval

*The cross-platform FXPA. A rewrite of [fx-trading-dotnet](https://github.com/harryho/fx-trading-dotnet)
(WinForms on .NET 10, Windows-only) onto **Avalonia 12 with a SkiaSharp-rendered chart control on .NET 10**.*

![The FXPA workspace: the watchlist and indicator properties on the left, the price chart with three indicator panes, and the orders table below](shots/shot-trade-fast-01.png)

## Status

Active development. The charting surface, the indicator catalogue, drawing
objects, the session workspace and simulated order execution are implemented and
covered by a 1515-test suite; the Windows sibling remains the shipped product
while this rewrite catches up.

## What it does

- **Charting** — candlesticks over multiple panes, zoom, pan, a crosshair that
  reads price and time on the axes, and drawing objects: segments, trend lines,
  horizontal and vertical lines, Fibonacci retracements and text.
- **Data box** — with the crosshair on, a box in the corner of the pane reads
  the bar under the pointer: its time, the price at the pointer, its four
  prices and every indicator's values. *View ▸ Data box* turns it on.
- **Chart tabs** — charts open in tabs under the chart, one a symbol, from the
  watchlist and *File ▸ New chart*; a click, Ctrl+Tab and Ctrl+Shift+Tab show
  one, and Ctrl+F4, a tab's mark and *File ▸ Close chart* close one — but never
  the last.
- **Indicators** — the full TA-Lib catalogue (96 indicators) plus FXPA's own ATR,
  EMA, MACD, MFI and STO, each in its own pane with a colour key.
- **Workspace** — a watchlist, an order ticket, open orders and closed orders
  under the *Orders* and *Statistics* tabs, and a run log.
- **Replay** — the bundled history plays back tick by tick, and the view follows
  the newest bar.
- **Simulated execution** — open, decrease and close at the replay's price, with
  stops and targets met tick by tick, and a result in money, pips and points.
  There is no live broker, no server and no telemetry.
- **Files** — *File ▸ Open CSV* charts a file's bars for the symbol and period
  the trader names, and *File ▸ Export CSV* writes back the bars the chart
  shows.
- **Coming back to it** — the workspace returns as it was left: each tab's chart
  with its period, file, indicators, colours, pane heights and drawings, from a
  settings file written as the choices change.
- **Appearance** — eleven schemes on the *View ▸ Scheme* menu, remembered
  between sessions, with a custom colour picker and a per-indicator colour key
  that reads on every scheme.

![The light scheme: the same chart in the light natural theme, with a Fibonacci retracement and a rising trend line drawn on it](shots/shot-light-natual-01.png)

## Lineage

FXPA began as a 2008 WinForms prototype (`fx-trading-platform-prototype`), was
revived in place on .NET 10 as `fx-trading-dotnet` (published, Windows-first),
and this repository carries the same product to Windows, macOS and Linux.

| Family member | Stack | Role |
|---|---|---|
| `fx-trading-platform-prototype` | WinForms / .NET FX 3.5 (2008) | archived origin |
| `fx-trading-dotnet` | WinForms / .NET 10 | **shipped product** (Windows) |
| `fx-trading-aval` | Avalonia 12 + SkiaSharp / .NET 10 | this repo — cross-platform rewrite |
| `fx-trading-tauri2` | Rust + Tauri 2 | sibling rewrite (paused) |

## Build and run

Requires the .NET 10 SDK.

```bash
dotnet build Fxpa.sln -c Release
dotnet test  tests/fxpa.tests/fxpa.tests.csproj -c Release
dotnet run   --project src/Fxpa.App -c Release -- --interactive
```

Without `--interactive` the app runs its headless self-check and reports the
result on the console.

The chart reads bundled historical data (`.cdl`) from
`src/Fxpa.App/fxd/GBPUSD/MIN1/local/`.

### Scripts

`tools/` carries the scripts that run and build the product:

| Script | What it does |
|---|---|
| `tools/run-app.sh` | builds if needed and opens the trader's window — macOS on Avalonia's native backend, Linux and WSL through X11 |
| `tools/run-app.ps1` | the same on Windows |
| `tools/run-gates.sh` | the build, the suite, the core-purity and headless-smoke gates, the Avalonia smoke, and a clean build |
| `tools/run-avalonia-smoke.sh` | the Avalonia smoke alone — the windowed backend where a display is present, the headless one otherwise |
| `tools/env.sh` | the environment they share: the NuGet caches, the temp folder and the heavy-run slot |

```bash
bash tools/run-gates.sh   # build and test
bash tools/run-app.sh     # run the app
```

## Layout

| Path | What it holds |
|---|---|
| `src/Fxpa.Core` | charting, indicators, the session and the order engine — no UI dependency |
| `src/Fxpa.Render` | the SkiaSharp chart renderer, usable headless |
| `src/Fxpa.App` | the Avalonia shell: window, tool row, side column, watchlist |
| `tests/fxpa.tests` | the xunit suite, including the golden-image checks |
| `tests/golden` | golden fixtures and the images they pin |
| `tools` | the scripts that run and build the product |
| `shots` | the screenshots this README shows |

## License

MIT + No Claude License (MITNC-1.0) — Copyright (c) 2005-2026 Harry Ho. The
bundled third-party components (TA-Lib) keep their own licences; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
