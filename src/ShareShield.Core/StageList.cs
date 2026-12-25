namespace ShareShield.Core;

public sealed record ListEntry<T>(T Item, bool IsSuggested);

/// <summary>Splits open windows into the two groups shown in the panel.</summary>
public static class StageList
{
    /// <summary>Remembered programs move to the top of the second group. They never move to the stage by themselves.</summary>
    public static (IReadOnlyList<ListEntry<T>> OnStage, IReadOnlyList<ListEntry<T>> OffStage) Arrange<T>(
        IEnumerable<T> windows, Func<T, string> program, Func<T, bool> isSelected, IReadOnlyCollection<string> remembered)
    {
        var known = new HashSet<string>(remembered, StringComparer.OrdinalIgnoreCase);
        var on = new List<ListEntry<T>>();
        var off = new List<ListEntry<T>>();
        foreach (var window in windows)
        {
            if (isSelected(window)) on.Add(new(window, false));
            else off.Add(new(window, known.Contains(program(window))));
        }
        return (on, [.. off.OrderByDescending(e => e.IsSuggested)]);
    }
}
