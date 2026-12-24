#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Builds, instruments, and runs ONE CanvasNet fuzz target (SharpFuzz + libFuzzer), or replays the corpora.

.DESCRIPTION
    Run 'pwsh ./fuzz/run.ps1 -Help' for the usage. The workflow, the targets, the guardrails, and the triage of a
    finding are described in fuzz/README.md. The script works from any directory.

    Fuzz mode steps: (1) restore the pinned 'sharpfuzz' tool; (2) publish the harness to fuzz/bin/plain with
    -p:TargetFrameworks=net10.0 (mandatory: the CanvasNet projects multi-target net10.0 and net11.0, and a machine
    without the .NET 11 SDK cannot restore them otherwise); (3) copy it to fuzz/bin/instrumented and instrument every
    library except the harness itself, SharpFuzz, dnlib and the System.* assemblies (the assembly with the libFuzzer
    loop must never be instrumented); (4) download the pinned libfuzzer-dotnet release into fuzz/.tools and verify its
    SHA-256; (5) run libFuzzer on the target with a working corpus under fuzz/work/corpus/<target> that starts from
    the committed seeds in fuzz/corpus/<target>, under the guardrails below; (6) report every crash artifact with the
    command that replays it.

    GUARDRAILS (strict, because the machine that runs this is often shared by many agents and builds):
      - ONE target per run. Fuzz mode refuses 'All'. Run targets one after the other, never side by side.
      - libFuzzer runs with -jobs=1 -workers=1 (one fuzzing process, one worker), -rss_limit_mb=2048, -timeout=10
        seconds per input, and -max_total_time (default 180 seconds).
      - Windows: the process is set to Idle priority with ProcessorAffinity = 1 (one core) before the driver starts,
        so the driver and the target process it starts inherit both. Linux and WSL: the driver runs under
        'nice -n 19 taskset -c 0'.
      - The managed heap of the target is capped (DOTNET_GCHeapHardLimit, 1.5 GiB), so a runaway allocation is an
        exception (a crash artifact) instead of a stalled machine.
      - Never run it while a build or a test run is in progress. The script builds first and fuzzes afterwards, in
        sequence; it only warns when it sees another build.
    -Unthrottled lifts the priority and the one-core limit. It exists for the scheduled workflow, which owns its
    runner; never use it on a shared machine.
#>
[CmdletBinding()]
param(
    [string]$Target,
    [Alias('Duration')]
    [int]$MaxTotalTime = 180,
    [ValidateSet('Fuzz', 'Replay', 'Build', 'List')]
    [string]$Mode = 'Fuzz',
    [int]$MaxLen = 0,
    [string]$WorkDir,
    [string]$LibFuzzerPath,
    [string[]]$Instrument,
    [switch]$NoBuild,
    [switch]$Unthrottled,
    [switch]$Help
)

$ErrorActionPreference = 'Stop'

# The libFuzzer driver release that is downloaded; the assets are verified against these SHA-256 hashes
$LibFuzzerTag = 'v2025.05.02.0904'
$LibFuzzerAssets = @{
    Linux   = @{ Name = 'libfuzzer-dotnet-ubuntu'; Sha256 = 'C2C2A90D94C409A4AF339A0D4F244E0442C5A5D249BE0F1252BA07871F285958' }
    Windows = @{ Name = 'libfuzzer-dotnet-windows.exe'; Sha256 = '17AF5B3F6FF4D2C57B44B9A35C13051B570EB66F0557D00015DF3832709050BF' }
}

# The libFuzzer limits (the guardrails): one process, one worker, an input is a hang after 10 seconds, the driver stops
# at 2 GiB, and the .NET heap of the target is capped so a runaway allocation is an exception instead of a stalled machine
$HangTimeoutSeconds = 10
$RssLimitMb = 2048
$HeapHardLimit = '0x60000000'

# The assemblies of the publish folder that may fail to instrument because they hold no instrumentable IL (for example a
# resource-only or ready-to-run image); every other assembly that is not under test must instrument too. Empty today.
$NotInstrumentable = @()

# The longest input per target, in bytes; the seeds of every target are shorter
$MaxLenByTarget = @{ codecs = 65536; svg = 65536; office = 262144; fonts = 393216; pdf = 131072; tex = 4096 }

