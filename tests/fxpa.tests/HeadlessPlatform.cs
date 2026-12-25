using System;
using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Threading;
using Avalonia;
using Avalonia.Headless;
using Fxpa.App;

namespace fxpa.tests;

/// <summary>
/// The headless platform the Avalonia surfaces are measured and driven on.
/// The framework allows one setup per process, so the platform is set up
/// once, on a thread of its own, and every fact that needs it hands its
/// work to that thread - Avalonia's controls are thread-affine once the
/// platform is up.
/// </summary>
internal static class HeadlessPlatform
{
    private static readonly BlockingCollection<Action> Work = new();
    private static readonly ManualResetEventSlim Ready = new(false);
    private static Exception? _failure;

    static HeadlessPlatform()
    {
        // The setup must not wait here: the thread below touches this
        // class's fields, and a wait inside the type initialiser would
        // deadlock it against that wait. The wait lives in Ensure.
        new Thread(RunPlatform)
        {
            IsBackground = true,
            Name = "fxpa-headless",
        }.Start();
    }

    /// <summary>Makes sure the headless platform is up.</summary>
    public static void Ensure()
    {
        Ready.Wait();
        if (_failure is not null)
        {
            throw _failure;
        }
    }

    private static void RunPlatform()
    {
        try
        {
            AppBuilder.Configure<SmokeApp>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .UseSkia()
                .SetupWithoutStarting();
        }
        catch (Exception failure)
        {
            _failure = failure;
        }
        finally
        {
            Ready.Set();
        }

        foreach (Action work in Work.GetConsumingEnumerable())
        {
            work();
        }
    }

    /// <summary>
    /// Runs the work on the platform's own thread, one piece at a time:
    /// the queue is the serialisation, so no fact of any class can touch
    /// the controls while another fact is inside the platform.
    /// </summary>
    public static void Run(Action work)
    {
        Exception? failure = null;
        using var done = new ManualResetEventSlim(false);
        Work.Add(() =>
        {
            try
            {
                work();
            }
            catch (Exception thrown)
            {
                failure = thrown;
            }
            finally
            {
                done.Set();
            }
        });

        done.Wait();
        if (failure is not null)
        {
            // The throw happens on the platform's thread; rethrowing the
            // object alone would name this line as the origin, so the
            // original stack travels with it.
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
