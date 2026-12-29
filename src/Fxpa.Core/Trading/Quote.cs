using System;

namespace Fxpa.Core.Trading;

/// <summary>
/// The two prices of a symbol at a moment of its history: what a seller
/// is paid and what a buyer pays.
/// </summary>
public readonly record struct Quote(DateTime Time, double Bid, double Ask);
