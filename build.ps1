$ErrorActionPreference = 'Stop'
$frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compilerPath = Join-Path $frameworkDir 'csc.exe'
$references = @('System.dll','System.Core.dll','System.Windows.Forms.dll','System.Drawing.dll','System.Web.Extensions.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll','WPF\WindowsBase.dll') | ForEach-Object { '/reference:' + (Join-Path $frameworkDir $_) }
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compilerPath /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /debug- /warnaserror+ /win32manifest:app.manifest /out:Automatic.exe @references Program.cs Power.cs Desktop.cs AppPaths.cs WakeHistory.cs
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    & $compilerPath /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /debug- /warnaserror+ /main:Tests /out:Tests.exe @references Program.cs Power.cs Desktop.cs AppPaths.cs WakeHistory.cs Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & .\Tests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
} finally {
    Pop-Location
}
