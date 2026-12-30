using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

using Core = TicTacTec.TA.Library.Core;

namespace fxpa.tests;

/// <summary>
/// What an indicator's settings are called. The catalogue names each by
/// the name the library's own signature gives it, which this class reads
/// from the library to check the table against; the property surface
/// says each in a trader's words.
/// </summary>
public class SettingNameTests
{
    private static WorkspaceEditor Editor()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        editor.Bind(Symbol.GBPUSD).LoadBars(DrawingFixture.MinuteBars(120));
        return editor;
    }

    /// <summary>The labels of the settings of an indicator just added, without its colours.</summary>
    private static string[] Settings(WorkspaceEditor editor, string name)
    {
        editor.Add(IndicatorPicker.Create(name));
        return Enumerable.Range(0, editor.Properties.Count)
            .Where(index => editor.Properties[index].Kind != IndicatorPropertyKind.Colour)
            .Select(editor.PropertyLabel)
            .ToArray();
    }

    /// <summary>The settings of the library's function, as its signature declares them.</summary>
    private static ParameterInfo[] Declared(string function)
    {
        MethodInfo method = typeof(Core).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(candidate => candidate.Name == function
                                 && candidate.GetParameters().Any(p => p.Name!.StartsWith("in", StringComparison.Ordinal)
                                                                       && p.ParameterType == typeof(double[])));
        return method.GetParameters()
            .Where(parameter => parameter.Name!.StartsWith("optIn", StringComparison.Ordinal))
            .ToArray();
    }

    [Fact]
    public void Every_setting_of_the_catalogue_carries_the_name_the_library_gives_it()
    {
        int named = 0;
        foreach (CatalogEntry entry in IndicatorCatalog.Entries)
        {
            ParameterInfo[] declared = Declared(entry.Function);
            string[] names = CatalogSignatures.ParametersFor(entry.Function);

            Assert.Equal(declared.Select(parameter => parameter.Name), names);
            Assert.Equal(entry.Parameters.Length, names.Length);
            for (int i = 0; i < declared.Length; i++)
            {
                Assert.True(
                    declared[i].ParameterType == entry.Parameters[i].GetType(),
                    $"{entry.Function}'s {names[i]} is a {declared[i].ParameterType.Name}, and the catalogue holds a {entry.Parameters[i].GetType().Name}");
            }

            // The property surface's rows carry the same names, in order.
            var indicator = new CatalogueIndicator(entry);
            Assert.Equal(names, IndicatorProperties.ForEntry(indicator).Select(property => property.Label));
            named += names.Length;
        }

        Assert.Equal(96, IndicatorCatalog.Entries.Count);
        Assert.Equal(102, named);

        // The answer is a copy: a caller cannot rename a setting.
        CatalogSignatures.ParametersFor("Rsi")[0] = "changed";
        Assert.Equal(new[] { "optInTimePeriod" }, CatalogSignatures.ParametersFor("Rsi"));
        Assert.Empty(CatalogSignatures.ParametersFor("Obv"));
    }

    [Theory]
    [InlineData("optInTimePeriod", "Period")]
    [InlineData("optInTimePeriod1", "First period")]
    [InlineData("optInTimePeriod2", "Second period")]
    [InlineData("optInTimePeriod3", "Third period")]
    [InlineData("optInFastPeriod", "Fast period")]
    [InlineData("optInSlowPeriod", "Slow period")]
    [InlineData("optInSignalPeriod", "Signal period")]
    [InlineData("optInMAType", "MA type")]
    [InlineData("optInFastMAType", "Fast MA type")]
    [InlineData("optInSlowMAType", "Slow MA type")]
    [InlineData("optInSignalMAType", "Signal MA type")]
    [InlineData("optInNbDev", "Deviations")]
    [InlineData("optInNbDevUp", "Deviations up")]
    [InlineData("optInNbDevDn", "Deviations down")]
    [InlineData("optInVFactor", "Volume factor")]
    [InlineData("optInFastLimit", "Fast limit")]
    [InlineData("optInSlowLimit", "Slow limit")]
    [InlineData("optInAcceleration", "Acceleration")]
    [InlineData("optInMaximum", "Maximum")]
    [InlineData("optInStartValue", "Start value")]
    [InlineData("optInOffsetOnReverse", "Offset on reverse")]
    [InlineData("optInAccelerationInitLong", "Long start acceleration")]
    [InlineData("optInAccelerationLong", "Long acceleration")]
    [InlineData("optInAccelerationMaxLong", "Long maximum acceleration")]
    [InlineData("optInAccelerationInitShort", "Short start acceleration")]
    [InlineData("optInAccelerationShort", "Short acceleration")]
    [InlineData("optInAccelerationMaxShort", "Short maximum acceleration")]
    [InlineData("optInFastK_Period", "Fast %K period")]
    [InlineData("optInFastD_Period", "Fast %D period")]
    [InlineData("optInFastD_MAType", "Fast %D MA type")]
    [InlineData("optInSlowK_Period", "Slow %K period")]
    [InlineData("optInSlowK_MAType", "Slow %K MA type")]
    [InlineData("optInSlowD_Period", "Slow %D period")]
    [InlineData("optInSlowD_MAType", "Slow %D MA type")]
    [InlineData("TimePeriod", "Period")]
    [InlineData("FastPeriod", "Fast period")]
    [InlineData("Signal", "Signal period")]
    [InlineData("FastKPeriod", "Fast %K period")]
    [InlineData("SlowKPeriod", "Slow %K period")]
    [InlineData("SlowDPeriod", "Slow %D period")]
    public void A_setting_is_said_in_a_traders_words(string name, string words)
    {
        Assert.Equal(words, ReadoutText.Setting(name));
    }

    [Fact]
    public void Every_name_the_library_gives_a_setting_has_its_wording_checked_here()
    {
        MethodInfo theory = typeof(SettingNameTests).GetMethod(nameof(A_setting_is_said_in_a_traders_words))!;
        string[] checkedHere = theory.GetCustomAttributes<InlineDataAttribute>()
            .Select(row => (string)row.GetData(theory).Single()[0])
            .ToArray();

        string[] inTheCatalogue = IndicatorCatalog.Entries
            .SelectMany(entry => CatalogSignatures.ParametersFor(entry.Function))
            .Distinct()
            .ToArray();

        Assert.Equal(34, inTheCatalogue.Length);
        Assert.All(inTheCatalogue, name => Assert.Contains(name, checkedHere));
    }

    [Theory]
    [InlineData("Rsi", "Period")]
    [InlineData("Macd", "Fast period|Slow period|Signal period")]
    [InlineData("MacdExt", "Fast period|Fast MA type|Slow period|Slow MA type|Signal period|Signal MA type")]
    [InlineData("MacdFix", "Signal period")]
    [InlineData("Bbands", "Period|Deviations up|Deviations down|MA type")]
    [InlineData("Stoch", "Fast %K period|Slow %K period|Slow %K MA type|Slow %D period|Slow %D MA type")]
    [InlineData("StochF", "Fast %K period|Fast %D period|Fast %D MA type")]
    [InlineData("StochRsi", "Period|Fast %K period|Fast %D period|Fast %D MA type")]
    [InlineData("Sar", "Acceleration|Maximum")]
    [InlineData("SarExt", "Start value|Offset on reverse|Long start acceleration|Long acceleration|Long maximum acceleration|Short start acceleration|Short acceleration|Short maximum acceleration")]
    [InlineData("UltOsc", "First period|Second period|Third period")]
    [InlineData("StdDev", "Period|Deviations")]
    [InlineData("T3", "Period|Volume factor")]
    [InlineData("Mama", "Fast limit|Slow limit")]
    [InlineData("MovingAverage", "Period|MA type")]
    [InlineData("Apo", "Fast period|Slow period|MA type")]
    [InlineData("Obv", "")]
    [InlineData("ATR", "Period")]
    [InlineData("EMA", "Period")]
    [InlineData("MFI", "Period")]
    [InlineData("MACD", "Fast period|Slow period|Signal period")]
    [InlineData("STO", "Fast %K period|Slow %K period|Slow %D period")]
    public void The_property_surface_labels_an_indicators_settings_by_what_they_are(string indicator, string labels)
    {
        string[] expected = labels.Length == 0 ? Array.Empty<string>() : labels.Split('|');

        Assert.Equal(expected, Settings(Editor(), indicator));
    }

    [Fact]
    public void No_indicator_of_the_picker_has_a_setting_without_a_name_of_its_own()
    {
        WorkspaceEditor editor = Editor();
        var seen = new HashSet<string>();

        foreach (string name in IndicatorPicker.Names)
        {
            string[] labels = Settings(editor, name);
            Assert.Equal(labels.Length, labels.Distinct().Count());

            foreach (string label in labels)
            {
                seen.Add(label);
                Assert.True(char.IsUpper(label[0]), $"{name}: '{label}' does not start as a label does");
                Assert.DoesNotContain("Parameter", label);
                Assert.DoesNotContain("optIn", label);
                Assert.DoesNotContain("_", label);
                Assert.DoesNotContain("Nb", label);
                Assert.False(label.Any(char.IsDigit), $"{name}: '{label}' is numbered, not named");
            }
        }

        Assert.Equal(34, seen.Count);
    }
}
