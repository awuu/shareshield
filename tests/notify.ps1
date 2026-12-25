# Shows one real Windows notification for the recording made by real-demo.ps1.
[void][Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]
[void][Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom, ContentType = WindowsRuntime]
$xml = New-Object Windows.Data.Xml.Dom.XmlDocument
$xml.LoadXml('<toast><visual><binding template="ToastGeneric"><text>Robin</text><text>Is it true you are leaving?</text></binding></visual><audio silent="true"/></toast>')
$notifier = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('ShareShield.Demo.Messages')
"notifications: $([int]$notifier.Setting)"
$notifier.Show((New-Object Windows.UI.Notifications.ToastNotification $xml))
Start-Sleep 6
