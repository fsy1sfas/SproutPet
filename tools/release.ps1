# Build and fully test before creating a portable ZIP. Does not publish anything.
param([string]$Destination)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if([string]::IsNullOrWhiteSpace($Destination)){$Destination=Join-Path $root 'bin\release'}
Push-Location $root
$originalFull=$env:SPROUT_FULL
try {
    & .\build.ps1
    $env:SPROUT_FULL='1'
    & .\build.ps1 -Test
    & .\tests\smoke.ps1
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $destinationItem=New-Item -ItemType Directory -Path $Destination -Force
    $target=Join-Path $destinationItem.FullName 'SproutPet-0.2.0-windows-x64.zip'
    if(Test-Path -LiteralPath $target){throw "Use a new output folder. Already exists: $target"}
    $stage=Join-Path $root ('bin\stage-'+[Guid]::NewGuid().ToString('N'))
    $folder=Join-Path $stage 'SproutPet'
    $examples=Join-Path $folder '可编辑工程'
    $licenses=Join-Path $folder '开源许可'
    $null=New-Item -ItemType Directory -Force -Path $examples,$licenses
    Copy-Item -LiteralPath 'bin\SproutPet.exe' -Destination (Join-Path $folder '芽伴桌宠工坊.exe')
    Copy-Item -LiteralPath 'docs\quickstart.txt' -Destination (Join-Path $folder '快速上手.txt')
    Copy-Item -LiteralPath 'LICENSE','THIRD_PARTY.md','assets\U2Net-LICENSE.txt' -Destination $licenses
    $names=@('芽芽','莓莓','小邮差')
    foreach($n in (0..2)) {
        Copy-Item -LiteralPath "bin\test\pet$n.sprout" -Destination (Join-Path $examples ($names[$n]+'.sprout'))
    }
    Copy-Item -LiteralPath 'docs\sheet.png' -Destination (Join-Path $examples '九宫格示例-芽芽.png')
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage,$target,[System.IO.Compression.CompressionLevel]::Optimal,$false,[Text.Encoding]::UTF8)
    Get-FileHash -Algorithm SHA256 -LiteralPath $target
}finally{
    $env:SPROUT_FULL=$originalFull
    Pop-Location
}