function Show-Usage {
    @'
run.ps1 - build, instrument, and run ONE CanvasNet fuzz target (SharpFuzz + libFuzzer).

  -Target <name>        The fuzz target: codecs svg office fonts pdf tex (-Mode List prints them). Required for Fuzz mode,
                        which runs ONE target per call; Replay mode also accepts All.
  -Mode <mode>          Fuzz (default): fuzz with libFuzzer, then report crash artifacts.
                        Replay: run the committed seeds and any saved crashes once, with no fuzzer (any OS).
                        Build: only build and instrument the harness.   List: print the target names.
  -MaxTotalTime <sec>   Fuzzing time (libFuzzer -max_total_time), default 180. Alias: -Duration.
  -MaxLen <bytes>       Override the longest input (default per target: 64 KiB, office 256 KiB, fonts 384 KiB, pdf 128 KiB, tex 4 KiB).
  -WorkDir <folder>     Working corpus, crash artifacts, and log (default fuzz/work).
  -LibFuzzerPath <exe>  Use this libfuzzer-dotnet instead of downloading the pinned release.
  -Instrument <dlls>    File names to instrument instead of every library (for example DemaConsulting.CanvasNet.dll).
  -NoBuild              Reuse the existing fuzz/bin/plain and fuzz/bin/instrumented.
  -Unthrottled          CI only: do not lower the priority or limit the run to one core. Never on a shared machine.
  -Help                 Print this text and exit 0.

GUARDRAILS (always on; this machine is shared): one target per run; libFuzzer -jobs=1 -workers=1 -rss_limit_mb=2048
-timeout=10; Idle priority and ProcessorAffinity=1 on Windows, 'nice -n 19 taskset -c 0' on Linux and WSL; the .NET heap
of the target capped at 1.5 GiB. Never run it at the same time as a build or a test run.

Exit code 0: no crash; 1: a crash, hang, or out-of-memory artifact was saved or the run failed.
Examples:
  pwsh ./fuzz/run.ps1 -Mode Replay -Target All
  pwsh ./fuzz/run.ps1 -Target svg -MaxTotalTime 30
  pwsh ./fuzz/run.ps1 -Mode Build
See fuzz/README.md for the approach, the triage of a finding, and the manual commands.
'@ | Write-Host
}

if ($Help) {
    Show-Usage
    exit 0
}

$FuzzRoot = $PSScriptRoot
$RepoRoot = Split-Path $FuzzRoot -Parent
$Project = Join-Path $FuzzRoot 'DemaConsulting.CanvasNet.Fuzz/DemaConsulting.CanvasNet.Fuzz.csproj'
$AssemblyFile = 'DemaConsulting.CanvasNet.Fuzz.dll'
$OutPlain = Join-Path $FuzzRoot 'bin/plain'
$OutInstrumented = Join-Path $FuzzRoot 'bin/instrumented'
$ToolsDir = Join-Path $FuzzRoot '.tools'
$CorpusDir = Join-Path $FuzzRoot 'corpus'
$DictDir = Join-Path $FuzzRoot 'dict'
if (-not $WorkDir) { $WorkDir = Join-Path $FuzzRoot 'work' }
$WorkDir = [System.IO.Path]::GetFullPath($WorkDir)

function Invoke-Checked {
    # Runs a native command and stops the script when it fails
    param([string]$What, [scriptblock]$Command)
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$What failed with exit code $LASTEXITCODE" }
}

