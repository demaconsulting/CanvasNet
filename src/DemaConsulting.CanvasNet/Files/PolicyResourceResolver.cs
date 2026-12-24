using System.Diagnostics.CodeAnalysis;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     A FileScope resolver that reads files under a <see cref="FileAccessPolicy"/> (see
///     <see cref="FileAccessPolicy.ToResolver(string)"/>).
/// </summary>
/// <remarks>
///     The instance owns the scope it was built over, so it must be disposed when the work is done; the resources it
///     opened are disposed by their users. It is as thread-safe as the scope and the policy it wraps; every built-in
///     policy is immutable.
/// </remarks>
public sealed class PolicyResourceResolver : IResourceResolver, IDisposable
{
    /// <summary>The scope that opens the files and that this instance disposes.</summary>
    private readonly Scope _scope;

    /// <summary>The resolver that answers: the scope, or the scope behind the filters of the policy.</summary>
    private readonly IResourceResolver _inner;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PolicyResourceResolver"/> class.
    /// </summary>
    /// <param name="scope">The scope; disposed by <see cref="Dispose"/>.</param>
    /// <param name="inner">The resolver that answers, built over <paramref name="scope"/>.</param>
    internal PolicyResourceResolver(Scope scope, IResourceResolver inner)
    {
        _scope = scope;
        _inner = inner;
    }

    /// <inheritdoc />
    public bool TryOpen(string reference, ContentLocation referrer, [NotNullWhen(true)] out Resource? resource, out PathDecision decision) =>
        _inner.TryOpen(reference, referrer, out resource, out decision);

    /// <summary>
    ///     Disposes the scope that this resolver owns.
    /// </summary>
    public void Dispose() => _scope.Dispose();
}
