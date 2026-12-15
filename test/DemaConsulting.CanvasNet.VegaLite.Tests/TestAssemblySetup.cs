using System.Runtime.CompilerServices;
using DemaConsulting.CanvasNet.VegaLite.Expressions;

namespace DemaConsulting.CanvasNet.VegaLite.Tests;

/// <summary>
///     Assembly-level test setup: removes the wall-clock match timeouts of the expression regular expressions, so that
///     no test outcome depends on how busy the machine is. The tests that verify timeout handling raise the timeout
///     deterministically through <c>ExpressionRegex.WithMatchHook</c> instead.
/// </summary>
internal static class TestAssemblySetup
{
    /// <summary>
    ///     Runs once when the test assembly loads, before any test.
    /// </summary>
    [ModuleInitializer]
    internal static void DisableRegexMatchTimeouts() => ExpressionRegex.DisableMatchTimeoutsForTests = true;
}
