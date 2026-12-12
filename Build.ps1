param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath '.\build')) { New-Item -Path '.\build' -ItemType Directory | Out-Null }
    function Invoke-EditorBuild {
        & $compiler /nologo /codepage:65001 /optimize+ /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll @args
        if ($LASTEXITCODE -ne 0) { throw '编译未完成。' }
    }
    Invoke-EditorBuild /target:exe /out:build\IconMaker.exe src\Style.cs tests\IconMaker.cs
    & .\build\IconMaker.exe
    if ($LASTEXITCODE -ne 0) { throw '图标构建失败。' }
    $guiOptions=@('/win32manifest:src\app.manifest', '/win32icon:build\Pukey.ico')
    Invoke-EditorBuild /target:winexe /out:PukeySaveEditor.exe @guiOptions src\*.cs
    if ($Test) {
        Invoke-EditorBuild /target:exe /out:build\EngineTests.exe src\SaveData.cs src\Storage.cs tests\EngineTests.cs tests\SampleSave.cs
        & .\build\EngineTests.exe
        if ($LASTEXITCODE -ne 0) { throw '存档回归测试失败。' }
        Invoke-EditorBuild /target:exe /define:FORM_TESTS /main:Pukey.FormTests /out:build\FormTests.exe @guiOptions src\*.cs tests\FormTests.cs tests\SampleSave.cs
        & .\build\FormTests.exe
        if ($LASTEXITCODE -ne 0) { throw '界面测试失败。' }
    }
    Get-Item -LiteralPath '.\PukeySaveEditor.exe' | Select-Object FullName,Length
}
finally { Pop-Location }
