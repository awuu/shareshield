using System.Windows.Automation;

namespace StageLab;

/// <summary>Uses the browser's window picker through accessibility, looking only for our own window by name.</summary>
internal static class Picker
{
    public static string Choose(int browserPid, string title, int timeoutMs = 8000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        string seen = "no picker window";
        while (Environment.TickCount64 < end)
        {
            Thread.Sleep(300);
            foreach (AutomationElement top in AutomationElement.RootElement.FindAll(TreeScope.Children,
                         new PropertyCondition(AutomationElement.ProcessIdProperty, browserPid)))
            {
                var found = Find(top, title);
                if (found is null) continue;
                seen = $"listed as {found.Current.ControlType.ProgrammaticName}, patterns: {string.Join(',', found.GetSupportedPatterns().Select(p => p.ProgrammaticName))}";
                Act(found);
                Thread.Sleep(400);
                var buttons = top.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                foreach (AutomationElement button in buttons)
                    if (button.Current.Name is "Share" or "Udostępnij" && button.Current.IsEnabled) { Act(button); return seen + "; shared"; }
                seen += "; no enabled Share button";
            }
        }
        return seen + Overview(browserPid);
    }

    /// <summary>Kinds of elements and names of the browser's own buttons and tabs. Window titles are left out.</summary>
    private static string Overview(int pid)
    {
        var text = new System.Text.StringBuilder();
        foreach (AutomationElement top in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, pid)))
        {
            var all = top.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().ToList();
            text.AppendLine().Append(top.Current.ClassName + ": ");
            text.AppendJoin(", ", all.GroupBy(e => e.Current.ControlType.ProgrammaticName[12..]).Select(g => $"{g.Count()} {g.Key}"));
            foreach (var e in all.Where(e => e.Current.ControlType == ControlType.Button || e.Current.ControlType == ControlType.TabItem))
                text.Append(" [" + e.Current.Name + "]");
        }
        return text.ToString();
    }

    private static AutomationElement? Find(AutomationElement top, string title)
    {
        foreach (AutomationElement e in top.FindAll(TreeScope.Descendants, Condition.TrueCondition))
        {
            try { if (e.Current.Name.Contains(title, StringComparison.Ordinal)) return e; }
            catch (ElementNotAvailableException) { }
        }
        return null;
    }

    private static void Act(AutomationElement e)
    {
        if (e.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) ((InvokePattern)invoke).Invoke();
        else if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select)) ((SelectionItemPattern)select).Select();
        else if (e.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle)) ((TogglePattern)toggle).Toggle();
    }
}
