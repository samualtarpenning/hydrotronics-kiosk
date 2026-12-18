namespace Hydroponics.Core.Readings;

/// <summary>
/// One day in the 14-cell home strip. Oldest is on the left, today is the last cell.
/// The backend decides the status: noData when the day had no valid reading, otherwise
/// critical if a critical alarm for that metric was active that local day, otherwise
/// warning if a warning was active, otherwise within. A warning that escalates is
/// critical on the day the critical severity was reached. The client only renders that
/// status. It does not classify days from alarms.
/// </summary>
public enum DayCell
{
    Within = 0,
    Warning = 1,
    Critical = 2,
    NoData = 3
}

public static class DayHistory
{
    public const int Length = 14;

    public static char Letter(DayCell cell) => cell switch
    {
        DayCell.Within => 'G',
        DayCell.Warning => 'W',
        DayCell.Critical => 'C',
        _ => 'N'
    };

    public static DayCell Parse(char letter) => char.ToUpperInvariant(letter) switch
    {
        'G' => DayCell.Within,
        'W' => DayCell.Warning,
        'C' => DayCell.Critical,
        _ => DayCell.NoData
    };

    /// <summary>Oldest left, today right. Short strings are padded on the left with no-data.</summary>
    public static string Normalize(string? days)
    {
        var text = (days ?? "").ToUpperInvariant();
        if (text.Length > Length)
            text = text[^Length..];
        if (text.Length < Length)
            text = new string('N', Length - text.Length) + text;
        return text;
    }

    public static string Encode(IReadOnlyList<DayCell> cellsOldestFirst)
    {
        var letters = new char[Length];
        for (var i = 0; i < Length; i++)
        {
            var sourceIndex = cellsOldestFirst.Count - Length + i;
            letters[i] = sourceIndex >= 0 && sourceIndex < cellsOldestFirst.Count
                ? Letter(cellsOldestFirst[sourceIndex])
                : 'N';
        }

        return new string(letters);
    }
}
