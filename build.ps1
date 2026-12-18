param([switch]$Test,[string]$Destination=(Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference='Stop'
$fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fx 'csc.exe'
$outDir=(New-Item -ItemType Directory -Force -Path $Destination).FullName
$build=(New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'obj')).FullName
Push-Location $PSScriptRoot
try {
    & $csc /nologo /codepage:65001 /r:System.Drawing.dll "/out:$build\IconBuild.exe" Icon.cs
    if($LASTEXITCODE){ throw 'Icon compiler failed' }
    & "$build\IconBuild.exe" "$build\KeyPulse.ico"
    if($LASTEXITCODE){ throw 'Icon generation failed' }
    $flags=@('/nologo','/platform:x64','/codepage:65001','/optimize+','/win32manifest:app.manifest',"/win32icon:$build\KeyPulse.ico",'/resource:style.css,style.css','/r:System.Xaml.dll','/r:System.IO.Compression.dll','/r:System.Runtime.Serialization.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
    foreach($assembly in 'WindowsBase','PresentationCore','PresentationFramework') {$flags+="/r:$fx\WPF\$assembly.dll"}
    $sources=@('Core.cs','Card.cs','Reports.cs','App.cs','Input.cs','Updates.cs','UpdatePanel.cs')
    & $csc @flags /target:winexe "/out:$outDir\KeyPulse.exe" @sources
    if($LASTEXITCODE){ throw 'Compilation failed' }
    if($Test){
        & $csc @flags /define:TEST /target:exe /main:KeyPulse.Tests "/out:$build\Check.exe" @sources Tests.cs
        if($LASTEXITCODE){throw 'Test compilation failed'}
        & "$build\Check.exe" "$build" "$outDir\KeyPulse.exe"
        if($LASTEXITCODE){throw 'Tests failed'}
    }
} finally {Pop-Location}
