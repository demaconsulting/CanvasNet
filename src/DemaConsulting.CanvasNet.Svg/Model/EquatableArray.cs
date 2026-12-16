using System.Collections;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>
///     An immutable array with sequence equality, so that records holding child lists, point lists, and
///     number lists compare by content, which is what a load, write, load round trip needs.
/// </summary>
/// <remarks>
///     <see cref="System.Collections.Immutable.ImmutableArray{T}"/> compares by array reference, which makes
///     two equal models unequal. This wrapper takes ownership of the array it is given and never exposes it
///     for mutation. <c>default</c> is the empty array. The struct is thread-safe because it is immutable.
/// </remarks>
/// <typeparam name="T">The element type; elements compare with <see cref="EqualityComparer{T}.Default"/>.</typeparam>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IReadOnlyList<T>
{
    /// <summary>The backing array, or <see langword="null"/> for the empty array.</summary>
    private readonly T[]? _items;

    /// <summary>Initializes a new instance that takes ownership of <paramref name="items"/>.</summary>
    /// <param name="items">The elements; the caller must not modify the array afterwards.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="items"/> is null.</exception>
    public EquatableArray(T[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = items.Length == 0 ? null : items;
    }

    /// <summary>Gets the empty array.</summary>
    public static EquatableArray<T> Empty => default;

    /// <summary>Gets the number of elements.</summary>
    public int Count => _items?.Length ?? 0;

    /// <summary>Gets a value indicating whether the array has no elements.</summary>
    public bool IsEmpty => _items is null;

    /// <summary>Gets the element at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based index.</param>
    /// <exception cref="IndexOutOfRangeException">Thrown when the index is out of range.</exception>
    public T this[int index] => (_items ?? [])[index];

    /// <summary>Creates an array holding a copy of <paramref name="items"/>.</summary>
    /// <param name="items">The elements to copy.</param>
    /// <returns>The new array.</returns>
    public static EquatableArray<T> From(IEnumerable<T> items) => new([.. items]);

    /// <summary>Gets a read-only view of the elements, valid for the life of this array.</summary>
    /// <returns>The elements as a span.</returns>
    public ReadOnlySpan<T> AsSpan() => _items;

    /// <inheritdoc/>
    public bool Equals(EquatableArray<T> other) => AsSpan().SequenceEqual(other.AsSpan());

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        // Combine the element hashes in order so equal sequences hash equally
        var hash = new HashCode();
        foreach (var item in AsSpan())
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_items ?? [])).GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Compares two arrays for sequence equality.</summary>
    /// <param name="left">The first array.</param>
    /// <param name="right">The second array.</param>
    /// <returns><see langword="true"/> when both hold equal elements in the same order.</returns>
    public static bool operator ==(EquatableArray<T> left, EquatableArray<T> right) => left.Equals(right);

    /// <summary>Compares two arrays for sequence inequality.</summary>
    /// <param name="left">The first array.</param>
    /// <param name="right">The second array.</param>
    /// <returns><see langword="true"/> when the arrays differ.</returns>
    public static bool operator !=(EquatableArray<T> left, EquatableArray<T> right) => !left.Equals(right);
}
