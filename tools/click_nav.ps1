param([int]$Index = 3)
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Start-Sleep -Seconds 2
$root = [System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
$wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
$win = $null
foreach ($w in $wins) { if ($w.Current.Name -match 'WmiTerminal|Monitor' -or $w.Current.ProcessId -eq (Get-Process Wtm.App -ErrorAction SilentlyContinue).Id) { $win = $w; break } }
if (-not $win) { Write-Output 'WINDOW_NOT_FOUND'; exit 1 }
$listCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
$items = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $listCond)
Write-Output ("ITEMS=" + $items.Count)
if ($items.Count -le $Index) { Write-Output 'INDEX_TOO_BIG'; exit 1 }
$it = $items.Item($Index)
Write-Output ("TARGET=" + $it.Current.Name)
try {
    $sel = $it.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $sel.Select()
} catch {
    $pt = $it.GetClickablePoint()
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point([int]$pt.X, [int]$pt.Y)
    [System.Windows.Forms.SendKeys]::SendWait(' ')
}
Write-Output "CLICKED_INDEX:$Index"
