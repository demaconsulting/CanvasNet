using System.Collections;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>
///     The immutable list behind every list property of the model, with sequence equality, so that records holding child
///     lists, point lists, and number lists compare by content, which is what a save, load round trip needs.
/// </summary>
/// <remarks>
///     <para>
///         The public properties are typed <see cref="IReadOnlyList{T}"/> and their <c>init</c> accessors normalize any list
///         a caller passes into this class (see <see cref="From"/>), so a record that holds a list compares by the list's
///         content: the record's generated equality calls <see cref="Equals(object?)"/> of the instance, which compares the
///         elements. A caller never sees this type.
///     </para>
///     <para>The class never exposes its array for mutation and is thread-safe because it is immutable.</para>
/// </remarks>
/// <typeparam name="T">The element type; elements compare with <see cref="EqualityComparer{T}.Default"/>.</typeparam>
internal sealed class SvgList<T> : IReadOnlyList<T>, IEquatable<SvgList<T>>
{
    /// <summary>The elements.</summary>
    private readonly T[] _items;

    /// <summary>Initializes a new instance that takes ownership of <paramref name="items"/>.</summary>
    /// <param name="items">The elements; the caller must not modify the array afterwards.</param>
    private SvgList(T[] items) => _items = items;

    /// <summary>Gets the list with no element.</summary>
    public static SvgList<T> Empty { get; } = new([]);

    /// <inheritdoc/>
    public int Count => _items.Length;

    /// <inheritdoc/>
    public T this[int index] => _items[index];

    /// <summary>Normalizes a list a caller supplied.</summary>
    /// <param name="items">The elements, or <see langword="null"/> for none.</param>
    /// <returns>The same instance when it already is a <see cref="SvgList{T}"/>, otherwise a copy; <see cref="Empty"/> for none.</returns>
    public static SvgList<T> From(IEnumerable<T>? items)
    {
        if (items is SvgList<T> list)
        {
            return list;
        }

        if (items is null)
        {
            return Empty;
        }

        var copy = items.ToArray();
        return copy.Length == 0 ? Empty : new SvgList<T>(copy);
    }

    /// <summary>Gets a read-only view of the elements, valid for the life of this list.</summary>
    /// <returns>The elements as a span.</returns>
    public ReadOnlySpan<T> AsSpan() => _items;

    /// <inheritdoc/>
    public bool Equals(SvgList<T>? other) => other is not null && (ReferenceEquals(this, other) || AsSpan().SequenceEqual(other.AsSpan()));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SvgList<T> other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        // Combine the element hashes in order so equal sequences hash equally
        var hash = new HashCode();
        foreach (var item in _items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_items).GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
