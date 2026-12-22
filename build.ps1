param([switch]$Test, [switch]$Run)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fw = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $compiler = if (Test-Path -LiteralPath $vswhere) {
        & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
    }
    if (!$compiler) { $compiler = (Get-Command csc.exe -ErrorAction Stop).Source }
    $metadata = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata'
    $winmd = Get-ChildItem -LiteralPath $metadata -Directory | Where-Object { $_.Name -match '^\d+\.' -and (Test-Path "$($_.FullName)\Windows.winmd") } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (!$winmd) { throw 'Install the Windows 10 / 11 SDK (19041 or newer).' }
    $common = @('/nologo','/noconfig','/nostdlib+','/optimize+','/platform:x64','/langversion:7.3','/deterministic+','/utf8output','/codepage:65001','/win32manifest:src\App.manifest')
    foreach ($lib in @('mscorlib','System','System.Core','System.IO.Compression','System.Web.Extensions','System.Xml','System.Drawing','System.Windows.Forms','System.Xaml','System.Net.Http','System.Security','System.Runtime.Serialization','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework')) {
        $common += "/r:$fw\$lib.dll"
    }
    $common += @('/resource:LICENSE,License','src\Core.cs','src\PetView.cs','src\DesktopPet.cs')
    $null=New-Item -ItemType Directory -Path bin -Force
    $icon=@('/win32icon:assets\app.ico')
    & $compiler @common @icon /target:winexe /out:bin\Player.exe /define:PLAYER src\Player.cs
    if ($LASTEXITCODE) { throw "Player build failed ($LASTEXITCODE)" }
    $editor=@("/r:$($winmd.FullName)\Windows.winmd","/r:$fw\System.Runtime.WindowsRuntime.dll","/r:$fw\System.Runtime.dll","/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll",
        '/resource:bin\Player.exe,Player','/resource:assets\u2netp.onnx,Model','/resource:assets\U2Net-LICENSE.txt,ModelLicense','/resource:src\Editor.xaml,Layout')
    foreach ($item in (Get-ChildItem 'assets' -Filter '*.png' -File | Sort-Object Name)) { $editor+="/resource:$($item.FullName),$($item.Name)" }
    $editor += @('src\Artwork.cs','src\Cutout.cs','src\Editor.cs','src\Dialogs.cs','src\ImageApi.cs','src\Export.cs','src\Samples.cs','src\Studio.cs','src\Share.cs','src\Spots.cs')
    if ($Test) {
        & $compiler @common @icon @editor /target:exe /define:QA /main:SproutPet.Tests /out:bin\Check.exe tests\Tests.cs
        if ($LASTEXITCODE) { throw "Test build failed ($LASTEXITCODE)" }
        & '.\bin\Check.exe'
        if ($LASTEXITCODE) { throw "Test failed ($LASTEXITCODE)" }
    } else {
        & $compiler @common @icon @editor /target:winexe /out:bin\SproutPet.exe
        if ($LASTEXITCODE) { throw "Editor build failed ($LASTEXITCODE)" }
        Get-Item '.\bin\SproutPet.exe' | Select-Object FullName,Length
        if ($Run) { Start-Process -FilePath (Resolve-Path '.\bin\SproutPet.exe').Path }
    }
} finally { Pop-Location }
