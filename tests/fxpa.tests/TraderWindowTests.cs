using System;
using System.Collections.Generic;
using System.Reflection;
using Avalonia.Controls;
using Fxpa.App;
using Fxpa.Core;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The window the trader is given: its start state is the source's main
/// form's - maximised and centred - over a size of its own to be restored
/// to, and the interactive entry opens that window and no other.
/// </summary>
public class TraderWindowTests
{
    [Fact]
    public void The_traders_window_opens_maximised_and_centred_over_its_restored_size()
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var workspace = new WorkspaceControl();
            var window = new TraderWindow(workspace);

            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.Equal(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
            Assert.Equal(1024d, window.Width);
            Assert.Equal(640d, window.Height);
            Assert.Same(workspace, window.Content);

            // It can be made no smaller than its tool row and its side
            // column can be worked in.
            Assert.Equal(800d, window.MinWidth);
            Assert.Equal(600d, window.MinHeight);
            Assert.Equal("FXPA", window.Title);
        });
    }

    [Fact]
    public void The_interactive_entry_starts_the_program_that_opens_the_traders_window()
    {
        // The entry starts a desktop lifetime and cannot be run here, so
        // its compiled body is read instead: every constructor it calls.
        // It builds the start-up, and the start-up builds the trader's
        // window, which a fact of its own sees opened.
        MethodInfo? entry = typeof(WorkspaceControl).Assembly
            .GetType("Fxpa.App.Program")
            ?.GetMethod("RunInteractive", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(entry);
        Assert.Contains(typeof(Startup), Constructed(entry!));

        MethodInfo? open = typeof(Startup).GetMethod("OpenWorkspace", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(open);
        Assert.Contains(typeof(TraderWindow), Constructed(open!));
    }

    private static List<Type> Constructed(MethodInfo method)
    {
        byte[] body = method.GetMethodBody()!.GetILAsByteArray()!;
        var constructed = new List<Type>();
        const byte NewObject = 0x73;
        for (int i = 0; i + 4 < body.Length; i++)
        {
            if (body[i] != NewObject)
            {
                continue;
            }

            try
            {
                MethodBase? constructor = method.Module.ResolveMethod(BitConverter.ToInt32(body, i + 1));
                if (constructor?.DeclaringType is not null)
                {
                    constructed.Add(constructor.DeclaringType);
                }
            }
            catch (ArgumentException)
            {
                // The byte was an operand, not an instruction.
            }
        }

        return constructed;
    }
}