function Build-Harness {
    # Publishes the harness, and for fuzzing also an instrumented copy; the property is needed on an SDK-10-only machine
    param([bool]$WithInstrumentation)

    Write-Host "Building the fuzz harness (net10.0)..."
    Remove-Item $OutPlain -Recurse -Force -ErrorAction SilentlyContinue
    Invoke-Checked 'dotnet publish' { dotnet publish $Project -c Release -p:TargetFrameworks=net10.0 -o $OutPlain --nologo -v quiet }
    if (-not $WithInstrumentation) { return }

    Write-Host "Instrumenting the libraries under test..."
    Push-Location $RepoRoot
    try {
        Invoke-Checked 'dotnet tool restore' { dotnet tool restore | Out-Null }
        Remove-Item $OutInstrumented -Recurse -Force -ErrorAction SilentlyContinue
        Copy-Item $OutPlain $OutInstrumented -Recurse

        # Never instrument the entry assembly (it holds the libFuzzer loop: instrumenting it crashes the process at
        # start-up), SharpFuzz itself, dnlib, or the framework
        $excluded = @($AssemblyFile, 'dnlib.dll', 'SharpFuzz.CommandLine.dll', 'SharpFuzz.Common.dll', 'SharpFuzz.dll')
        $candidates = Get-ChildItem $OutInstrumented -File -Filter '*.dll' |
            Where-Object { $_.Name -notin $excluded -and $_.Name -notlike 'System.*' -and $_.Name -notlike 'Microsoft.*' }
        if ($Instrument) { $candidates = $candidates | Where-Object { $_.Name -in $Instrument } }

        $names = $candidates | ForEach-Object { $_.Name }
        if ($names -notcontains 'DemaConsulting.CanvasNet.dll') { throw 'DemaConsulting.CanvasNet.dll is not among the libraries to instrument' }
        $results = $candidates | ForEach-Object {
            dotnet sharpfuzz $_.FullName *> $null
            [pscustomobject]@{ Name = $_.Name; Exit = $LASTEXITCODE }
        }
        $failed = @($results | Where-Object { $_.Exit -ne 0 } | ForEach-Object { $_.Name })
        Write-Host "Instrumented $(@($results).Count - $failed.Count) assemblies."

        # A fuzz run over code that reports no coverage is blind, so a failure to instrument an assembly under test stops
        # the run. Only an assembly that is expected to have no instrumentable IL may fail; the allow-list is explicit.
        $required = $failed | Where-Object { $_ -like 'DemaConsulting.CanvasNet*.dll' -or $_ -like 'DemaConsulting.PdfKit*.dll' }
        if ($required) { throw "These assemblies under test could not be instrumented: $($required -join ', ')" }
        $unexpected = $failed | Where-Object { $_ -notin $NotInstrumentable }
        if ($unexpected) { throw "These assemblies could not be instrumented and are not on the allow-list (`$NotInstrumentable in fuzz/run.ps1): $($unexpected -join ', ')" }
        if ($failed) { Write-Host "Not instrumentable (allow-listed, no IL to cover): $($failed -join ', ')" }
    }
    finally {
        Pop-Location
    }
}

function Get-TargetNames {
    # Asks the built harness for its target names
    $names = & dotnet (Join-Path $OutPlain $AssemblyFile) list
    if ($LASTEXITCODE -ne 0) { throw 'The harness could not list its targets' }
    return @($names)
}

function Get-LibFuzzer {
    # Returns the path of libfuzzer-dotnet: the given one, or the pinned release downloaded and verified
    if ($LibFuzzerPath) { return $LibFuzzerPath }

    $asset = if ($IsWindows) { $LibFuzzerAssets.Windows } elseif ($IsLinux) { $LibFuzzerAssets.Linux } else { throw 'Fuzz mode runs on Linux and Windows only; use -Mode Replay on this platform' }
    $path = Join-Path $ToolsDir $asset.Name
    $valid = (Test-Path $path) -and ((Get-FileHash $path -Algorithm SHA256).Hash -eq $asset.Sha256)
    if (-not $valid) {
        Write-Host "Downloading $($asset.Name) $LibFuzzerTag..."
        New-Item -ItemType Directory -Force $ToolsDir | Out-Null
        Invoke-WebRequest "https://github.com/Metalnem/libfuzzer-dotnet/releases/download/$LibFuzzerTag/$($asset.Name)" -OutFile $path
        $actual = (Get-FileHash $path -Algorithm SHA256).Hash
        if ($actual -ne $asset.Sha256) {
            Remove-Item $path -Force
            throw "The downloaded $($asset.Name) has SHA-256 $actual, expected $($asset.Sha256)"
        }
    }

    if ($IsLinux) { chmod +x $path }
    return $path
}

function Test-OtherBuildRunning {
    # Best effort: another build or test run on this machine competes with the fuzzer for the one core it is given
    try {
        $busy = Get-Process -Name 'MSBuild', 'msbuild', 'csc', 'cl' -ErrorAction SilentlyContinue
        if ($busy) { Write-Warning "MSBuild or a compiler process exists ($(($busy | Select-Object -ExpandProperty Name -Unique) -join ', ')); if a build is really running, stop the fuzzer: fuzzing and building should not overlap." }
    }
    catch {
        Write-Verbose "The build check was skipped: $($_.Exception.Message)"
    }
}

