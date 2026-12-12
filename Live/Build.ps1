param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath '.\build')) { New-Item -Path '.\build' -ItemType Directory | Out-Null }
    function Invoke-PukeyLiveCompiler {
        & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /define:LIVE_EDITOR /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll @args
        if ($LASTEXITCODE -ne 0) { throw '实时版编译失败。' }
    }
    Invoke-PukeyLiveCompiler /target:exe /out:build\IconMaker.exe ..\src\Style.cs ..\tests\IconMaker.cs
    & .\build\IconMaker.exe
    if ($LASTEXITCODE -ne 0) { throw '图标构建失败。' }
    $sources=@('/win32manifest:..\src\app.manifest', '/win32icon:build\Pukey.ico', '..\src\Style.cs',
        '..\src\Windows.cs', '..\src\Plan.cs', '..\src\Storage.cs', '..\src\SaveData.cs',
        'Program.cs', 'LiveForm.cs', 'Contract.cs', 'Engine.cs', 'Match.cs')
    Invoke-PukeyLiveCompiler /target:winexe /out:PukeyLive.exe @sources
    if ($Test) {
        Invoke-PukeyLiveCompiler /target:exe /define:LIVE_TESTS /main:Pukey.FormChecks /out:build\FormChecks.exe @sources tests\FormChecks.cs
        & .\build\FormChecks.exe
        if ($LASTEXITCODE -ne 0) { throw '界面测试失败。' }
        Invoke-PukeyLiveCompiler /target:exe /define:LIVE_TESTS /main:Pukey.LockChecks /out:build\LockChecks.exe @sources tests\LockChecks.cs ..\tests\SampleSave.cs
        & .\build\LockChecks.exe
        if ($LASTEXITCODE -ne 0) { throw '数值锁定测试失败。' }
    }
    Get-Item -LiteralPath '.\PukeyLive.exe' | Select-Object FullName,Length
}
finally { Pop-Location }
