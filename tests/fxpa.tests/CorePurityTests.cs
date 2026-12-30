using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Architecture gate: Fxpa.Core must stay a UI-free plain-.NET library.
/// Everything else in the repository builds on Core, so a UI framework
/// slipping in here would poison the whole layering; this gate trips the
/// moment one appears in the project file or the compiled references.
/// </summary>
public class CorePurityTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Fxpa.sln")))
        {
            dir = dir.Parent!;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void Core_targets_plain_net10_with_no_ui_references()
    {
        string csproj = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Fxpa.Core", "Fxpa.Core.csproj"));
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", csproj);
        Assert.DoesNotContain("net10.0-windows", csproj);
        Assert.DoesNotContain("UseWindowsForms", csproj);
        Assert.DoesNotContain("Avalonia", csproj);
        Assert.DoesNotContain("SkiaSharp", csproj);

        var core = Assembly.Load(new AssemblyName("Fxpa.Core"));
        var framework = core.GetCustomAttribute<TargetFrameworkAttribute>();
        Assert.NotNull(framework);
        Assert.StartsWith(".NETCoreApp,Version=v10.0", framework!.FrameworkName);

        var references = core.GetReferencedAssemblies().Select(r => r.Name ?? "").ToList();
        string[] banned =
        {
            "System.Windows.Forms", "System.Drawing", "System.Drawing.Common",
            "Avalonia", "SkiaSharp",
        };
        Assert.DoesNotContain(references, r => banned.Any(b => r.StartsWith(b, StringComparison.OrdinalIgnoreCase)));
    }

    private static readonly string[] ReflectionSourceTokens =
    {
        "System.Reflection", "MethodInfo", "MethodBase", "ConstructorInfo", "PropertyInfo",
        "FieldInfo", "EventInfo", "Assembly.Load", "Activator.", "GetCustomAttribute",
        "GetCustomAttributes", "GetMethod(", "GetMethods(", "GetField(", "GetFields(",
        "GetProperty(", "GetProperties(", ".Invoke(",
        "dynamic", "CallSite", "Microsoft.CSharp",
    };

    [Fact]
    public void Core_compiled_member_references_use_no_reflection_apis()
    {
        string coreAssemblyPath = typeof(Fxpa.Core.Data.Bar).Assembly.Location;
        Assert.True(File.Exists(coreAssemblyPath),
            $"Fxpa.Core assembly not found at {coreAssemblyPath}");

        using var stream = File.OpenRead(coreAssemblyPath);
        using var peReader = new PEReader(stream);
        MetadataReader reader = peReader.GetMetadataReader();

        foreach (MemberReferenceHandle handle in reader.MemberReferences)
        {
            MemberReference member = reader.GetMemberReference(handle);
            string? declaringType = DeclaringTypeName(reader, member.Parent);
            if (declaringType is null)
            {
                continue;
            }

            string memberName = reader.GetString(member.Name);
            Assert.False(IsReflectionApi(declaringType, memberName),
                $"Fxpa.Core references {declaringType}.{memberName} - reflection must not participate in indicator discovery or calculation");
        }
    }

    [Fact]
    public void Core_sources_bind_catalogue_entries_through_the_registration_table_only()
    {
        string coreSourceDir = Path.Combine(RepoRoot(), "src", "Fxpa.Core");
        Assert.True(Directory.Exists(coreSourceDir), $"missing {coreSourceDir}");

        int scannedFiles = 0;
        // obj/ holds SDK-generated build artefacts, never authored source;
        // pruning it keeps the scan aimed at what developers wrote.
        foreach (string file in Directory
                     .EnumerateFiles(coreSourceDir, "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Split(Path.DirectorySeparatorChar,
                                     Path.AltDirectorySeparatorChar)
                                   .Contains("obj")))
        {
            scannedFiles++;
            string text = File.ReadAllText(file);
            foreach (string token in ReflectionSourceTokens)
            {
                Assert.True(!text.Contains(token, StringComparison.Ordinal),
                    $"{file} contains '{token}' - the registration table is the sole binder; no dynamic resolution may exist in the core");
            }
        }

        Assert.True(scannedFiles >= 10,
            $"only {scannedFiles} core source files found - the scan walked the wrong root");
    }

    [Fact]
    public void Avalonia_carrying_projects_resolve_the_render_projects_skiasharp_pin()
    {
        // One managed SkiaSharp in one output: every Avalonia-carrying
        // project pins the version the render project owns, so one native
        // library serves the whole graph and no same-filename collision
        // survives to runtime.
        string renderText = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "Fxpa.Render", "Fxpa.Render.csproj"));
        string? managedPin = SkiaSharpPin(renderText, "SkiaSharp");
        Assert.False(managedPin is null, "the render project pins no managed SkiaSharp");
        Assert.Equal(managedPin, SkiaSharpPin(renderText, "SkiaSharp.NativeAssets.Linux"));

        var checkedProjects = new List<string>();
        foreach (string csproj in Directory.EnumerateFiles(
                     Path.Combine(RepoRoot(), "src"), "*.csproj", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(csproj);
            if (!text.Contains("Include=\"Avalonia", StringComparison.Ordinal))
            {
                continue;
            }

            checkedProjects.Add(csproj);
            Assert.Equal(managedPin, SkiaSharpPin(text, "SkiaSharp"));
        }

        Assert.Contains(checkedProjects, p => p.EndsWith("Fxpa.App.csproj", StringComparison.Ordinal));
    }

    [Fact]
    public void The_resolved_graph_carries_one_skia_version_and_one_native_per_runtime_identifier()
    {
        // The declared pins are not the resolved graph. This reads the
        // resolved assets of the app, the render layer and the test host;
        // they exist only once the solution has been restored and built, so
        // the build gate runs first and a missing asset fails loudly here
        // rather than skipping.
        string[] projects = { "src/Fxpa.App", "src/Fxpa.Render", "tests/fxpa.tests" };
        var managedVersions = new SortedSet<string>(StringComparer.Ordinal);
        var nativeVersions = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        foreach (string project in projects)
        {
            string path = Path.Combine(RepoRoot(), project, "obj", "project.assets.json");
            Assert.True(File.Exists(path),
                $"the resolved assets are missing at {path} - run the build gate before this one");

            foreach (Match match in Regex.Matches(
                         File.ReadAllText(path),
                         "\"SkiaSharp(?<kind>\\.NativeAssets\\.[A-Za-z0-9.]+)?/(?<version>[0-9][^\"]*)\""))
            {
                string kind = match.Groups["kind"].Value;
                string version = match.Groups["version"].Value;

                if (kind.Length == 0)
                {
                    managedVersions.Add(version);
                    continue;
                }

                string rid = kind.Substring(".NativeAssets.".Length);
                if (!nativeVersions.TryGetValue(rid, out SortedSet<string>? versions))
                {
                    versions = new SortedSet<string>(StringComparer.Ordinal);
                    nativeVersions[rid] = versions;
                }

                versions.Add(version);
            }
        }

        Assert.NotEmpty(managedVersions);
        Assert.Single(managedVersions);
        Assert.NotEmpty(nativeVersions);
        foreach (KeyValuePair<string, SortedSet<string>> pair in nativeVersions)
        {
            Assert.True(pair.Value.Count == 1,
                $"the runtime identifier {pair.Key} resolves {pair.Value.Count} native library versions: {string.Join(", ", pair.Value)}");
        }
    }

    private static string? SkiaSharpPin(string csprojText, string packageName)
    {
        // The version of one <PackageReference Include="Name" Version="x" />.
        string anchor = $"Include=\"{packageName}\"";
        int include = csprojText.IndexOf(anchor, StringComparison.Ordinal);
        if (include < 0)
        {
            return null;
        }

        int versionStart = csprojText.IndexOf("Version=\"", include, StringComparison.Ordinal);
        if (versionStart < 0)
        {
            return null;
        }

        versionStart += "Version=\"".Length;
        int versionEnd = csprojText.IndexOf('"', versionStart);
        return csprojText[versionStart..versionEnd];
    }

    [Fact]
    public void The_chart_view_state_and_its_rules_live_in_the_core()
    {
        // The control is an adapter: it calls the core's rules and must not
        // reach into the transform arithmetic itself.
        var stateType = typeof(Fxpa.Core.Charting.ChartViewState);
        string[] rules =
        {
            nameof(Fxpa.Core.Charting.ChartViewState.Zoom),
            nameof(Fxpa.Core.Charting.ChartViewState.ZoomAcross),
            nameof(Fxpa.Core.Charting.ChartViewState.Pan),
            nameof(Fxpa.Core.Charting.ChartViewState.PanAcross),
            nameof(Fxpa.Core.Charting.ChartViewState.FitToScreen),
            nameof(Fxpa.Core.Charting.ChartViewState.ScrollToEnd),
            nameof(Fxpa.Core.Charting.ChartViewState.SyncGeometry),
            nameof(Fxpa.Core.Charting.ChartViewState.ToggleCrosshair),
            nameof(Fxpa.Core.Charting.ChartViewState.SetAppearanceScheme),
            nameof(Fxpa.Core.Charting.ChartViewState.DrawingPointAt),
        };
        foreach (string rule in rules)
        {
            Assert.NotNull(stateType.GetMethod(rule));
        }

        foreach (string file in Directory.EnumerateFiles(
                     Path.Combine(RepoRoot(), "src", "Fxpa.App"), "*.cs", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            Assert.True(
                !text.Contains("Matrix2x3", StringComparison.Ordinal)
                && !text.Contains("DrawingSpaceToActualSpace", StringComparison.Ordinal)
                && !text.Contains("ActualSpaceToDrawingSpace", StringComparison.Ordinal)
                && !text.Contains("ScaleDrawingSpaceTransform", StringComparison.Ordinal)
                && !text.Contains("TranslateDrawingSpaceTransform", StringComparison.Ordinal)
                && !text.Contains("TransformOrder", StringComparison.Ordinal)
                && !text.Contains("DrawingSpace.", StringComparison.Ordinal),
                $"{file} reaches into the chart's transform arithmetic - the view rules live in the core");
        }
    }

    [Fact]
    public void The_session_model_and_its_rules_live_in_the_core()
    {
        // The session model, the rules over it and the property surface
        // are in the core; the Avalonia surfaces are adapters that call
        // them.
        Type session = typeof(Fxpa.Core.Session.AnalysisSession);
        string[] rules =
        {
            nameof(Fxpa.Core.Session.AnalysisSession.Bind),
            nameof(Fxpa.Core.Session.AnalysisSession.ApplyFit),
            nameof(Fxpa.Core.Session.AnalysisSession.FitView),
            nameof(Fxpa.Core.Session.AnalysisSession.FitPrices),
            nameof(Fxpa.Core.Session.AnalysisSession.DragView),
            nameof(Fxpa.Core.Session.AnalysisSession.WheelView),
            nameof(Fxpa.Core.Session.AnalysisSession.ZoomView),
            nameof(Fxpa.Core.Session.AnalysisSession.SyncView),
            nameof(Fxpa.Core.Session.AnalysisSession.AddIndicator),
            nameof(Fxpa.Core.Session.AnalysisSession.RemoveIndicator),
            nameof(Fxpa.Core.Session.AnalysisSession.SetPeriod),
            nameof(Fxpa.Core.Session.AnalysisSession.Snapshot),
        };

        foreach (string rule in rules)
        {
            Assert.NotNull(session.GetMethod(rule));
        }

        // The app owns no session arithmetic: it calls the core's rules.
        foreach (string file in Directory.EnumerateFiles(
                     Path.Combine(RepoRoot(), "src", "Fxpa.App"), "*.cs", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            Assert.True(
                !text.Contains("IntervalBucketer", StringComparison.Ordinal)
                && !text.Contains("IndicatorProperties", StringComparison.Ordinal)
                && !text.Contains("CatalogSignatures", StringComparison.Ordinal),
                $"{file} reaches into a session rule - the core owns the one home");
        }
    }

    [Fact]
    public void The_workspace_surface_writes_no_further_than_the_editing_surface()
    {
        // The app writes the session through the core's editing surface.
        // The check is the app's compiled member references, not its
        // source text: a write path that never names the editing surface
        // cannot hide behind a wording the source scan does not know.
        string appAssemblyPath = Path.Combine(AppContext.BaseDirectory, "Fxpa.App.dll");
        using var stream = File.OpenRead(appAssemblyPath);
        using var peReader = new PEReader(stream);
        MetadataReader reader = peReader.GetMetadataReader();

        foreach (MemberReferenceHandle handle in reader.MemberReferences)
        {
            MemberReference member = reader.GetMemberReference(handle);
            string? declaringType = DeclaringTypeName(reader, member.Parent);
            if (declaringType is null)
            {
                continue;
            }

            string memberName = reader.GetString(member.Name);
            bool reachesPastTheSurface =
                declaringType == "Fxpa.Core.Session.SessionIndicator"
                || (declaringType == "Fxpa.Core.Session.AnalysisSession"
                    && memberName is "get_Indicators" or "AddIndicator" or "RemoveIndicator" or "SetPeriod"
                        or "PlaceOrder" or "DecreaseOrder" or "CloseOrder" or "SetChartShift"
                        or "SetLimitedView" or "GoToTheNewestBar")
                || (declaringType == "Fxpa.Core.Trading.OrderBook"
                    && memberName is "Open" or "Decrease" or "Close" or "CloseAll" or "Sweep" or "Clear" or "Refuse")
                || (declaringType == "Fxpa.Core.Indicators.IndicatorProperty" && memberName == "Write")
                || (declaringType == "Fxpa.Core.Session.SignalBoard" && memberName == "Record")
                || declaringType == "Fxpa.Core.Data.CdlLoader"
                || declaringType is "Fxpa.Core.Drawings.Drawing" or "Fxpa.Core.Drawings.DrawingHits"
                    or "Fxpa.Core.Drawings.DrawingShapes" or "Fxpa.Core.Drawings.DrawingText"
                    or "Fxpa.Core.Drawings.TimeAxis"
                || (declaringType == "Fxpa.Core.Charting.ChartViewState" && memberName == "PixelAt");

            Assert.False(
                reachesPastTheSurface,
                $"Fxpa.App.dll references {declaringType}::{memberName} - "
                + "the workspace writes the session through the editing surface only, "
                + "and fills the reading store from nowhere, and reads the data file "
                + "only through the provider chain, and reaches the drawings only "
                + "through the session's drawing rules");
        }
    }

    [Fact]
    public void The_app_moves_the_view_through_the_sessions_moves_only()
    {
        // Every move that changes the bars in view is the session's, so
        // that the prices follow the bars in one place. The check is the
        // app's compiled member references: a move made past the session
        // cannot hide behind a wording a source scan does not know.
        string appAssemblyPath = Path.Combine(AppContext.BaseDirectory, "Fxpa.App.dll");
        using var stream = File.OpenRead(appAssemblyPath);
        using var peReader = new PEReader(stream);
        MetadataReader reader = peReader.GetMetadataReader();

        foreach (MemberReferenceHandle handle in reader.MemberReferences)
        {
            MemberReference member = reader.GetMemberReference(handle);
            string? declaringType = DeclaringTypeName(reader, member.Parent);
            if (declaringType is null)
            {
                continue;
            }

            string memberName = reader.GetString(member.Name);
            bool movesTheViewItself =
                (declaringType == "Fxpa.Core.Charting.ChartViewState"
                    && memberName is "Pan" or "PanAcross" or "Zoom" or "ZoomAcross" or "ZoomVertical"
                        or "FitToScreen" or "ScrollToEnd" or "EndAtTheLimit" or "SyncGeometry" or "set_EndRoom"
                        or "set_LimitedView")
                || declaringType is "Fxpa.Core.Charting.WheelDispatch" or "Fxpa.Core.Charting.WheelDecision"
                || (declaringType == "Fxpa.Core.Session.AnalysisSession" && memberName == "FitPrices");

            Assert.False(
                movesTheViewItself,
                $"Fxpa.App.dll references {declaringType}::{memberName} - "
                + "the app moves the view through the session's moves only");
        }
    }

    [Fact]
    public void The_traders_own_folders_are_named_by_the_interactive_entry_alone()
    {
        // A smoke run or a test's window that named them would read and
        // overwrite the trader's settings and fill the trader's log folder.
        const string entry = "private static int RunInteractive()";
        foreach (string file in Directory.EnumerateFiles(
                     Path.Combine(RepoRoot(), "src", "Fxpa.App"), "*.cs", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            if (Path.GetFileName(file) != "Program.cs")
            {
                Assert.False(
                    text.Contains("AppFolders.", StringComparison.Ordinal),
                    $"{file} names the trader's own folders - only the interactive entry does");
                continue;
            }

            int at = text.IndexOf(entry, StringComparison.Ordinal);
            Assert.True(at > 0, "the interactive entry was not found");
            Assert.DoesNotContain("AppFolders.", text.Substring(0, at));
            Assert.Equal(2, Regex.Matches(text.Substring(at), @"AppFolders\.").Count);
        }
    }

    [Fact]
    public void The_interactive_entry_ends_the_program_with_the_code_a_failed_start_gives()
    {
        // The entry starts a desktop lifetime and cannot be run here,
        // so its text is read: the code the start-up gives up with goes
        // to the lifetime as it is, and it is one a script reads as a
        // failure.
        string text = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Fxpa.App", "Program.cs"));
        Assert.Contains("startup.GaveUp += code => lifetime.Shutdown(code);", text);
        Assert.InRange(Fxpa.App.Startup.FailedStartExit, 1, 255);
    }

    [Fact]
    public void The_watch_for_faults_nobody_caught_has_one_home()
    {
        foreach (string project in new[] { "Fxpa.Core", "Fxpa.Render", "Fxpa.App" })
        {
            foreach (string file in Directory.EnumerateFiles(
                         Path.Combine(RepoRoot(), "src", project), "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                bool watches = text.Contains("UnhandledException +=", StringComparison.Ordinal)
                               || text.Contains("UnobservedTaskException +=", StringComparison.Ordinal);
                Assert.True(
                    !watches || Path.GetFileName(file) == "Startup.cs",
                    $"{file} watches for faults nobody caught - the start-up is the one home of that watch");
            }
        }
    }

    [Fact]
    public void The_app_reads_and_writes_the_settings_through_the_cores_file_only()
    {
        // The file's format has one home. The check is the app's
        // compiled type references, so a second writer cannot hide
        // behind a wording a source scan does not know.
        string appAssemblyPath = Path.Combine(AppContext.BaseDirectory, "Fxpa.App.dll");
        using var stream = File.OpenRead(appAssemblyPath);
        using var peReader = new PEReader(stream);
        MetadataReader reader = peReader.GetMetadataReader();

        foreach (TypeReferenceHandle handle in reader.TypeReferences)
        {
            TypeReference type = reader.GetTypeReference(handle);
            string space = reader.GetString(type.Namespace);
            Assert.False(
                space.StartsWith("System.Text.Json", StringComparison.Ordinal)
                || space.StartsWith("System.Xml", StringComparison.Ordinal),
                $"Fxpa.App.dll references {space}.{reader.GetString(type.Name)} - "
                + "the settings file is read and written by the core alone");
        }
    }

    private static bool IsReflectionApi(string declaringType, string memberName)
    {
        // An attribute constructor reference is a compile-time metadata
        // declaration, not reflective discovery; SDK builds emit them for
        // assembly info. Method references to reflection APIs stay banned.
        if (memberName == ".ctor"
            && declaringType.EndsWith("Attribute", StringComparison.Ordinal))
        {
            return false;
        }

        if (declaringType == "System.Activator"
            || declaringType.StartsWith("System.Reflection.", StringComparison.Ordinal)
            || declaringType.StartsWith("System.Runtime.Loader.", StringComparison.Ordinal)
            || declaringType.StartsWith("Microsoft.CSharp.RuntimeBinder.", StringComparison.Ordinal))
        {
            return true;
        }

        if (declaringType == "System.Type")
        {
            return memberName is "GetType" or "GetMethod" or "GetMethods" or "GetField" or "GetFields"
                or "GetProperty" or "GetProperties" or "GetMember" or "GetMembers" or "GetConstructor"
                or "GetConstructors" or "GetEvent" or "GetEvents" or "GetNestedType" or "GetNestedTypes"
                or "GetInterface" or "GetInterfaces" or "InvokeMember" or "FindMembers" or "GetDefaultMembers";
        }

        if (declaringType == "System.Attribute")
        {
            return memberName is "GetCustomAttribute" or "GetCustomAttributes" or "IsDefined";
        }

        return false;
    }

    private static string? DeclaringTypeName(MetadataReader reader, EntityHandle parent)
    {
        switch (parent.Kind)
        {
            case HandleKind.TypeReference:
            {
                var typeReference = reader.GetTypeReference((TypeReferenceHandle)parent);
                return FullTypeName(reader.GetString(typeReference.Namespace),
                                    reader.GetString(typeReference.Name));
            }

            case HandleKind.TypeDefinition:
            {
                var typeDefinition = reader.GetTypeDefinition((TypeDefinitionHandle)parent);
                return FullTypeName(reader.GetString(typeDefinition.Namespace),
                                    reader.GetString(typeDefinition.Name));
            }

            default:
                // Members of constructed generic types resolve through other
                // parent kinds; every banned declaring type is non-generic, so
                // its member references always carry a plain type parent.
                return null;
        }
    }

    private static string FullTypeName(string namespaceName, string typeName)
        => string.IsNullOrEmpty(namespaceName) ? typeName : namespaceName + "." + typeName;
}
