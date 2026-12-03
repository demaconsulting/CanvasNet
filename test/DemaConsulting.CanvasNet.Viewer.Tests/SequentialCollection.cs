namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Defines the Sequential test collection.
/// </summary>
/// <remarks>
///     Tests that depend on process-wide state (the console, the exit code, the current directory, or environment
///     variables) join this collection so they never run in parallel with each other.
/// </remarks>
[CollectionDefinition("Sequential", DisableParallelization = true)]
public sealed class SequentialCollection
{
}
