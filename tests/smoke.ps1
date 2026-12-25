# Uses the installed package the way a person does: presses Alt+B over a picture with text, draws a frame around it
# and reads the translation from the window that appears. It moves the real mouse, so it is meant for CI.
param([Parameter(Mandatory)][string]$Screenshots)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -Namespace Native -Name Input -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra);
[DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
'@
[Native.Input]::SetProcessDPIAware() | Out-Null
New-Item $Screenshots -ItemType Directory -Force | Out-Null

function Save-Screen($name) {
    $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $image = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
    [System.Drawing.Graphics]::FromImage($image).CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
    $image.Save((Join-Path $Screenshots "$name.png"))
}

function Wait-For($what, [scriptblock]$find, $seconds = 20) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $found = & $find
        if ($found) { return $found }
        Start-Sleep -Milliseconds 100
    }
    Save-Screen 'failure'
    throw "Timed out waiting for: $what"
}

$uia = [System.Windows.Automation.AutomationElement]
function Find-Window($title) {
    $condition = [System.Windows.Automation.PropertyCondition]::new($uia::NameProperty, $title)
    $uia::RootElement.FindFirst('Children', $condition)
}
function Find-Part($window, $id) {
    $condition = [System.Windows.Automation.PropertyCondition]::new($uia::AutomationIdProperty, $id)
    $window.FindFirst('Descendants', $condition)
}
function Press-Capture([switch]$RightAlt) {
    $alt = 0x12; $b = 0x42; $up = 2; $control = 0x11
    # This is what Windows makes of the right Alt with the Ukrainian layout.
    if ($RightAlt) { [Native.Input]::keybd_event($control, 0, 0, 0) }
    [Native.Input]::keybd_event($alt, 0, 0, 0); [Native.Input]::keybd_event($b, 0, 0, 0)
    [Native.Input]::keybd_event($b, 0, $up, 0); [Native.Input]::keybd_event($alt, 0, $up, 0)
    if ($RightAlt) { [Native.Input]::keybd_event($control, 0, $up, 0) }
    Wait-For 'the selection overlay' { Find-Window 'EngHelperAV: обведіть текст' } | Out-Null
    Start-Sleep -Milliseconds 300
}
function Drag($x1, $y1, $x2, $y2) {
    [Native.Input]::SetCursorPos($x1, $y1) | Out-Null
    [Native.Input]::mouse_event(2, 0, 0, 0, 0)
    foreach ($i in 1..10) {
        [Native.Input]::SetCursorPos($x1 + ($x2 - $x1) * $i / 10, $y1 + ($y2 - $y1) * $i / 10) | Out-Null
        Start-Sleep -Milliseconds 30
    }
    Save-Screen 'selection'
    [Native.Input]::mouse_event(4, 0, 0, 0, 0)
}

# A window of another program with English text in it.
$picture = Join-Path $PSScriptRoot 'fixtures\article.png'
$viewer = Start-Process pwsh -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', @"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
`$form = [System.Windows.Forms.Form]@{ Text = 'Article'; StartPosition = 'Manual'; Left = 100; Top = 60; TopMost = `$true
    FormBorderStyle = 'None'; Width = 560; Height = 200; BackgroundImage = [System.Drawing.Image]::FromFile('$picture') }
`$form.ShowDialog()
"@
try {
    Wait-For 'the article' { Find-Window 'Article' } | Out-Null

    $family = (Get-AppxPackage EngHelperAV).PackageFamilyName
    Start-Process "shell:AppsFolder\$family!App"
    Wait-For 'the app' { Get-Process EngHelperAV -ErrorAction Ignore } | Out-Null
    Start-Sleep 5

    Press-Capture
    Drag 105 65 655 255
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $translation = Wait-For 'the translation' {
        $window = Find-Window 'EngHelperAV: переклад'
        $part = if ($window) { Find-Part $window 'Translation' }
        if ($part) { $part.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
    }
    Write-Output "Translated in $($watch.ElapsedMilliseconds) ms: $translation"
    Start-Sleep -Milliseconds 500
    Save-Screen 'translation'
    if (-not $translation.Contains('Комітет відклав рішення')) { throw 'Unexpected translation' }

    if (-not (Find-Part (Find-Window 'EngHelperAV: переклад') 'Words')) { throw 'No variants for the words' }

    $save = Find-Part (Find-Window 'EngHelperAV: переклад') 'Words'
    $button = $save.FindAll('Descendants', [System.Windows.Automation.PropertyCondition]::new(
        $uia::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)) |
        Where-Object { $_.Current.Name.StartsWith('Зберегти') } | Select-Object -First 1
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-For 'the word to be saved' { $button.Current.Name -eq 'Уже у словнику' } | Out-Null

    # The next capture must not contain the window from the previous one, and Escape must cancel it.
    Press-Capture -RightAlt
    if (Find-Window 'EngHelperAV: переклад') { throw 'The previous translation is still on the screen' }
    [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
    Wait-For 'the overlay to close' { -not (Find-Window 'EngHelperAV: обведіть текст') } | Out-Null
    if (-not (Get-Process EngHelperAV -ErrorAction Ignore)) { throw 'The app has stopped' }
}
finally {
    # Windows may keep the files of an installed package in its own folder.
    Get-ChildItem $env:LOCALAPPDATA, "$env:LOCALAPPDATA\Packages\EngHelperAV_*" -Filter log.txt -Recurse -Depth 4 -ErrorAction Ignore |
        Where-Object FullName -Like '*EngHelperAV*' | Get-Content
    Stop-Process $viewer -ErrorAction Ignore
}
