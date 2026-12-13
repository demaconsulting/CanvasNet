namespace DemaConsulting.CanvasNet.VegaLite.Data;

/// <summary>
///     Conversions from <see cref="double"/> to integers that saturate, truncate toward zero, and map NaN to zero, in any context.
/// </summary>
/// <remarks>
///     <para>
///         A C# cast of a <see cref="double"/> that is NaN or does not fit the integer type is not defined by the language, and in a
///         <see langword="checked"/> context it throws <see cref="OverflowException"/>. A specification can steer numbers
///         into those ranges (a step of <c>1e-300</c>, a <c>limit</c> of <c>1e308</c>, a scale exponent of <c>1e300</c>), so every
///         place that converts a number that comes from the specification or from its data uses these helpers instead of a cast: an
///         out-of-range value can never wrap into a negative count, and the fuzz suite can compile the package with overflow checking.
///     </para>
///     <para>
///         The rule is saturate, truncate toward zero, and treat NaN as zero: a value above the range gives the largest integer,
///         a value below it gives the smallest, and the callers that need a tighter bound (a row budget, a size limit) apply it to
///         the saturated value before they allocate anything. The runtime's own unchecked conversion implements exactly this rule
///         on every platform, so the helpers are a named, unchecked cast.
///     </para>
/// </remarks>
internal static class NumericConversions
{
    /// <summary>
    ///     Converts a number to a 32-bit integer by truncating toward zero and saturating at the range of the type.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>
    ///     The truncated value; <see cref="int.MaxValue"/> or <see cref="int.MinValue"/> when it is out of range
    ///     (including the infinities); zero for NaN.
    /// </returns>
    public static int ToInt32Saturating(double value) => unchecked((int)value);

    /// <summary>
    ///     Converts a number to a 64-bit integer by truncating toward zero and saturating at the range of the type.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>
    ///     The truncated value; <see cref="long.MaxValue"/> or <see cref="long.MinValue"/> when it is out of range
    ///     (including the infinities); zero for NaN.
    /// </returns>
    public static long ToInt64Saturating(double value) => unchecked((long)value);

    /// <summary>
    ///     Adds two 64-bit integers and saturates at the range of the type instead of wrapping.
    /// </summary>
    /// <remarks>
    ///     Index arithmetic with an offset that comes from a specification (a window frame bound, the offset of <c>lag</c>) uses this, so that an offset
    ///     of <see cref="long.MaxValue"/> or <see cref="long.MinValue"/> lands outside the partition and is clamped or refused, and never wraps to an index inside it.
    /// </remarks>
    /// <param name="left">The first addend.</param>
    /// <param name="right">The second addend.</param>
    /// <returns>The sum, or <see cref="long.MaxValue"/> or <see cref="long.MinValue"/> when it does not fit.</returns>
    public static long AddSaturating(long left, long right)
    {
        var sum = unchecked(left + right);

        // Overflow happened exactly when both addends have a sign that the sum does not have
        if (((left ^ sum) & (right ^ sum)) >= 0)
        {
            return sum;
        }

        return left < 0 ? long.MinValue : long.MaxValue;
    }

    /// <summary>
    ///     Negates a 64-bit integer and saturates at the range of the type (the negation of <see cref="long.MinValue"/> is <see cref="long.MaxValue"/>).
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The negated number.</returns>
    public static long NegateSaturating(long value) => value == long.MinValue ? long.MaxValue : -value;
}
