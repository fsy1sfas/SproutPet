# Start only the local test executables produced by build.ps1 -Test.
# No global input or screen capture. Only inspect windows belonging to those children.
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
if (-not ('SproutPet.Smoke' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
namespace SproutPet {
public static class Smoke {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int L,T,R,B; }
    delegate bool Handler(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Handler callback,IntPtr p);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr handle,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr handle,StringBuilder s,int max);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect bounds);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern bool PostMessage(IntPtr h,int message,IntPtr a,IntPtr b);
    public static IntPtr Find(int target,string token) {
        IntPtr found=IntPtr.Zero;
        EnumWindows((h,l)=>{
            int pid;GetWindowThreadProcessId(h,out pid);
            if(pid!=target)return true;
            var s=new StringBuilder(256);GetWindowText(h,s,256);
            if(!s.ToString().Contains(token))return true;
            found=h;return false;
        },IntPtr.Zero);
        return found;
    }
}
}
"@
}
function Test-SproutPetWindow([string]$Path,[string]$Caption,[bool]$Player,[string]$Argument='') {
    $params=@{FilePath=(Resolve-Path -LiteralPath $Path).Path;PassThru=$true;WindowStyle='Hidden'}
    if($Argument){$params.ArgumentList=@('"'+(Resolve-Path -LiteralPath $Argument).Path+'"')}
    $child=Start-Process @params
    try {
        $limit=[DateTime]::UtcNow.AddSeconds(10)
        do {
            Start-Sleep -Milliseconds 90
            $wnd=[SproutPet.Smoke]::Find($child.Id,$Caption)
        } until ($wnd -ne [IntPtr]::Zero -or $child.HasExited -or [DateTime]::UtcNow -ge $limit)
        if($wnd -eq [IntPtr]::Zero){ throw "No expected window in $path" }
        Start-Sleep -Milliseconds 420
        $rect=[SproutPet.Smoke+Rect]::new()
        $null=[SproutPet.Smoke]::GetWindowRect($wnd,[ref]$rect)
        $flags=[SproutPet.Smoke]::GetWindowLong($wnd,-20)
        if($Player -and !($flags -band 0x80000)) {throw "No layered desktop window in $path"}
        if($Player -and !($flags -band 0x80)) {throw "No tray tool window in $path"}
        if($rect.R-$rect.L -lt 120) {throw "Invalid size in $path"}
        $child.Refresh()
        $visible=[SproutPet.Smoke]::IsWindowVisible($wnd)
        "OK {0} | visible={1} | {2}x{3} | memory={4:n1} MB | transparent={5}" -f $path,$visible,($rect.R-$rect.L),($rect.B-$rect.T),($child.WorkingSet64/1MB),[bool]($flags -band 0x80000)
        if(![SproutPet.Smoke]::PostMessage($wnd,16,[IntPtr]::Zero,[IntPtr]::Zero)){throw "Close failed $Path"}
        if(!$child.WaitForExit(6000) -or $child.ExitCode -ne 0){throw "Abnormal exit $Path"}
    } finally {
        if(!$child.HasExited){$child.Kill();$child.WaitForExit()}
        $child.Dispose()
    }
}
$studio=[string]([char]0x5de5)+[char]0x574a
$pet=[string]([char]0x684c)+[char]0x5ba0
Test-SproutPetWindow 'bin\SproutPet.exe' $studio $false
Test-SproutPetWindow 'bin\SproutPet.exe' ([string]([char]0x8393)+[char]0x8393) $false 'bin\test\pet1.sprout'
foreach($index in 0..2){Test-SproutPetWindow "bin\test\pet$index.exe" $pet $true}
} finally {Pop-Location}
