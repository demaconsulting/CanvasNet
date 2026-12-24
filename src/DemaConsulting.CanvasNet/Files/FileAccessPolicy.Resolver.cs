using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     The adapter from a <see cref="FileAccessPolicy"/> to a FileScope resolver: <see cref="FileAccessPolicy.ToResolver(string)"/>.
/// </summary>
public abstract partial class FileAccessPolicy
{
    /// <summary>
    ///     Creates a FileScope resolver that reads files from the file system under this policy, for a base directory.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <b>Mapping.</b> <see cref="AllowAll"/> is a trusted scope of the base directory (every regular local file,
    ///         links followed). <see cref="UnderRoots(string[])"/> is a contained scope over its roots that follows a link
    ///         only while it stays inside them (<see cref="LinkMode.Within"/>), with the host's naming of a root as consent
    ///         to a file system that is not known to be local. <see cref="NoSymlinks"/> is a contained scope over the base
    ///         directory that refuses every link below it (<see cref="LinkMode.Block"/>). <see cref="Combine"/> uses the
    ///         roots of its roots policy (the base directory without one), blocks links when any part does, and
    ///         evaluates any other part after the open. A policy of any other kind (<see cref="FromDelegate"/>, a derived
    ///         class) is asked after the open, with the real path of the open file, as the file mode asks it.
    ///     </para>
    ///     <para>
    ///         <b>Approximation.</b> The file mode anchors <see cref="NoSymlinks"/> per file (at the deepest folder it
    ///         shares with the chain's origin); the resolver anchors it at the base directory once. The locations of the
    ///         resolver are ordinal and case-sensitive, where a disk may not be. A custom policy sees a request whose
    ///         referrer is the logical location of the referring file and whose requested path is the full path of the
    ///         location below the base directory. These differences are the price of a resolver that is the same object
    ///         for every format; a host that needs the exact legacy behavior keeps using the policy as
    ///         <see cref="FileReferenceOptions.FileAccess"/>.
    ///     </para>
    ///     <para>
    ///         <b>Reduced guarantees.</b> Only roots that the host named (<see cref="UnderRoots(string[])"/>) consent to read a
    ///         file on a network share or a file system that is not known to be local with reduced guarantees.
    ///         <see cref="NoSymlinks"/> names no root (its folder is only where a reference starts), so over such a base
    ///         directory its resolver refuses every reference, as the file mode does, instead of failing on creation.
    ///     </para>
    ///     <para>The result owns the scope it created: dispose it when the work is done.</para>
    /// </remarks>
    /// <param name="baseDirectory">
    ///     The folder that is the logical root of the resolver: a reference of a document at the root is resolved against
    ///     it. Must not be null.
    /// </param>
    /// <returns>The resolver; disposing it disposes its scope.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="baseDirectory"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="baseDirectory"/> is not a valid path.</exception>
    public PolicyResourceResolver ToResolver(string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(baseDirectory);
        var full = Path.GetFullPath(baseDirectory);
        var mapping = MapToScope(full);

        // A scope that cannot be made on a base directory (a network share or a file system that is not known to be local,
        // for a policy whose folder is only where a reference starts) allows nothing: it refuses every reference, as the
        // file mode does, and does not fail with the exception of the scope
        string? unavailable = null;
        Scope scope;
        try
        {
            scope = mapping.Options switch
            {
                null => Scope.Trusted(full),

                // Only roots the host named opt in to reduced guarantees; a scope over a folder that is only where a
                // reference starts (NoSymlinks) keeps the default, which fails closed on a network or unknown file system
                { AcceptReducedGuarantees: true } options => Scope.Create(options),
                var options => Scope.Contained(full, options.Roots, options.LinkMode),
            };
        }
        catch (PathAccessException ex)
        {
            scope = Scope.Trusted(full);
            unavailable = ex.Message;
        }

        IResourceResolver resolver = scope;
        if (unavailable is not null)
        {
            resolver = resolver.Filter(_ => unavailable);
        }

        if (mapping.DenyAll)
        {
            resolver = resolver.Filter(_ => "the policy has no existing root, so it allows nothing");
        }

        foreach (var policy in mapping.Asked)
        {
            // Each iteration has its own variable, so the closure keeps the policy of this round
            resolver = resolver.Filter(info => AskPolicy(policy, info, full));
        }

        return new PolicyResourceResolver(scope, resolver);
    }

