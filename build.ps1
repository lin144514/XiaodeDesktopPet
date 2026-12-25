param([switch]$StageOnly,[switch]$Package)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu /utf8output /out:Xiaode.next.exe /win32icon:Xiaode.ico /resource:assets/spritesheet-extended.png,xiaode-atlas.png /resource:assets/smooth-atlas.png,xiaode-smooth.png /r:"$fw\WPF\PresentationCore.dll" /r:"$fw\WPF\PresentationFramework.dll" /r:"$fw\WPF\WindowsBase.dll" /r:"$fw\System.Xaml.dll" /r:"$fw\System.Windows.Forms.dll" /r:"$fw\System.Drawing.dll" /r:"$fw\System.Net.Http.dll" /r:"$fw\System.Web.Extensions.dll" /r:"$fw\System.Security.dll" Xiaode.cs Chat.cs Tools.cs Bubble.cs UiPreview.cs Glance.cs Vision.cs VisionApi.cs Motions.cs Actions.cs Care.cs VisionProbe.cs Memory.cs MemoryBook.cs SettingsHub.cs ModelEditor.cs ChatDiagnostics.cs MemoryLocation.cs Observation.cs LiveChat.cs Profiles.cs HotKeys.cs
if($LASTEXITCODE -ne 0){throw '编译失败'}
$p=Start-Process -FilePath "$PSScriptRoot\Xiaode.next.exe" -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
if($p.ExitCode -ne 0){Get-Content -Encoding UTF8 "$PSScriptRoot\self-test.txt";throw '自检失败'}
Get-Content -Encoding UTF8 -LiteralPath "$PSScriptRoot\self-test.txt"


if($Package){
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $dist=Join-Path $PSScriptRoot 'dist'
    [void][IO.Directory]::CreateDirectory($dist)
    $archivePath=Join-Path $dist 'Xiaode-Windows-v1.0.zip'
    $scratch=Join-Path $dist ([IO.Path]::GetRandomFileName())
    $zip=[IO.Compression.ZipFile]::Open($scratch,'Create')
    try{
        foreach($name in @('Xiaode.exe','使用说明.txt')){
            $inputFile=if($name -eq 'Xiaode.exe'){'Xiaode.next.exe'}else{$name}
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot $inputFile),$name)
        }
    }finally{$zip.Dispose()}
    $zip=[IO.Compression.ZipFile]::OpenRead($scratch)
    try{
        if($zip.Entries.Count -ne 2){throw 'Invalid package'}
        foreach($pair in @(@('Xiaode.exe','Xiaode.next.exe'),@('使用说明.txt','使用说明.txt'))){
            $stream=$zip.GetEntry($pair[0]).Open()
            try{if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $pair[1]).Hash){throw 'Package mismatch'}}finally{$stream.Dispose()}
        }
    }finally{$zip.Dispose()}
    Move-Item -LiteralPath $scratch -Destination $archivePath -Force
    Write-Host "Verified $archivePath"
}
if($StageOnly){return}
Move-Item -LiteralPath "$PSScriptRoot\Xiaode.next.exe" -Destination "$PSScriptRoot\Xiaode.exe" -Force -ErrorAction Stop
