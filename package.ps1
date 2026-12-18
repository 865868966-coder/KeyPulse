param([string]$Destination=(Join-Path $PSScriptRoot 'release'))
$ErrorActionPreference='Stop'
$outDir=(New-Item -ItemType Directory -Force -Path $Destination).FullName
& (Join-Path $PSScriptRoot 'build.ps1') -Test -Destination $outDir
$checks=(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'obj') -Directory -Filter 'checks-*' | Sort-Object Name -Descending | Select-Object -First 1).FullName
$template=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'guide.html'))
foreach($theme in 'light','dark'){
    $picture=[Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $checks ($theme+'200.png'))))
    $template=$template.Replace(('@@'+$theme.ToUpperInvariant()+'@@'),$picture)
}
$report=[IO.File]::ReadAllText((Join-Path $checks 'KeyPulse-2026-12-14.html'))
$template=$template.Replace('@@REPORT@@',[Net.WebUtility]::HtmlEncode($report))
$guideName=([string]([char]0x4F7F)+[char]0x7528+[char]0x8BF4+[char]0x660E+'.html')
[IO.File]::WriteAllText((Join-Path $outDir $guideName),$template,[Text.UTF8Encoding]::new($false))
$files=@('App.cs','Core.cs','Reports.cs','Input.cs','Updates.cs','UpdatePanel.cs','Tests.cs','Icon.cs','Card.cs','app.manifest','style.css','guide.html','README.md','BUILD.md','LICENSE','.gitignore','dark200.png','light200.png','package.ps1','build.ps1')
$paths=foreach($file in $files){ Join-Path $PSScriptRoot $file }
Compress-Archive -LiteralPath $paths -DestinationPath (Join-Path $outDir 'KeyPulse-Source.zip') -Force
$exe=Join-Path $outDir 'KeyPulse.exe'
$version=[Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$archive=Join-Path $outDir ("KeyPulse-v"+$version+"-win-x64.zip")
Compress-Archive -LiteralPath @($exe,(Join-Path $outDir $guideName),(Join-Path $PSScriptRoot 'LICENSE')) -DestinationPath $archive -Force
Get-FileHash -LiteralPath $archive | Format-List Hash,Path

