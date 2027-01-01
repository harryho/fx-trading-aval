using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Fxpa.App;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The chart's way to the window holds no picture made of pixels: a
/// frame is two recorded pictures played onto the window's own canvas.
/// Pixels are native memory, which a count of the managed heap cannot
/// see, so the rule is read from the compiled code: the chart's own
/// types, and every method of the app and of the painter they call.
/// </summary>
public class ChartFrameGuardTests
{
    private const BindingFlags Declared =
        BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly Dictionary<short, OpCode> Instructions = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    private static Type[] TheChartsOwn() => new[]
    {
        typeof(FxpaChart),
        typeof(FxpaChart).Assembly.GetType("Fxpa.App.ChartFrame", throwOnError: true)!,
        typeof(ChartPictures),
        typeof(SharedPicture),
    };

    private static bool IsMadeOfPixels(Type type)
        => type == typeof(SKBitmap) || type == typeof(SKSurface) || type == typeof(SKImage) || type == typeof(SKPixmap)
           || typeof(IImage).IsAssignableFrom(type);

    private static IEnumerable<Type> WithNested(Type type)
        => new[] { type }.Concat(type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(WithNested));

    private static IEnumerable<MethodBase> Methods(Type type)
        => type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared));

    /// <summary>A type, what it is an array or a reference of, and what it is made generic over.</summary>
    private static IEnumerable<Type> Parts(Type type)
    {
        while (type.HasElementType)
        {
            type = type.GetElementType()!;
        }

        return type.IsGenericType ? new[] { type }.Concat(type.GetGenericArguments().SelectMany(Parts)) : new[] { type };
    }

    private static IEnumerable<Type> TypesOf(MemberInfo member)
    {
        IEnumerable<Type?> types = member switch
        {
            Type type => new[] { type },
            FieldInfo field => new[] { field.DeclaringType, field.FieldType },
            MethodInfo method => new[] { method.DeclaringType, method.ReturnType }.Concat(method.GetParameters().Select(p => p.ParameterType)),
            ConstructorInfo constructor => new[] { constructor.DeclaringType }.Concat(constructor.GetParameters().Select(p => p.ParameterType)),
            _ => Array.Empty<Type?>(),
        };
        return types.Where(type => type is not null).SelectMany(type => Parts(type!));
    }

    /// <summary>Every type, method and field a method's body names, read instruction by instruction.</summary>
    private static List<MemberInfo> Named(MethodBase method)
    {
        var named = new List<MemberInfo>();
        if (method.GetMethodBody() is not { } body)
        {
            return named;
        }

        named.AddRange(body.LocalVariables.Select(local => local.LocalType));
        byte[] code = body.GetILAsByteArray()!;
        Type[]? ofTheType = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        Type[]? ofTheMethod = method.IsGenericMethod ? method.GetGenericArguments() : null;
        for (int at = 0; at < code.Length;)
        {
            short value = code[at] == 0xFE ? unchecked((short)(0xFE00 | code[at + 1])) : code[at];
            OpCode instruction = Instructions[value];
            at += instruction.Size;
            switch (instruction.OperandType)
            {
                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    named.Add(method.Module.ResolveMember(BitConverter.ToInt32(code, at), ofTheType, ofTheMethod)!);
                    at += 4;
                    break;
                case OperandType.InlineSwitch:
                    at += 4 + 4 * BitConverter.ToInt32(code, at);
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    at += 8;
                    break;
                case OperandType.InlineVar:
                    at += 2;
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    at += 1;
                    break;
                case OperandType.InlineNone:
                    break;
                default:
                    at += 4;
                    break;
            }
        }

        return named;
    }

    /// <summary>
    /// What of pixels the code names, starting from some methods and
    /// following every call into the app's and the painter's own code.
    /// A call through an interface or a delegate is read as far as its
    /// signature. An object made on the way is read whole, so the work an
    /// iterator or an async method does in its compiler-made class is
    /// read; and a type of ours the way names has its static initialiser
    /// read, where its fields are made.
    /// </summary>
    private static List<string> PixelsNamedFrom(IEnumerable<MethodBase> start, out HashSet<MethodBase> read)
    {
        Assembly[] ours = { typeof(FxpaChart).Assembly, typeof(ChartPictures).Assembly };
        var found = new List<string>();
        read = new HashSet<MethodBase>();
        var toRead = new Queue<MethodBase>(start);
        while (toRead.Count > 0)
        {
            MethodBase method = toRead.Dequeue();
            if (!read.Add(method))
            {
                continue;
            }

            string where = method.DeclaringType!.FullName + "." + method.Name;
            List<MemberInfo> named = Named(method);
            foreach (Type pixels in TypesOf(method).Concat(named.SelectMany(TypesOf)).Where(IsMadeOfPixels).Distinct())
            {
                found.Add(where + " names " + pixels.FullName);
            }

            foreach (MethodBase called in named.OfType<MethodBase>())
            {
                if (called.DeclaringType is { } home && ours.Contains(home.Assembly))
                {
                    toRead.Enqueue(called);
                    if (called is ConstructorInfo { IsStatic: false })
                    {
                        foreach (MethodBase member in Methods(home))
                        {
                            toRead.Enqueue(member);
                        }
                    }
                }
            }

            foreach (MemberInfo member in named)
            {
                if (member.DeclaringType is { } home && ours.Contains(home.Assembly) && home.TypeInitializer is { } initialiser)
                {
                    toRead.Enqueue(initialiser);
                }
            }
        }

        return found;
    }

    [Fact]
    public void The_charts_way_to_the_window_names_no_picture_made_of_pixels()
    {
        Type[] own = TheChartsOwn().SelectMany(WithNested).ToArray();
        Assert.Contains(own, type => type.Name == "ChartFrame");

        List<string> found = own
            .SelectMany(type => type.GetFields(Declared))
            .Where(field => Parts(field.FieldType).Any(IsMadeOfPixels))
            .Select(field => field.DeclaringType!.FullName + "." + field.Name + " holds " + field.FieldType.FullName)
            .ToList();
        found.AddRange(PixelsNamedFrom(own.SelectMany(Methods), out HashSet<MethodBase> read));

        Assert.True(found.Count == 0, "a picture made of pixels is on the chart's way to the window:\n" + string.Join("\n", found));

        // The reading went the whole way: the frame's own playing, and the painter's two parts.
        Assert.Contains(read, method => method.DeclaringType!.Name == "ChartFrame" && method.Name == "Render");
        Assert.Contains(read, method => method.DeclaringType == typeof(HeadlessChartRenderer) && method.Name == nameof(HeadlessChartRenderer.RenderStill));
        Assert.Contains(read, method => method.DeclaringType == typeof(HeadlessChartRenderer) && method.Name == nameof(HeadlessChartRenderer.RenderPointer));
    }

    [Fact]
    public void The_reading_finds_a_picture_made_of_pixels_where_the_painter_makes_one_for_a_test()
    {
        MethodInfo toABitmap = typeof(HeadlessChartRenderer).GetMethods()
            .Single(method => method.Name == nameof(HeadlessChartRenderer.Render) && method.ReturnType == typeof(SKBitmap));

        List<string> found = PixelsNamedFrom(new MethodBase[] { toABitmap }, out _);

        Assert.Contains(found, line => line.Contains("SkiaSharp.SKBitmap", StringComparison.Ordinal));
        Assert.True(IsMadeOfPixels(typeof(WriteableBitmap)) && IsMadeOfPixels(typeof(RenderTargetBitmap)) && IsMadeOfPixels(typeof(Bitmap)));
    }
}
