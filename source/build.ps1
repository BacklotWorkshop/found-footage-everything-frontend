# Rebuilds FoundFootage.exe using the compiler that comes with Windows.
param([string]$Out = "$(Split-Path $PSScriptRoot)\FoundFootage.exe")
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$files = 'Core.cs', 'Settings.cs', 'Theme.cs', 'Engine.cs', 'Commander.cs', 'Options.cs', 'SettingsForm.cs', 'PagesTab.cs', 'App.cs' | ForEach-Object { "$PSScriptRoot\$_" }
$icon = if (Test-Path "$PSScriptRoot\FoundFootage.ico") { "/win32icon:$PSScriptRoot\FoundFootage.ico" }
& $csc /nologo /target:winexe /optimize+ /warn:4 "/win32manifest:$PSScriptRoot\app.manifest" $icon "/out:$Out" /r:System.Windows.Forms.dll /r:System.Drawing.dll $files