    /// <summary>
    ///     Maps this policy to the scope a resolver uses and the policies that are asked after the open.
    /// </summary>
    /// <param name="full">The full path of the base directory.</param>
    /// <returns>
    ///     The options of the contained scope (<see langword="null"/> for a trusted scope of the base directory), whether
    ///     the policy allows nothing, and the policies that are asked after the open.
    /// </returns>
    internal (ScopeOptions? Options, bool DenyAll, List<FileAccessPolicy> Asked) MapToScope(string full)
    {
        // Split the policy into what a scope enforces on the open (roots and link mode) and what is asked afterwards
        var plans = new List<(FileAccessPolicy Policy, ContainmentPlan Plan)>();
        var asked = new List<FileAccessPolicy>();
        Collect(full, plans, asked);

        // The first policy that names its roots gives the scope its roots; a second one is asked after the open, because
        // two root sets would have to be intersected
        var primary = plans.FirstOrDefault(item => item.Plan.AcceptReducedGuarantees);
        if (primary.Policy is not null)
        {
            asked.AddRange(plans.Where(item => item.Plan.AcceptReducedGuarantees && !ReferenceEquals(item.Policy, primary.Policy))
                .Select(item => item.Policy));
        }

        var link = plans.Any(item => item.Plan.LinkMode == LinkMode.Block) ? LinkMode.Block : LinkMode.Within;
        IReadOnlyList<string> roots = primary.Policy is not null
            ? primary.Plan.Roots
            : [.. plans.SelectMany(item => item.Plan.Roots).Distinct(StringComparer.Ordinal)];

        if (plans.Count == 0)
        {
            return (null, false, asked);
        }

        if (roots.Count == 0)
        {
            // Every root of the policy is missing: it allows nothing (fail closed)
            return (null, true, asked);
        }

        // The flag is the plan's own: only a policy that names its roots consents, and NoSymlinks never does
        var options = new ScopeOptions
        {
            BaseDirectory = full,
            Roots = roots,
            LinkMode = link,
            AcceptReducedGuarantees = primary.Policy is not null && primary.Plan.AcceptReducedGuarantees,
        };
        return (options, false, asked);
    }

    /// <summary>
    ///     Splits a policy into the confinement plans a scope enforces and the policies that are asked after the open.
    /// </summary>
    /// <param name="baseDirectory">The full path of the base directory.</param>
    /// <param name="plans">Receives each policy that has a plan, with its plan.</param>
    /// <param name="asked">Receives each policy that has none and is not <see cref="AllowAll"/>.</param>
    internal virtual void Collect(
        string baseDirectory, List<(FileAccessPolicy Policy, ContainmentPlan Plan)> plans, List<FileAccessPolicy> asked)
    {
        // A policy that needs no real path (allow all) restricts nothing; any other without a plan is asked after the open
        var plan = PlanFor(baseDirectory, baseDirectory);
        if (plan is not null)
        {
            plans.Add((this, plan));
        }
        else if (RequiresRealPath)
        {
            asked.Add(this);
        }
    }

    /// <summary>
    ///     Asks a policy about an opened resource, the way the file mode asks it about an opened file.
    /// </summary>
    /// <param name="policy">The policy.</param>
    /// <param name="info">What was opened; its identity is the real path of the open file.</param>
    /// <param name="baseDirectory">The full path of the base directory.</param>
    /// <returns>The reason to refuse, or <see langword="null"/> to allow.</returns>
    private static string? AskPolicy(FileAccessPolicy policy, ResourceInfo info, string baseDirectory)
    {
        // A policy is host code that may fail; a failure, or no answer, is a denial (fail closed)
        try
        {
            var request = new FileAccessRequest
            {
                Reference = info.Reference,
                Referrer = info.Referrer.Path,
                BaseDirectory = baseDirectory,
                RequestedPath = Path.GetFullPath(info.Location.Path, baseDirectory),
                RealPath = info.Identity,
            };
            var decision = policy.Check(request);
            return decision is { IsAllowed: true } ? null : decision?.Reason ?? "the file-access policy failed";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "the file-access policy failed";
        }
    }
}
