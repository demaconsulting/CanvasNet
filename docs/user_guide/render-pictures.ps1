<#
.SYNOPSIS
    Draws the User Guide pictures that PrintMark can only draw as pixels into docs/user_guide/generated/ as PNG files.

.DESCRIPTION
    PrintMark compiles the User Guide and draws almost every example picture itself, as vector graphics, with the
    CanvasNet libraries built into it. A few pictures it can only draw as pixels: the composite drawings whose spliced
    diagrams reset their inherited presentation attributes with the keyword 'initial', and the Mermaid diagram whose
    participants carry a shadow filter. A strict PrintMark build reports such a picture as PM0038 and fails, so the
    guide shows these pictures as the PNG that "canvasnet render" draws from the same source, at the same scale.

    This script draws those PNG files. Run it before compiling the User Guide with PrintMark. The files are build output
    (docs/user_guide/generated/ is never committed).

    The tool is "dotnet canvasnet" from the tool manifest (CI installs it from the package of the build job), or the
    command in -ToolCommand / the CANVASNET_TOOL environment variable, for example to use a local build:

        pwsh docs/user_guide/render-pictures.ps1 -ToolCommand "dotnet src/DemaConsulting.CanvasNet.Tool/bin/Release/net10.0/DemaConsulting.CanvasNet.Tool.dll"

    Exits 1 if a picture could not be drawn.

.PARAMETER ToolCommand
    The command to use instead of "dotnet canvasnet". Default: the CANVASNET_TOOL environment variable when set, else
    "dotnet canvasnet".
#>
[CmdletBinding()]
param(
    [string]$ToolCommand
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$guide = $PSScriptRoot
$output = Join-Path $guide 'generated'
New-Item -ItemType Directory -Force -Path $output | Out-Null

if (-not $ToolCommand) {
    $ToolCommand = if ($env:CANVASNET_TOOL) { $env:CANVASNET_TOOL } else { 'dotnet canvasnet' }
}

$tool = @([regex]::Matches($ToolCommand, '"[^"]*"|\S+') | ForEach-Object { $_.Value.Trim('"') })

# The source of each picture (relative to the guide) and the PNG it is drawn into, at the scale the guide asks for.
$pictures = @(
    @{ Source = 'examples/composition-dashboard.svg'; Png = 'composition-dashboard.png' }
    @{ Source = 'examples/mermaid-sequence-participants.mmd'; Png = 'mermaid-sequence-participants.png' }
    @{ Source = 'examples/plantuml-figure.svg'; Png = 'plantuml-figure.png' }
    @{ Source = 'examples/embedding/release-card.svg'; Png = 'release-card.png' }
)

$failed = 0
foreach ($picture in $pictures) {
    $source = Join-Path $guide $picture.Source
    $png = Join-Path $output $picture.Png
    $arguments = @('render', $source, '--strict', '--scale', '2', '-o', $png)
    if ($tool.Count -gt 1) {
        & $tool[0] @($tool[1..($tool.Count - 1)]) @arguments
    }
    else {
        & $tool[0] @arguments
    }

    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAIL  $($picture.Source) could not be drawn"
        $failed++
    }
}

if ($failed -gt 0) {
    exit 1
}

Write-Host "Drew $($pictures.Count) User Guide pictures into $output"
