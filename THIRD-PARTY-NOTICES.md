# Third-party notices

FXPA itself is licensed under the MIT + No Claude License (MITNC-1.0) (see
[LICENSE](LICENSE)). The following third-party components are redistributed
with, or used by, this project.

---

## Bundled binary

### TA-Lib-Core.dll (`src/lib/TA-Lib-Core.dll`)

The .NET port of the TA-Lib technical-analysis library
(`TicTacTec.TA.Library`), used to compute the indicator catalogue (RSI,
Bollinger Bands, ADX, MACD, ATR, …).

- Upstream: <https://ta-lib.org/>
- Copyright (c) TicTacTec 2006
- The original TA-Lib C library is distributed under a BSD-style license; the
  .NET port ships under its own permissive terms.
- Redistributed unmodified from the original FXPA prototype.

> If you replace this assembly with a NuGet package, drop the bundled DLL and
> update the reference in `src/Fxpa.Core/Fxpa.Core.csproj`.

---

## NuGet dependencies

| Package | Version | License |
|---|---|---|
| [Avalonia](https://www.nuget.org/packages/Avalonia) | 12.2.1 | MIT |
| [Avalonia.Desktop](https://www.nuget.org/packages/Avalonia.Desktop) | 12.2.1 | MIT |
| [Avalonia.Headless](https://www.nuget.org/packages/Avalonia.Headless) | 12.2.1 | MIT |
| [Avalonia.Themes.Simple](https://www.nuget.org/packages/Avalonia.Themes.Simple) | 12.2.1 | MIT |
| [SkiaSharp](https://www.nuget.org/packages/SkiaSharp) | 3.119.4 | MIT |
| [SkiaSharp.NativeAssets.Linux](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux) | 3.119.4 | MIT |

Test-only dependencies:

| Package | Version | License |
|---|---|---|
| [Microsoft.NET.Test.Sdk](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk) | 17.14.1 | MIT |
| [xunit](https://www.nuget.org/packages/xunit) | 2.9.3 | Apache-2.0 |
| [xunit.runner.visualstudio](https://www.nuget.org/packages/xunit.runner.visualstudio) | 3.1.4 | Apache-2.0 |
| [coverlet.collector](https://www.nuget.org/packages/coverlet.collector) | 6.0.4 | MIT |

Resolved at restore time; see `obj/project.assets.json` for the full
transitive graph.

---

## Platform

The application targets **.NET 10** and renders through **Skia**.

- .NET runtime and libraries — MIT (Microsoft)
- Avalonia — MIT (The Avalonia Project)
- SkiaSharp — MIT (Microsoft)
- Skia — BSD-3-Clause (Google)

---

## Market data

`src/Fxpa.App/fxd/` contains historical GBPUSD minute bars (2010) bundled with
the original prototype and used by the offline simulation data provider. The
data is provided for demonstration and testing purposes.
