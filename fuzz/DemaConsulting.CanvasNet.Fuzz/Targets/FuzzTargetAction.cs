namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     The signature of a fuzz target: one function that feeds one input to one real CanvasNet code path.
/// </summary>
/// <remarks>
///     A target returns normally when the input was handled, including when CanvasNet rejects it with one of the
///     exceptions that its API documents for malformed or unsupported input. It throws when the input exposed a
///     defect: any exception that the API does not document for the input. A hang, an out-of-memory condition,
///     and a stack overflow cannot be caught; the limits of the libFuzzer driver find them. A target is
///     stateless between calls so that an input reproduces the same result in the libFuzzer mode, in the replay
///     mode, and in the replay tests.
/// </remarks>
/// <param name="data">The raw bytes of the input. Valid only for the duration of the call.</param>
internal delegate void FuzzTargetAction(ReadOnlySpan<byte> data);