function Set-Guardrails {
    # Windows: Idle priority and one core for this process; the driver and the target process it starts inherit both.
    # Linux: nothing to do here, the driver is started under nice and taskset (see Invoke-Fuzz).
    if ($Unthrottled) {
        Write-Host 'Guardrails: -Unthrottled (priority and affinity are not limited; CI runners only).'
        return
    }

    if ($IsWindows) {
        $self = [System.Diagnostics.Process]::GetCurrentProcess()
        $self.PriorityClass = [System.Diagnostics.ProcessPriorityClass]::Idle
        $self.ProcessorAffinity = [IntPtr]1
        Write-Host "Guardrails: Idle priority, ProcessorAffinity=$($self.ProcessorAffinity) (one core), inherited by the driver and the target."
    }
    else {
        Write-Host "Guardrails: 'nice -n 19 taskset -c 0'."
    }
}

function Get-CrashArtifacts {
    # The files libFuzzer saved during this run for a crash, a leak, an out-of-memory input, and a hang; the files of an
    # earlier run stay in the folder and are not a result of this one
    param([string]$Folder, [datetime]$Since)
    if (-not (Test-Path $Folder)) { return @() }
    return @(Get-ChildItem $Folder -File | Where-Object { $_.Name -match '^(crash|leak|oom|timeout)-' -and $_.LastWriteTime -ge $Since })
}

function Invoke-Replay {
    # Replays the committed seeds and any saved crashes of a target with the plain harness; returns the exit code
    param([string]$Name)
    # The committed seeds (including the regression seeds of fixed findings), the committed open findings
    # (fuzz/crashes/<target>, which still fail until they are fixed), and the crashes of the last fuzz run
    $inputs = @((Join-Path $CorpusDir $Name))
    foreach ($folder in @((Join-Path $FuzzRoot "crashes/$Name"), (Join-Path $WorkDir "crashes/$Name"))) {
        if (Test-Path $folder) { $inputs += $folder }
    }
    & dotnet (Join-Path $OutPlain $AssemblyFile) replay $Name @inputs | Out-Host
    return $LASTEXITCODE
}

function Invoke-Fuzz {
    # Fuzzes one target with libFuzzer; returns an object with the exit code, the log path, and the crash artifacts
    param([string]$Name, [string]$LibFuzzer)

    $workCorpus = Join-Path $WorkDir "corpus/$Name"
    $crashes = Join-Path $WorkDir "crashes/$Name"
    $log = Join-Path $WorkDir "$Name.log"
    New-Item -ItemType Directory -Force $workCorpus, $crashes | Out-Null
    Copy-Item (Join-Path $CorpusDir $Name '*') $workCorpus -Force

    $length = if ($MaxLen -gt 0) { $MaxLen } else { $MaxLenByTarget[$Name] }
    $arguments = @(
        '-jobs=1', '-workers=1',
        "-max_total_time=$MaxTotalTime", "-timeout=$HangTimeoutSeconds", "-rss_limit_mb=$RssLimitMb", "-max_len=$length",
        "-artifact_prefix=$crashes$([System.IO.Path]::DirectorySeparatorChar)")
    $dictionary = Join-Path $DictDir "$Name.dict"
    if (Test-Path $dictionary) { $arguments += "-dict=$dictionary" }
    $arguments += @('--target_path=dotnet', "--target_arg=$(Join-Path $OutInstrumented $AssemblyFile)", $workCorpus, (Join-Path $CorpusDir $Name))

    # On Linux the limits are the command prefix; on Windows they were set on this process by Set-Guardrails
    $command = @($LibFuzzer)
    if ($IsLinux -and -not $Unthrottled) { $command = @('nice', '-n', '19', 'taskset', '-c', '0', $LibFuzzer) }

    Write-Host "Fuzzing target '$Name' for $MaxTotalTime s (max input $length bytes; one job, one worker; timeout $HangTimeoutSeconds s; rss limit $RssLimitMb MB)..."
    $started = (Get-Date).AddSeconds(-1)
    $env:CANVASNET_FUZZ_TARGET = $Name
    $env:DOTNET_GCHeapHardLimit = $HeapHardLimit
    $env:DOTNET_gcConcurrent = '0'

    # libFuzzer in jobs mode writes its job log (fuzz-0.log) to the current folder, so work in the work folder
    Push-Location $WorkDir
    $invocation = @($command | Select-Object -Skip 1) + $arguments
    try {
        & $command[0] @invocation 2>&1 | Tee-Object -FilePath $log | ForEach-Object { if ($_ -match 'pulse|DONE|ERROR|crash|timeout|oom|Test unit written') { Write-Host $_ } }
        $exit = $LASTEXITCODE
    }
    finally {
        Pop-Location
        Remove-Item Env:CANVASNET_FUZZ_TARGET, Env:DOTNET_GCHeapHardLimit, Env:DOTNET_gcConcurrent -ErrorAction SilentlyContinue
    }

    return [pscustomobject]@{ Name = $Name; Exit = $exit; Log = $log; Crashes = Get-CrashArtifacts $crashes $started }
}

