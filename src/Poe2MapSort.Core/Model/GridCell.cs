namespace Poe2MapSort.Core.Model;

/// <summary>
/// Zero-based position inside a storage region. Ordering is row-major so that a plan has a
/// single deterministic placement order.
/// </summary>
public readonly record struct GridCell : IComparable<GridCell>
{
    public GridCell(int column, int row)
    {
        if (column < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(column), "Column must be non-negative.");
        }

        if (row < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(row), "Row must be non-negative.");
        }

        Column = column;
        Row = row;
    }

    public int Column { get; }

    public int Row { get; }

    public int CompareTo(GridCell other)
    {
        var rowComparison = Row.CompareTo(other.Row);
        return rowComparison != 0 ? rowComparison : Column.CompareTo(other.Column);
    }

    public override string ToString() => $"({Column},{Row})";
}
