using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace ShareShield.App.Controls;

/// <summary>
/// A plain list of rows. The standard control puts a nameless item around each row for screen readers,
/// and that item can stay empty when it is asked too early. Here they meet the switches directly.
/// </summary>
public sealed class RowList : ItemsControl
{
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