function Write-Summary {
    # Writes the outcome of the fuzz run to the console and, in GitHub Actions, to the step summary
    param($Result)
    $lines = @('| Target | Executions | Coverage | Crashes |', '| :--- | ---: | :--- | ---: |')
    $last = Get-Content $Result.Log | Where-Object { $_ -match '^#\d+' } | Select-Object -Last 1
    $executions = if ($last -match '^#(\d+)') { $Matches[1] } else { 'n/a' }
    $coverage = if ($last -match '(cov: \d+ ft: \d+)') { $Matches[1] } else { 'n/a' }
    $lines += "| $($Result.Name) | $executions | $coverage | $(@($Result.Crashes).Count) |"
    $lines | ForEach-Object { Write-Host $_ }
    if ($env:GITHUB_STEP_SUMMARY) { $lines | Add-Content $env:GITHUB_STEP_SUMMARY }
}

# --- main ---

if ($MaxTotalTime -lt 1) { Write-Host 'Error: -MaxTotalTime must be at least 1 second.'; Show-Usage; exit 1 }
if ($Mode -eq 'Fuzz' -and -not $Target) { Write-Host 'Error: -Target is required: Fuzz mode runs one target per call.'; Show-Usage; exit 1 }
if ($Mode -eq 'Fuzz' -and $Target -eq 'All') { Write-Host "Error: Fuzz mode runs ONE target per call (this machine is shared); run the targets one after the other."; Show-Usage; exit 1 }
if ($IsLinux -and $FuzzRoot.StartsWith('/mnt/')) {
    Write-Warning 'The repository is on a Windows drive mounted into WSL; builds and fuzzing are very slow there. Clone it on the WSL file system.'
}

if (-not $NoBuild) { Build-Harness -WithInstrumentation ($Mode -in 'Fuzz', 'Build') }
if (-not (Test-Path (Join-Path $OutPlain $AssemblyFile))) { throw "The harness is not built: run without -NoBuild (expected $OutPlain)" }

$known = Get-TargetNames
if ($Mode -eq 'List') {
    $known | Write-Host
    exit 0
}

if ($Mode -eq 'Build') {
    Write-Host "Built: $OutPlain and $OutInstrumented"
    exit 0
}

$targets = @(if ($Target -eq 'All') { $known } else { $Target })
$unknown = $targets | Where-Object { $_ -notin $known }
if ($unknown) { Write-Host "Error: unknown target '$($unknown -join ', ')'. Known: $($known -join ', ')"; Show-Usage; exit 1 }

if ($Mode -eq 'Replay') {
    $codes = $targets | ForEach-Object { Invoke-Replay $_ }
    exit $(if ($codes | Where-Object { $_ -ne 0 }) { 1 } else { 0 })
}

$libFuzzer = Get-LibFuzzer
if (-not (Test-Path (Join-Path $OutInstrumented $AssemblyFile))) {
    throw "The instrumented harness is not built: run without -NoBuild (expected $OutInstrumented)"
}

New-Item -ItemType Directory -Force $WorkDir | Out-Null
Test-OtherBuildRunning
Set-Guardrails
$result = Invoke-Fuzz $targets[0] $libFuzzer
Write-Summary $result

$crashed = @($result.Crashes).Count -gt 0 -or $result.Exit -ne 0
if ($crashed) {
    Write-Host "Target '$($result.Name)' failed (libFuzzer exit code $($result.Exit)); log: $($result.Log)"
    $result.Crashes | ForEach-Object {
        Write-Host "  artifact: $($_.FullName)"
        Write-Host "  replay:   dotnet $(Join-Path $OutPlain $AssemblyFile) replay $($result.Name) $($_.FullName)"
    }
}
exit $(if ($crashed) { 1 } else { 0 })
