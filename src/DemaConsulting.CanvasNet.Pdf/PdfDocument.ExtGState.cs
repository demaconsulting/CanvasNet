using DemaConsulting.CanvasNet.Drawing;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Handles the <c>gs</c> operator: looks the named graphics-state parameter dictionary up in
    ///     the current <c>/Resources/ExtGState</c> dictionary and applies its entries to the current
    ///     graphics state (PDF 32000-1 &#xA7;8.4.5).
    /// </summary>
    /// <param name="operands">The operator's accumulated operand stack; expected to be one name.</param>
    /// <remarks>
    ///     <para>
    ///         Applied entries: the constant opacities <c>/ca</c> (non-stroking) and <c>/CA</c>
    ///         (stroking), the blend mode <c>/BM</c>, the soft mask <c>/SMask</c>
    ///         (<see cref="ApplySoftMaskEntry"/>), and the line parameters <c>/LW</c>, <c>/LC</c>,
    ///         <c>/LJ</c>, <c>/ML</c> and <c>/D</c>. Every other entry - notably <c>/AIS</c>,
    ///         overprint and transfer-function entries, and <c>/Font</c> - is
    ///         ignored, a documented limitation.
    ///     </para>
    ///     <para>
    ///         Deliberately lenient, unlike the strict operand validation of the path and color
    ///         operators: <c>gs</c> only refines how later painting looks, so a wrong operand count
    ///         or type, a name with no <c>/ExtGState</c> entry, a dictionary that cannot be
    ///         resolved, or an individual entry of the wrong type is skipped without error, and
    ///         every other entry of the same dictionary still applies.
    ///     </para>
    /// </remarks>
    private void OpSetExtGState(List<PdfObject> operands)
    {
        if (operands.Count != 1 || operands[0].Kind != PdfKind.Name)
        {
            return;
        }

        var parameters = LookupExtGState(operands[0].Text);
        if (parameters is null)
        {
            return;
        }

        ApplyOpacityEntries(parameters);
        ApplyBlendModeEntry(parameters);
        ApplySoftMaskEntry(parameters);
        ApplyLineEntries(parameters);
    }

    /// <summary>
    ///     Resolves an object like <see cref="Resolve"/>, but treats an unresolvable reference (one
    ///     the cross-reference table does not define) as absent instead of failing the render.
    /// </summary>
    /// <param name="value">The possibly indirect object, or <see langword="null"/>.</param>
    /// <returns>The resolved object, or <see langword="null"/> when absent or unresolvable.</returns>
    private PdfObject? TryResolve(PdfObject? value)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            return Resolve(value);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Finds a named graphics-state parameter dictionary in the current
    ///     <c>/Resources/ExtGState</c>.
    /// </summary>
    /// <param name="name">The resource name operand of <c>gs</c>.</param>
    /// <returns>The resolved parameter dictionary, or <see langword="null"/> when it is missing or not a dictionary.</returns>
    private PdfObject? LookupExtGState(string name)
    {
        var collection = TryResolve(_resources?.Get("ExtGState"));
        if (collection is not { Kind: PdfKind.Dictionary })
        {
            return null;
        }

        var parameters = TryResolve(collection.Get(name));
        return parameters is { Kind: PdfKind.Dictionary } ? parameters : null;
    }

    /// <summary>
    ///     Reads a finite numeric entry of a parameter dictionary, resolving an indirect reference.
    /// </summary>
    /// <param name="parameters">The resolved parameter dictionary.</param>
    /// <param name="key">The entry key.</param>
    /// <param name="value">The entry's value when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the entry is present and is a finite number.</returns>
    private bool TryGetNumberEntry(PdfObject parameters, string key, out double value)
    {
        var entry = TryResolve(parameters.Get(key));
        value = entry?.Number ?? 0;
        return entry is { Kind: PdfKind.Number } && double.IsFinite(entry.Number);
    }

    /// <summary>Applies the <c>/ca</c> (fill) and <c>/CA</c> (stroke) constant opacities, clamped to <c>0</c>..<c>1</c>.</summary>
    /// <param name="parameters">The resolved parameter dictionary.</param>
    private void ApplyOpacityEntries(PdfObject parameters)
    {
        if (TryGetNumberEntry(parameters, "ca", out var fillAlpha))
        {
            _gs.FillAlpha = (float)Math.Clamp(fillAlpha, 0.0, 1.0);
        }

        if (TryGetNumberEntry(parameters, "CA", out var strokeAlpha))
        {
            _gs.StrokeAlpha = (float)Math.Clamp(strokeAlpha, 0.0, 1.0);
        }
    }

    /// <summary>
    ///     Applies the <c>/BM</c> blend mode: a single name, or an array of names of which the first
    ///     recognized one is used (PDF 32000-1 &#xA7;11.6.3). A name that is not recognized selects
    ///     <see cref="PdfBlendMode.Normal"/>; an entry that is neither a name nor an array is ignored.
    /// </summary>
    /// <param name="parameters">The resolved parameter dictionary.</param>
    private void ApplyBlendModeEntry(PdfObject parameters)
    {
        var entry = TryResolve(parameters.Get("BM"));
        if (entry is { Kind: PdfKind.Name })
        {
            _gs.BlendMode = ParseBlendMode(entry.Text) ?? PdfBlendMode.Normal;
        }
        else if (entry is { Kind: PdfKind.Array })
        {
            _gs.BlendMode = FirstRecognizedBlendMode(entry);
        }
    }

    /// <summary>Returns the first recognized blend-mode name of an array, or Normal when none is recognized.</summary>
    /// <param name="names">The resolved <c>/BM</c> array.</param>
    private PdfBlendMode FirstRecognizedBlendMode(PdfObject names)
    {
        foreach (var item in names.Items)
        {
            var name = TryResolve(item);
            if (name is { Kind: PdfKind.Name } && ParseBlendMode(name.Text) is { } mode)
            {
                return mode;
            }
        }

        return PdfBlendMode.Normal;
    }

    /// <summary>Applies the <c>/LW</c>, <c>/LC</c>, <c>/LJ</c>, <c>/ML</c> and <c>/D</c> line-parameter entries when valid.</summary>
    /// <param name="parameters">The resolved parameter dictionary.</param>
    private void ApplyLineEntries(PdfObject parameters)
    {
        if (TryGetNumberEntry(parameters, "LW", out var width) && width >= 0)
        {
            _gs.LineWidth = (float)width;
        }

        if (TryGetNumberEntry(parameters, "LC", out var cap) && IsStyleCode(cap))
        {
            _gs.LineCap = (LineCap)(int)cap;
        }

        if (TryGetNumberEntry(parameters, "LJ", out var join) && IsStyleCode(join))
        {
            _gs.LineJoin = (LineJoin)(int)join;
        }

        if (TryGetNumberEntry(parameters, "ML", out var miterLimit))
        {
            _gs.MiterLimit = Math.Max((float)miterLimit, 1f);
        }

        ApplyDashEntry(parameters);
    }

    /// <summary>
    ///     Determines whether a numeric <c>/LC</c> or <c>/LJ</c> value is a legal style code: a finite,
    ///     integral value in <c>0</c>..<c>2</c> (a fractional or out-of-range value is not truncated
    ///     into a code but ignored).
    /// </summary>
    /// <param name="value">The numeric entry value.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is exactly <c>0</c>, <c>1</c>, or <c>2</c>.</returns>
    private static bool IsStyleCode(double value) =>
        double.IsFinite(value) && value is >= 0 and <= 2 && double.IsInteger(value);

    /// <summary>
    ///     Applies the <c>/D</c> dash entry (a two-element array of a dash array and a phase) through
    ///     <see cref="OpSetDashPattern"/>; a malformed entry leaves the dash pattern unchanged.
    /// </summary>
    /// <param name="parameters">The resolved parameter dictionary.</param>
    private void ApplyDashEntry(PdfObject parameters)
    {
        var pair = TryResolve(parameters.Get("D"));
        if (pair is not { Kind: PdfKind.Array, Items.Count: 2 })
        {
            return;
        }

        var dashes = TryResolve(pair.Items[0]);
        var phase = TryResolve(pair.Items[1]);
        if (dashes is not { Kind: PdfKind.Array } || phase is not { Kind: PdfKind.Number }
            || !double.IsFinite(phase.Number))
        {
            return;
        }

        var resolvedDashes = dashes.Items.Select(item => TryResolve(item) ?? PdfObject.NullValue).ToList();
        try
        {
            OpSetDashPattern([PdfObject.FromArray(resolvedDashes), phase]);
        }
        catch (InvalidDataException)
        {
            // A malformed dash entry is ignored; OpSetDashPattern validates before it mutates.
        }
    }
}
