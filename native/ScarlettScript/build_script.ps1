param([string]$CopyToDir = "")

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$tp = Join-Path $root 'third_party'
$luaDir = Join-Path $tp 'cfxlua'
$qjsDir = Join-Path $tp 'quickjs'
$outDir = Join-Path $root 'out'
New-Item -ItemType Directory -Force -Path $tp, $outDir | Out-Null

function Ensure-Archive {
    param([string]$Marker, [string]$Url, [string]$DestDir, [string]$Name)
    if (Test-Path $Marker) { return }
    Write-Output "Downloading $Name..."
    $zip = Join-Path $tp "$Name.zip"
    $ex  = Join-Path $tp "_ex_$Name"
    curl.exe -fsSL $Url -o $zip
    if ($LASTEXITCODE -ne 0) { throw "Download failed for $Url" }
    if (Test-Path $ex) { Remove-Item $ex -Recurse -Force }
    Expand-Archive -Path $zip -DestinationPath $ex -Force
    $sub = Get-ChildItem $ex -Directory | Select-Object -First 1
    if (Test-Path $DestDir) { Remove-Item $DestDir -Recurse -Force }
    Move-Item $sub.FullName $DestDir
    Remove-Item $ex, $zip -Recurse -Force
}

Ensure-Archive (Join-Path $luaDir 'lgrit.h') 'https://github.com/citizenfx/lua/archive/60c8150e6fcab40142a42df94e75b2b0d49484c8.zip' $luaDir 'cfxlua'
Ensure-Archive (Join-Path $qjsDir 'quickjs.h') 'https://github.com/quickjs-ng/quickjs/archive/refs/tags/v0.18.0.zip' $qjsDir 'quickjs'

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1
$vcvars = Join-Path $vsPath 'VC\Auxiliary\Build\vcvars64.bat'
if (-not (Test-Path $vcvars)) { throw "vcvars64.bat not found" }

