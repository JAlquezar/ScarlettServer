# SPDX-License-Identifier: Apache-2.0
# Arranca ESX y QBCore, cada uno por su lado y sin cambiarles nada, con un servidor de verdad y dos clientes de verdad sobre un juego inventado,
# y escribe que funciona y que no: un informe por cada marco, el recorrido de rol y la matriz.
#   .\frameworks.ps1 -Out D:\informe            los repositorios se leen de ..\..\..\_src
#   .\frameworks.ps1 -Out D:\informe -Get       y los que falten se descargan ahi, en el commit de frameworks.json
#   .\frameworks.ps1 -Out D:\informe -Install   el servidor empieza vacio y los instala el mismo con su orden, desde GitHub
#   .\frameworks.ps1 -Out D:\informe -Libraries D:\ox   ademas, ESX con ox_lib, ox_inventory, ox_target y pma-voice originales: libraries.json dice cuales.
#                                                        Con -Get se descargan en esa carpeta los que falten
# Las copias se hacen en una carpeta temporal que se borra al acabar, con su propia base de datos. La web de los recursos va apagada.
# Necesita ScarlettLauncher al lado de ScarlettServer y su plugins\scarlett_script.dll. Tarda unos dos minutos.
param([Parameter(Mandatory)][string]$Out, [string]$Source, [switch]$Get, [switch]$Install, [string]$Language = 'en', [string]$Log, [string]$Libraries)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$server = (Resolve-Path (Join-Path $here '..\..')).Path
$launcher = Join-Path $server '..\ScarlettLauncher'
if (-not (Test-Path $launcher)) { throw "ScarlettLauncher was not found next to ScarlettServer: $launcher" }
if (-not $Source) { $Source = Join-Path $server '..\_src' }
$sets = (Get-Content (Join-Path $here 'frameworks.json') -Raw -Encoding UTF8 | ConvertFrom-Json).sets
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($vs)) { throw 'MSVC C++ x64 toolset not found.' }
$native = Join-Path $launcher 'native\ScarlettNet'
$env:SCARLETT_PLUGINS = (Resolve-Path (Join-Path $launcher 'plugins')).Path
New-Item -ItemType Directory -Path $Out -Force | Out-Null
$Out = (Resolve-Path $Out).Path
if ($Log) { New-Item -ItemType Directory -Path $Log -Force | Out-Null; $env:SCARLETT_BENCH_LOG = (Resolve-Path $Log).Path }
$work = Join-Path $env:TEMP ('scarlett_frameworks_' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $work | Out-Null
$failed = @()
try {
    foreach ($set in $sets) {
        foreach ($r in $set.repositories) {
            $from = Join-Path $Source $r.at
            if (-not (Test-Path $from)) {
                if (-not $Get) { throw "$from is not there. With -Get it is downloaded from $($r.url)" }
                & git clone --quiet $r.url $from
                if ($LASTEXITCODE -ne 0) { throw "git clone $($r.url)" }
                & git -C $from checkout --quiet $r.commit
                if ($LASTEXITCODE -ne 0) { throw "git checkout $($r.commit)" }
            }
            $is = & git -C $from rev-parse HEAD
            if ($is -ne $r.commit) { Write-Host "-- $($r.at) is at $is, and the one that was tried is $($r.commit)" }
            $to = Join-Path (Join-Path $work $set.name) $r.into
            & robocopy $from $to /E /XD .git .github node_modules /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw "$from was not copied" }
        }
    }
    if ($Libraries) {
        $more = Get-Content (Join-Path $here 'libraries.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        $to = Join-Path $work $more.name
        & robocopy (Join-Path $work $more.over) $to /E /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "$($more.over) was not copied" }
        foreach ($gone in $more.instead) { Remove-Item -LiteralPath (Join-Path $to $gone) -Recurse -Force }
        New-Item -ItemType Directory -Path $Libraries -Force | Out-Null
        foreach ($l in $more.libraries) {
            $from = Join-Path $Libraries $l.id
            if ($l.git) {
                if (-not (Test-Path $from)) {
                    if (-not $Get) { throw "$from is not there. With -Get it is downloaded from $($l.git)" }
                    & git clone --quiet $l.git $from
                    if ($LASTEXITCODE -ne 0) { throw "git clone $($l.git)" }
                    & git -C $from checkout --quiet $l.commit
                    if ($LASTEXITCODE -ne 0) { throw "git checkout $($l.commit)" }
                }
                & robocopy $from "$to\[libraries]\$($l.id)" /E /XD .git .github node_modules /NFL /NDL /NJH /NJS /NP | Out-Null
                if ($LASTEXITCODE -ge 8) { throw "$from was not copied" }
                continue
            }
            if (-not (Test-Path "$from.zip")) {
                if (-not $Get) { throw "$from.zip is not there. With -Get it is downloaded from $($l.zip)" }
                Invoke-WebRequest -UseBasicParsing $l.zip -OutFile "$from.zip"
            }
            if ((Get-FileHash -LiteralPath "$from.zip" -Algorithm SHA256).Hash -ne $l.sha256) { throw "$from.zip is not the one of libraries.json" }
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            [IO.Compression.ZipFile]::ExtractToDirectory("$from.zip", "$to\[libraries]")
        }
        $sets = @($sets) + $more
    }
    & cmd.exe /c "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && cl.exe /nologo /O2 /EHsc /MT /W4 /std:c++17 /bigobj /Fo`"$work\\`" /Fe`"$work\client.exe`" `"$native\interop_resources.cpp`" ws2_32.lib bcrypt.lib winmm.lib winhttp.lib user32.lib" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "cl.exe exited with code $LASTEXITCODE" }
    & dotnet build (Join-Path $server 'tests\InteropHost') -c Release --nologo -v q -o "$work\host" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The server host did not build.' }
    & dotnet build (Join-Path $server 'src\ScarlettServer.Headless') -c Release --nologo -v q -o "$work\server" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The server did not build.' }
    Copy-Item (Join-Path $env:SCARLETT_PLUGINS 'scarlett_script.dll') "$work\host"

    # Los dos recorridos y los dos informes van a la vez: cada uno tiene su servidor, su puerto y su base de datos.
    $running = foreach ($set in $sets) {
        $folder = Join-Path $work $set.name
        New-Item -ItemType Directory -Path "$work\run_$($set.kind)" | Out-Null
        # El [kind] de Windows PowerShell: las carpetas llevan corchetes, y por eso van entre comillas y no como patron.
        $a = Start-Process dotnet -PassThru -NoNewWindow -RedirectStandardOutput "$work\analyze_$($set.kind).txt" -ArgumentList "`"$work\server\ScarlettServer.Headless.dll`" --analyze `"$folder`" --report `"$Out\$($set.name).md`" --language es"
        $b = Start-Process dotnet -PassThru -NoNewWindow -RedirectStandardOutput "$Out\$($set.name).txt" -ArgumentList "`"$work\host\InteropHost.dll`" story `"$work\client.exe`" `"$work\run_$($set.kind)`" `"$Out\$($set.name).json`" $($set.kind) `"$(if ($Install) { 'install' } else { $folder })`" $Language"
        $null = $a.Handle; $null = $b.Handle
        @{ Name = "$($set.name): analysis"; Process = $a }
        @{ Name = "$($set.name): story"; Process = $b }
    }
    foreach ($r in $running) {
        if (-not $r.Process.WaitForExit(480000)) { $r.Process.Kill(); $failed += "$($r.Name) took too long" }
        elseif ($r.Process.ExitCode -ne 0) { $failed += "$($r.Name) ended with $($r.Process.ExitCode)" }
    }
    foreach ($set in $sets) { "== $($set.name)"; Get-Content "$Out\$($set.name).txt" }
    $arguments = @((Join-Path $here 'matrix.py'), '--out', "$Out\MATRIZ.md", '--check')
    foreach ($set in $sets) { $arguments += '--resources', (Join-Path $work $set.name), '--story', "$Out\$($set.name).json" }
    & python @arguments
    if ($LASTEXITCODE -ne 0) { $failed += 'the matrix has something without a reason' }
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
if ($failed) { $failed | ForEach-Object { Write-Host "!! $_" }; exit 1 }
Write-Host "Everything is in $Out"
