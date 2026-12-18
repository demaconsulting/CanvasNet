using System.Reflection;
using System.Reflection.Emit;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Guard tests of the single render path: the element-tree walker that the parity harness compares against must not be
///     reachable from any production code of the Svg assembly.
/// </summary>
/// <remarks>
///     The guard reads the compiled code, not the source: it walks the IL of every method of the assembly and looks for a
///     call to the walker's entry points, so a call added anywhere (including a lambda or a state machine) fails the test.
///     The assemblies that may call internals of the Svg assembly are reviewed by their own tests of the public behavior,
///     which would show a walker render (it ignores <c>display</c> and <c>currentColor</c>) at once.
/// </remarks>
public class SvgSingleRendererGuardTests
{
    /// <summary>Every opcode by its encoded value, for walking IL.</summary>
    private static readonly Dictionary<ushort, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => (ushort)o.Value);

    /// <summary>The binding flags that find every method of a type, whatever its visibility.</summary>
    private const BindingFlags AllMethods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    /// <summary>Proves that no method of the Svg assembly, other than the test-only entry itself, calls the element-tree walker.</summary>
    [Fact]
    public void SvgCodec_ElementWalker_IsNotReachableFromProductionCode()
    {
        // Arrange: the walker's entry point and the two methods that start it
        var codec = typeof(SvgCodec);
        var entry = codec.GetMethod("LoadWithElementWalkerForParityTests", BindingFlags.NonPublic | BindingFlags.Static);
        var rootLoader = codec.GetMethod("LoadRootElement", BindingFlags.NonPublic | BindingFlags.Static);
        var rootRenderer = codec.GetMethod("RenderRoot", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(entry);
        Assert.NotNull(rootLoader);
        Assert.NotNull(rootRenderer);
        var forbidden = new HashSet<int> { entry.MetadataToken, rootLoader.MetadataToken, rootRenderer.MetadataToken };

        // Act: find every caller of any of them
        var callers = new List<string>();
        foreach (var type in codec.Assembly.GetTypes())
        {
            foreach (var method in type.GetMethods(AllMethods).Cast<MethodBase>().Concat(type.GetConstructors(AllMethods)))
            {
                if (method.MetadataToken == entry.MetadataToken || method.GetMethodBody()?.GetILAsByteArray() is not { } il)
                {
                    continue;
                }

                if (MethodTokensCalledBy(il).Any(forbidden.Contains))
                {
                    callers.Add($"{type.FullName}.{method.Name}");
                }
            }
        }

        // Assert: nobody does
        Assert.Empty(callers);
    }

    /// <summary>Proves the walker guard can see a call: the public render path reaches the model renderer, and the walk finds the calls it makes.</summary>
    [Fact]
    public void SvgCodec_ElementWalkerGuard_FindsTheCallsOfAMethodThatIsKnownToCall()
    {
        // Arrange: the entry point calls the root loader and the root renderer
        var entry = typeof(SvgCodec).GetMethod("LoadWithElementWalkerForParityTests", BindingFlags.NonPublic | BindingFlags.Static)!;
        var rootLoader = typeof(SvgCodec).GetMethod("LoadRootElement", BindingFlags.NonPublic | BindingFlags.Static)!;

        // Act
        var tokens = MethodTokensCalledBy(entry.GetMethodBody()!.GetILAsByteArray()!).ToList();

        // Assert: the scan is not vacuous
        Assert.Contains(rootLoader.MetadataToken, tokens);
    }

    /// <summary>Walks the IL of a method body and returns the metadata token of every method it calls or takes the address of.</summary>
    /// <param name="il">The IL bytes.</param>
    /// <returns>The tokens, in order.</returns>
    private static IEnumerable<int> MethodTokensCalledBy(byte[] il)
    {
        var position = 0;
        while (position < il.Length)
        {
            // An opcode is one byte, or 0xFE and a second byte
            ushort code = il[position++];
            if (code == 0xFE)
            {
                code = (ushort)(0xFE00 | il[position++]);
            }

            var opcode = OpCodesByValue[code];
            if (opcode.OperandType == OperandType.InlineMethod)
            {
                yield return BitConverter.ToInt32(il, position);
            }

            position += opcode.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, position)),
                _ => 4
            };
        }
    }
}