$objDir = Join-Path $env:TEMP ('scarlett_script_obj_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $objDir | Out-Null

$luaSources = Get-ChildItem $luaDir -Filter *.c | Where-Object {
    $_.Name -notin @('lua.c', 'luac.c', 'onelua.c', 'ltests.c', 'liolib.c', 'loslib.c', 'loadlib.c', 'ldblib.c', 'linit.c')
} | Select-Object -ExpandProperty FullName

# The search for patterns in the string library can last for minutes without running one Lua instruction, so no hook can
# stop it. A copy of that file tells the runtime how much it works (scarlett_spend, in resource_vm.cpp).
$bounded = Join-Path $objDir 'lstrlib_bounded.c'
$text = [System.IO.File]::ReadAllText((Join-Path $luaDir 'lstrlib.c')).Replace("`r`n", "`n")
$marks = @(
    @("typedef struct MatchState {`n", "void scarlett_spend(lua_State *L, size_t steps);`n", 'before'),
    @("    int c = uchar(*s);`n", "    scarlett_spend(ms->L, (size_t)(ep - p) >> 2);`n", 'after'),
    @("    int cont = 1;`n", "    scarlett_spend(ms->L, (size_t)(ms->src_end - s) >> 4);`n", 'after'),
    @("  len = ms->capture[l].len;`n", "  scarlett_spend(ms->L, len >> 4);`n", 'after'),
    @("  init: /* using goto's to optimize tail recursion */`n", "  scarlett_spend(ms->L, 1);`n", 'after')
)
foreach ($mark in $marks) {
    if (($text.Length - $text.Replace($mark[0], '').Length) -ne $mark[0].Length) { throw "lstrlib.c is not the expected one: $($mark[0])" }
    $new = if ($mark[2] -eq 'before') { $mark[1] + $mark[0] } else { $mark[0] + $mark[1] }
    $text = $text.Replace($mark[0], $new)
}
[System.IO.File]::WriteAllText($bounded, $text, [System.Text.UTF8Encoding]::new($false))
$luaSources = @($luaSources | Where-Object { (Split-Path $_ -Leaf) -ne 'lstrlib.c' }) + $bounded

$qjsSources = @('dtoa.c', 'libregexp.c', 'libunicode.c', 'quickjs.c') | ForEach-Object { Join-Path $qjsDir $_ }

try {
    $luaFlags = "/I`"$luaDir`" " + '/nologo /c /TC /O2 /MT /W1 /DLUA_C99_MATHLIB /DGRIT_POWER_COMPOUND /DGRIT_POWER_INTABLE /DGRIT_POWER_TABINIT /DGRIT_POWER_SAFENAV /DGRIT_POWER_CCOMMENT /DGRIT_POWER_ANONDO /DGRIT_DEFER /DGRIT_POWER_OITER /DGRIT_COMPAT_IPAIRS /DGRIT_POWER_TCREATE /DGRIT_POWER_TTYPE /D_CRT_SECURE_NO_WARNINGS'
    $qjsFlags = '/nologo /c /TC /std:c11 /experimental:c11atomics /O2 /MT /W1 /DQUICKJS_NG_BUILD /DWIN32_LEAN_AND_MEAN /D_WIN32_WINNT=0x0601 /D_CRT_SECURE_NO_WARNINGS /D_CRT_NONSTDC_NO_DEPRECATE'
    $cppFlags = "/nologo /c /TP /std:c++17 /EHsc /O2 /MT /W3 /I`"$root`" /I`"$luaDir`" /I`"$qjsDir`" /D_CRT_SECURE_NO_WARNINGS"

    $luaArgsFile = Join-Path $objDir 'lua_files.txt'
    $luaQuoted = ($luaSources | ForEach-Object { "`"$_`"" }) -join "`n"
    [System.IO.File]::WriteAllText($luaArgsFile, $luaQuoted, [System.Text.UTF8Encoding]::new($false))

    $qjsQuoted = ($qjsSources | ForEach-Object { "`"$_`"" }) -join ' '
    $cppSources = "`"$root\cfxlua_vm.cpp`" `"$root\quickjs_vm.cpp`" `"$root\resource_vm.cpp`" `"$root\scarlett_script.cpp`""
    $dllOut = Join-Path $outDir 'scarlett_script.dll'

    $batch = @"
call `"$vcvars`" >nul
cl.exe $luaFlags /Fo`"$objDir\\`" `@`"$luaArgsFile`" || exit /b 1
cl.exe $qjsFlags /Fo`"$objDir\\`" $qjsQuoted || exit /b 1
cl.exe $cppFlags /Fo`"$objDir\\`" $cppSources || exit /b 1
link.exe /nologo /DLL /OUT:`"$dllOut`" `"$objDir\*.obj`" || exit /b 1
"@
    $batPath = Join-Path $objDir 'build.bat'
    [System.IO.File]::WriteAllText($batPath, $batch, [System.Text.Encoding]::ASCII)
    & cmd.exe /c "`"$batPath`""
    if ($LASTEXITCODE -ne 0) { throw "scarlett_script.dll build failed ($LASTEXITCODE)" }

    Write-Output "Built $dllOut ($([math]::Round((Get-Item $dllOut).Length / 1KB, 1)) KB)"

    # Mirror into requested target dir or local ScarlettLauncher\plugins if present
    if (-not [string]::IsNullOrWhiteSpace($CopyToDir)) {
        New-Item -ItemType Directory -Force -Path $CopyToDir | Out-Null
        Copy-Item $dllOut (Join-Path $CopyToDir 'scarlett_script.dll') -Force
    }
    $launcherPlugins = Join-Path $root '..\..\..\ScarlettLauncher\plugins'
    if (Test-Path $launcherPlugins) {
        Copy-Item $dllOut (Join-Path $launcherPlugins 'scarlett_script.dll') -Force
    }
}
finally {
    if (Test-Path $objDir) { Remove-Item $objDir -Recurse -Force -ErrorAction SilentlyContinue }
}
