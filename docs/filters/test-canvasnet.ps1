<#
.SYNOPSIS
    A cheap standalone test of the canvasnet.lua Pandoc filter and the "canvasnet pandoc-filter" command behind it.

.DESCRIPTION
    Builds a small document tree in a temporary folder, runs "dotnet pandoc" with docs/filters/canvasnet.lua
    over it, and checks what the filter promises. The filter is a thin Lua shim: it starts "canvasnet pandoc-filter"
    once per Pandoc run, only when the document has a code block of a class the tool draws (mermaid, plantuml, mathml,
    vega-lite, vegalite, or openscad together with draw) or a
    local picture whose name ends in a suffix the tool draws (lists the shim takes from the tool's own tables when it
    is written),
    and the tool does all the work. Code blocks of other classes, rasters such as BMP, TIFF, ICO, and AVIF, names
    without an extension or with a fragment or query, and remote pictures never start it, and every listed suffix
    does. Whatever pandoc.pipe raises (a string, a table without a numeric error_code, a userdata, a table whose fields
    raise, or the failure of a tool that ran), the shim reports one "canvasnet.lua:" message ("pandoc lua" runs the
    shim with a stubbed pandoc.pipe). The shim speaks a protocol: a copy of an older protocol
    is an error that names "--write-shim", and "canvasnet pandoc-filter --write-shim" writes the repository's shim.
    The tool starts exactly once for a document with several pictures, and CANVASNET_JOBS=1 and CANVASNET_JOBS=4
    give the same HTML and the same cache files.

    The checks: pictures are drawn once and found again (cache), a change to
    the source, an included file, a chart's data file, or an attribute draws a new picture, pictures the tool does not draw
    are left alone without starting the tool, wrong attributes and a missing file are clear errors, a path that
    leaves the document's folder renders (the filter has no containment rule), a dependency outside the folder is
    read under the tool's default file-access policy and refused under CANVASNET_FILE_ACCESS=roots (CANVASNET_ROOTS is a
    PATH-like list whose relative folders are taken from the working directory, both are hashed, roots without
    CANVASNET_ROOTS is hashed with the working directory so a build from another folder is denied, a denied picture
    stops the build, a nested drawing outside the roots stops the build through the flatten, and a bad value is an error), an absolute or
    file: data url and an absolute SVG link are hashed, and a model the tool cannot draw stops the build with the tool's message.
    Mermaid diagrams are drawn from code blocks and from .mmd/.mermaid pictures (the pictures of their nodes are
    hashed), sequence, class, state, ER, pie, gantt, mindmap, packet, and git graph diagrams are drawn by the filter itself,
    PlantUML diagrams are drawn from code blocks and from .puml/.plantuml pictures (their !include files are hashed, so a
    changed include draws them again), a PlantUML type the tool does not draw (a .pu legacy activity diagram) is left as written,
    MathML equations are drawn from code blocks and from .mml pictures at twice their natural size and shown at their natural
    width in em (an author's width is kept; an equation in a sentence also sits on the text's baseline), LaTeX math ($...$ and
    $$...$$) is drawn through the same path unless the metadata sets canvasnet-math: false, Vega-Lite charts are drawn from vega-lite code blocks and OpenSCAD models from
    openscad code blocks marked .draw (a plain openscad block stays code, and a block that names a local file stops the
    build, since a block has no folder), a diagram
    type the tool does not draw is left as written (shown as code) with a warning, and the defaults-file filters run
    before a later command-line filter, which sees only the blocks left as written. An SVG picture that links no local file is left
    unchanged; one that links a local file (a diagram, a photo, or a nested SVG file) points at a self-contained copy whose
    diagram is spliced in as vector graphics and whose photos are embedded as data: URIs, so no relative link is left (the reported case: a
    drawing with text that links only a PNG), cached like the other pictures (the same drawing in another folder gets its own copy),
    and WeasyPrint ("dotnet weasyprint") is run over both to check that the flattened diagram reaches the PDF. The scan
    of an SVG drawing ignores image tags in comments, CDATA sections and processing instructions, reads past a ">" in a
    quoted attribute, takes a prefixed href only in the XLink namespace (under any prefix bound to it), and reports a link to a missing diagram (directly or in a nested SVG file), whose
    warning is shown on every build until creating the file flattens the drawing again.

    The tool is the one the filter would use: "dotnet canvasnet" from the tool manifest (copied into the
    temporary folder, so the tool must be restored or installed first, as the build-docs CI job does), or the
    command in -ToolCommand / the CANVASNET_TOOL environment variable, for example to try a local build:

        pwsh docs/filters/test-canvasnet.ps1 -ToolCommand "dotnet src/DemaConsulting.CanvasNet.Tool/bin/Release/net10.0/DemaConsulting.CanvasNet.Tool.dll"

    Prints PASS or FAIL for each check and exits 1 if any failed. Run it from anywhere; it changes nothing in
    the repository. Pandoc comes from the repository's tool manifest ("dotnet tool restore").

.PARAMETER ToolCommand
    The command to use instead of "dotnet canvasnet"; sets CANVASNET_TOOL for the runs. Default: the
    CANVASNET_TOOL environment variable when set, else "dotnet canvasnet".

.PARAMETER Keep
    Keeps the temporary folder and prints its path (it is deleted otherwise).
#>
[CmdletBinding()]
param(
    [string]$ToolCommand,
    [switch]$Keep
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Continue'

$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$root = Join-Path ([System.IO.Path]::GetTempPath()) ("canvasnet-filter-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$tree = Join-Path $root 'tree'
$guide = Join-Path $tree 'docs/guide'
$cache = Join-Path $tree 'docs/generated/canvasnet'
$script:failures = 0

if ($ToolCommand) {
    # The runs happen in a temporary folder, so a relative path to the tool's file is made absolute first.
    $parts = [regex]::Matches($ToolCommand, '"[^"]*"|\S+') | ForEach-Object {
        $token = $_.Value.Trim('"')
        if (Test-Path -LiteralPath $token -PathType Leaf) {
            '"' + ((Resolve-Path -LiteralPath $token).Path -replace '\\', '/') + '"'
        }
        else {
            $_.Value
        }
    }
    $env:CANVASNET_TOOL = $parts -join ' '
}

# The tool's command as a program and its arguments, for running it directly (WeasyPrint check, --write-shim)
$toolParts = if ($env:CANVASNET_TOOL) {
    @([regex]::Matches($env:CANVASNET_TOOL, '"[^"]*"|\S+') | ForEach-Object { $_.Value.Trim('"') })
}
else {
    @('dotnet', 'canvasnet')
}

function Write-Result([bool]$Passed, [string]$Name, [string]$Detail = '') {
    if ($Passed) {
        Write-Host "PASS  $Name"
    }
    else {
        $script:failures++
        Write-Host "FAIL  $Name"
        if ($Detail) {
            ($Detail -split "`n" | Select-Object -First 12 | ForEach-Object { "      $_" }) -join "`n" | Write-Host
        }
    }
}

# Runs Pandoc on a Markdown text in the temporary tree, writing docs/guide/generated/<name>.html.
function Invoke-Filter([string]$Name, [string]$Markdown, [string]$Format = 'html5', [string]$Filter = 'docs/filters/canvasnet.lua') {
    Set-Content -LiteralPath (Join-Path $guide "$Name.md") -Value $Markdown -Encoding utf8
    $output = "docs/guide/generated/$Name.html"
    Push-Location $tree
    try {
        $log = & dotnet pandoc --from markdown --to $Format --resource-path docs/guide `
            --lua-filter $Filter --output $output "docs/guide/$Name.md" 2>&1 | Out-String
        $code = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    $htmlPath = Join-Path $tree $output
    [pscustomobject]@{
        ExitCode = $code
        Log      = $log
        HtmlPath = $htmlPath
        Html     = $(if (Test-Path -LiteralPath $htmlPath) { Get-Content -LiteralPath $htmlPath -Raw } else { '' })
    }
}

# Runs Invoke-Filter with environment variables set for the run (the child process inherits them), then removes them.
function Invoke-FilterWith([hashtable]$Environment, [string]$Name, [string]$Markdown) {
    try {
        foreach ($key in $Environment.Keys) {
            Set-Item -Path "env:$key" -Value $Environment[$key]
        }
        Invoke-Filter $Name $Markdown
    }
    finally {
        foreach ($key in $Environment.Keys) {
            Remove-Item -Path "env:$key" -ErrorAction SilentlyContinue
        }
    }
}

function Get-Pictures {
    if (Test-Path -LiteralPath $cache) {
        @(Get-ChildItem -LiteralPath $cache -Filter '*.png' | Where-Object { $_.Name -notmatch '\.partial\.png$' })
    }
    else {
        @()
    }
}

function Get-Stamp {
    (Get-Pictures | Sort-Object Name | ForEach-Object { "$($_.Name):$($_.LastWriteTimeUtc.Ticks)" }) -join '|'
}

try {
    New-Item -ItemType Directory -Force -Path $guide, (Join-Path $guide 'generated'), (Join-Path $tree 'docs/filters'), (Join-Path $tree '.config') | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'canvasnet.lua') (Join-Path $tree 'docs/filters/canvasnet.lua')
    Copy-Item (Join-Path $repo '.config/dotnet-tools.json') (Join-Path $tree '.config/dotnet-tools.json')

    $showcase = Join-Path $repo 'docs/images/showcase'
    Copy-Item (Join-Path $showcase 'mesh-shading.pdf'), (Join-Path $showcase 'slide.pptx') $guide
    Copy-Item (Join-Path $repo 'docs/images/showcase.png') (Join-Path $guide 'x.png')
    Copy-Item (Join-Path $repo 'test/DemaConsulting.CanvasNet.Vsdx.Tests/VsdxFixtures/davehoward-test4-connectors.vsdx') $guide
    Copy-Item (Join-Path $showcase 'mesh-shading.pdf') (Join-Path $root 'outside.pdf')

    Set-Content (Join-Path $guide 'inc.scad') -Value 'module part() { cube([10, 10, 10]); }'
    Set-Content (Join-Path $guide 't.scad') -Value "include <inc.scad>`nh = 4;`npart();`ntranslate([12, 0, 0]) cube([4, 4, h]);"
    Set-Content (Join-Path $guide 'echo.scad') -Value 'echo("hello from the model"); cube(5);'
    Set-Content (Join-Path $guide 'bad.scad') -Value 'float x = ;'
    Set-Content (Join-Path $guide 't.csv') -Value "k,v`na,3`nb,5`nc,2"
    Set-Content (Join-Path $guide 't.vl.json') -Value (
        '{"$schema":"https://vega.github.io/schema/vega-lite/v5.json","width":120,"height":80,' +
        '"data":{"url":"t.csv"},"mark":"bar","encoding":{"x":{"field":"k","type":"nominal"},' +
        '"y":{"field":"v","type":"quantitative"}}}')

    # Charts whose data url is written the way the tool's DataFileResolver reads it: a backslash is a slash,
    # and a percent sign is just a character (no decoding).
    New-Item -ItemType Directory -Force -Path (Join-Path $guide 'data') | Out-Null
    Set-Content (Join-Path $guide 'data/b.csv') -Value "k,v`na,1`nb,2"
    Set-Content (Join-Path $guide 'pA.csv') -Value "k,v`na,1`nb,2"
    Set-Content (Join-Path $guide 'p%41.csv') -Value "k,v`na,1`nb,2"
    $urlSpec = '{"$schema":"https://vega.github.io/schema/vega-lite/v5.json","width":120,"height":80,' +
        '"data":{"url":"URL"},"mark":"bar","encoding":{"x":{"field":"k","type":"nominal"},' +
        '"y":{"field":"v","type":"quantitative"}}}'
    # In JSON, two backslashes are one: the url text is data\b.csv.
    Set-Content (Join-Path $guide 'bs.vl.json') -Value $urlSpec.Replace('URL', 'data\\b.csv')
    Set-Content (Join-Path $guide 'pct.vl.json') -Value $urlSpec.Replace('URL', 'p%41.csv')
    # --- Every handled input is drawn; others are left alone ---------------------------------------------
    $all = @'
![model](t.scad){view=iso width=50% define-h=6}

![chart](t.vl.json){scale=2}

![pdf page](mesh-shading.pdf){page=1 dpi=48}

![slide](slide.pptx){page=1 dpi=40 background=transparent}

![visio](davehoward-test4-connectors.vsdx){page=1 dpi=48}

![plain](x.png)
'@
    $first = Invoke-Filter 'all' $all
    Write-Result ($first.ExitCode -eq 0) 'builds a document with every input type' $first.Log
    $sources = [regex]::Matches($first.Html, 'src="([^"]+)"') | ForEach-Object { $_.Groups[1].Value }
    $drawn = @($sources | Where-Object { $_ -like '*generated/canvasnet/*.png' })
    Write-Result ($drawn.Count -eq 5) 'five pictures are drawn and referenced' ($sources -join "`n")
    $relative = $drawn.Count -gt 0 -and -not @($drawn | Where-Object { $_ -notmatch '^\.\./\.\./generated/canvasnet/[^/]+\.png$' })
    Write-Result $relative 'picture src is relative to the output folder' ($drawn -join "`n")
    $exist = $drawn.Count -gt 0 -and -not @($drawn | Where-Object {
            -not (Test-Path -LiteralPath (Join-Path (Split-Path $first.HtmlPath) $_)) })
    Write-Result $exist 'every referenced picture exists' ($drawn -join "`n")
    Write-Result ($sources -contains 'x.png') 'a PNG picture is left alone'
    Write-Result ($first.Html -notmatch 'define-h') 'define-NAME is consumed, not kept'

    # --- param-NAME sets a parameter of a chart ------------------------------------------------------------
    Set-Content (Join-Path $guide 'p.vl.json') -Value (
        '{"params":[{"name":"cutoff","value":1}],"width":{"step":20},"height":80,"data":{"url":"t.csv"},' +
        '"transform":[{"filter":"datum.v >= cutoff"}],"mark":"bar","encoding":{"x":{"field":"k","type":"nominal"},' +
        '"y":{"field":"v","type":"quantitative"}}}')
    $paramBefore = @(Get-Pictures).Count
    $withParam = Invoke-Filter 'param' '![c](p.vl.json){param-cutoff=4 width=50%}'
    $paramAfter = @(Get-Pictures).Count
    Write-Result ($withParam.ExitCode -eq 0 -and $paramAfter -eq $paramBefore + 1 -and $withParam.Html -notmatch 'param-cutoff') `
        'param-NAME draws a chart with the parameter and is consumed, not kept' "before $paramBefore, after $paramAfter`n$($withParam.Log)"
    Invoke-Filter 'param' '![c](p.vl.json){param-cutoff=2}' | Out-Null
    Write-Result (@(Get-Pictures).Count -eq $paramAfter + 1) 'another value of param-NAME draws the chart again'
    $jsonParam = Invoke-Filter 'param-json' '![c](p.vl.json){param-cutoff=3 param-other=x}'
    Write-Result ($jsonParam.ExitCode -ne 0 -and $jsonParam.Log -match 'declares no parameter named') `
        'a parameter the chart does not declare stops the build with the tool message' $jsonParam.Log
    $modelParam = Invoke-Filter 'param-model' '![m](t.scad){param-cutoff=3}'
    Write-Result ($modelParam.ExitCode -ne 0 -and $modelParam.Log -match 'param-NAME applies to Vega-Lite charts only') `
        'param-NAME on a model is an error' $modelParam.Log

    # --- Cache --------------------------------------------------------------------------------------------
    $stamp = Get-Stamp
    $count = @(Get-Pictures).Count
    $again = Invoke-Filter 'all' $all
    Write-Result ($again.ExitCode -eq 0 -and (Get-Stamp) -eq $stamp) 'a second run draws nothing again' $again.Log
    Write-Result (@(Get-ChildItem -LiteralPath $cache -Filter '*.partial.png').Count -eq 0) 'no partial file is left behind'

    Set-Content (Join-Path $guide 'inc.scad') -Value 'module part() { cube([10, 10, 12]); }'
    Invoke-Filter 'all' $all | Out-Null
    $count2 = @(Get-Pictures).Count
    Write-Result ($count2 -eq $count + 1) 'a changed included file draws the model again' "before $count, after $count2"

    Set-Content (Join-Path $guide 't.csv') -Value "k,v`na,3`nb,5`nc,9"
    Invoke-Filter 'all' $all | Out-Null
    $count3 = @(Get-Pictures).Count
    Write-Result ($count3 -eq $count2 + 1) 'a changed chart data file draws the chart again' "before $count2, after $count3"

    Invoke-Filter 'all' ($all -replace 'view=iso', 'view=top') | Out-Null
    $count4 = @(Get-Pictures).Count
    Write-Result ($count4 -eq $count3 + 1) 'a changed attribute draws the picture again' "before $count3, after $count4"

    Invoke-Filter 'all' ($all -replace 'width=50%', 'width=70%') | Out-Null
    Write-Result (@(Get-Pictures).Count -eq $count4) 'an attribute that stays on the picture does not draw again'

    # A data url is read as the tool reads it, so the filter hashes the file the tool will draw from.
    Invoke-Filter 'bs' '![c](bs.vl.json)' | Out-Null
    $bsBefore = @(Get-Pictures).Count
    Set-Content (Join-Path $guide 'data/b.csv') -Value "k,v`na,1`nb,9"
    Invoke-Filter 'bs' '![c](bs.vl.json)' | Out-Null
    $bsAfter = @(Get-Pictures).Count
    Write-Result ($bsAfter -eq $bsBefore + 1) 'a data file written with backslashes is hashed' "before $bsBefore, after $bsAfter"

    Invoke-Filter 'pct' '![c](pct.vl.json)' | Out-Null
    $pctBefore = @(Get-Pictures).Count
    Set-Content (Join-Path $guide 'pA.csv') -Value "k,v`na,1`nb,9"
    Invoke-Filter 'pct' '![c](pct.vl.json)' | Out-Null
    $pctOther = @(Get-Pictures).Count
    Write-Result ($pctOther -eq $pctBefore) 'a percent sign in a data url is not decoded: the other file is not hashed' `
        "before $pctBefore, after $pctOther"
    Set-Content (Join-Path $guide 'p%41.csv') -Value "k,v`na,1`nb,9"
    Invoke-Filter 'pct' '![c](pct.vl.json)' | Out-Null
    $pctAfter = @(Get-Pictures).Count
    Write-Result ($pctAfter -eq $pctBefore + 1) 'a data file with a percent sign in its name is hashed' "before $pctBefore, after $pctAfter"

    # The tool ignores a leading byte order mark, so the data file of such a chart is hashed too.
    Set-Content (Join-Path $guide 'bom.csv') -Value "k,v`na,1`nb,2"
    [System.IO.File]::WriteAllText((Join-Path $guide 'bom.vl.json'), $urlSpec.Replace('URL', 'bom.csv'),
        [System.Text.UTF8Encoding]::new($true))
    Invoke-Filter 'bom' '![c](bom.vl.json)' | Out-Null
    $bomBefore = @(Get-Pictures).Count
    Set-Content (Join-Path $guide 'bom.csv') -Value "k,v`na,1`nb,9"
    $bom = Invoke-Filter 'bom' '![c](bom.vl.json)'
    $bomAfter = @(Get-Pictures).Count
    Write-Result ($bom.ExitCode -eq 0 -and $bomAfter -eq $bomBefore + 1) `
        'a chart with a byte order mark has its data file hashed' "before $bomBefore, after $bomAfter`n$($bom.Log)"

    # The pictures of an image mark are inputs of the chart: a link of the "url" channel (a value, or a field
    # of the inline rows) and the "url" of the mark are hashed, so a changed picture draws the chart again.
    Copy-Item (Join-Path $repo 'Icon.png') (Join-Path $guide 'pic.png')
    Set-Content (Join-Path $guide 'pm.scad') -Value "include <pi.scad>`npi();"
    Set-Content (Join-Path $guide 'pi.scad') -Value 'module pi() { cube([10, 10, 10]); }'
    $imageSpec = '{"width":120,"height":80,"data":{"values":[{"k":1,"v":1,"u":"URL"}]},"mark":MARK,' +
        '"encoding":{"x":{"field":"k","type":"quantitative"},"y":{"field":"v","type":"quantitative"}ENC}}'
    Set-Content (Join-Path $guide 'img-value.vl.json') -Value $imageSpec.Replace('MARK', '"image"').Replace(
        'ENC', ',"url":{"value":"pic.png"}').Replace('URL', '')
    Set-Content (Join-Path $guide 'img-field.vl.json') -Value $imageSpec.Replace('MARK', '"image"').Replace(
        'ENC', ',"url":{"field":"u","type":"nominal"}').Replace('URL', 'pic.png')
    Set-Content (Join-Path $guide 'img-mark.vl.json') -Value $imageSpec.Replace('MARK', '{"type":"image","url":"pm.scad"}').Replace(
        'ENC', '').Replace('URL', '')
    foreach ($chart in 'img-value', 'img-field') {
        $result = Invoke-Filter $chart "![c]($chart.vl.json)"
        $before = @(Get-Pictures).Count
        Copy-Item (Join-Path $repo 'docs/images/showcase.png') (Join-Path $guide 'pic.png') -Force
        $result = Invoke-Filter $chart "![c]($chart.vl.json)"
        $after = @(Get-Pictures).Count
        Write-Result ($result.ExitCode -eq 0 -and $after -eq $before + 1) "a changed picture of the $chart chart draws it again" `
            "before $before, after $after`n$($result.Log)"
        Copy-Item (Join-Path $repo 'Icon.png') (Join-Path $guide 'pic.png') -Force
    }
    Invoke-Filter 'img-mark' '![c](img-mark.vl.json)' | Out-Null
    $markBefore = @(Get-Pictures).Count
    Set-Content (Join-Path $guide 'pi.scad') -Value 'module pi() { cube([10, 10, 14]); }'
    $mark = Invoke-Filter 'img-mark' '![c](img-mark.vl.json)'
    $markAfter = @(Get-Pictures).Count
    Write-Result ($mark.ExitCode -eq 0 -and $markAfter -eq $markBefore + 1) `
        'a changed file included by the model of an image mark draws the chart again' "before $markBefore, after $markAfter`n$($mark.Log)"

    # A fragment of an image link sets variables of the model it names (#def.NAME=VALUE): the file is what is hashed,
    # and the fragment is part of the specification, so a changed fragment draws the chart again.
    Set-Content (Join-Path $guide 'img-frag.vl.json') -Value $imageSpec.Replace('MARK', '{"type":"image","url":"pm.scad#def.h=10"}').Replace(
        'ENC', '').Replace('URL', '')
    Invoke-Filter 'img-frag' '![c](img-frag.vl.json)' | Out-Null
    $fragBefore = @(Get-Pictures).Count
    Set-Content (Join-Path $guide 'pi.scad') -Value 'module pi() { cube([10, 10, 20]); }'
    $fragFile = Invoke-Filter 'img-frag' '![c](img-frag.vl.json)'
    $fragFileAfter = @(Get-Pictures).Count
    Write-Result ($fragFile.ExitCode -eq 0 -and $fragFileAfter -eq $fragBefore + 1) `
        'a changed model named with a #def. fragment draws the chart again' "before $fragBefore, after $fragFileAfter`n$($fragFile.Log)"
    Set-Content (Join-Path $guide 'img-frag.vl.json') -Value $imageSpec.Replace('MARK', '{"type":"image","url":"pm.scad#def.h=12"}').Replace(
        'ENC', '').Replace('URL', '')
    Invoke-Filter 'img-frag' '![c](img-frag.vl.json)' | Out-Null
    Write-Result (@(Get-Pictures).Count -eq $fragFileAfter + 1) 'a changed #def. fragment draws the chart again'

    # --- Mermaid diagrams: code blocks, .mmd pictures and the types the tool does not draw --------------------
    # A mermaid code block becomes the picture (a figure with a caption attribute); its attributes are read or kept.
    $blocks = @'
```{.mermaid #order caption="Order flow" theme=forest width=80%}
flowchart LR
    A[Order] --> B[Ship]
```

```mermaid
flowchart TD
    X --> Y
```
'@
    $blockBefore = @(Get-Pictures).Count
    $block = Invoke-Filter 'mermaid-block' $blocks
    $blockImages = @([regex]::Matches($block.Html, 'src="([^"]+)"') | ForEach-Object { $_.Groups[1].Value } |
            Where-Object { $_ -match '^\.\./\.\./generated/canvasnet/mermaid-[^/]+\.png$' })
    Write-Result ($block.ExitCode -eq 0 -and $blockImages.Count -eq 2 -and @(Get-Pictures).Count -eq $blockBefore + 2) `
        'mermaid code blocks are drawn and replaced by their pictures' "$($block.Log)`n$($blockImages -join "`n")"
    Write-Result ($block.Html -match '<figure[^>]*id="order"' -and $block.Html -match '<figcaption[^>]*>Order flow</figcaption>' -and
        $block.Html -match 'width:80(\.0)?%' -and $block.Html -notmatch '<code|theme=|caption=') `
        'a caption makes a figure; theme is consumed and width stays on the picture' $block.Html
    Write-Result (@(Get-ChildItem -LiteralPath $cache -Filter '*.mmd').Count -ge 2) 'the text of a block is written to the cache folder'
    $blockStamp = Get-Stamp
    $blockAgain = Invoke-Filter 'mermaid-block' $blocks
    Write-Result ($blockAgain.ExitCode -eq 0 -and (Get-Stamp) -eq $blockStamp) 'a second run draws no code block again' $blockAgain.Log
    Invoke-Filter 'mermaid-block' ($blocks -replace 'theme=forest', 'theme=dark') | Out-Null
    Write-Result (@(Get-Pictures).Count -eq $blockBefore + 3) 'a changed block attribute draws the block again'

    # A .mmd picture is drawn, and the local pictures of its nodes are hashed: a changed one draws it again.
    Set-Content (Join-Path $guide 'flow.mmd') -Value "flowchart LR`n    A[Start] --> p@{ img: `"pic.png#x`", w: 40, h: 40, constraint: `"on`" }"
    Copy-Item (Join-Path $guide 'flow.mmd') (Join-Path $guide 'same.mermaid')
    $mmdBefore = @(Get-Pictures).Count
    $mmd = Invoke-Filter 'mermaid-file' "![f](flow.mmd){theme=dark}`n`n![g](same.mermaid)"
    Write-Result ($mmd.ExitCode -eq 0 -and $mmd.Html -match 'generated/canvasnet/flow-' -and
        $mmd.Html -match 'generated/canvasnet/same-' -and @(Get-Pictures).Count -eq $mmdBefore + 2) `
        '.mmd and .mermaid pictures are drawn' $mmd.Log
    Copy-Item (Join-Path $repo 'docs/images/showcase.png') (Join-Path $guide 'pic.png') -Force
    $mmdChanged = Invoke-Filter 'mermaid-file' "![f](flow.mmd){theme=dark}`n`n![g](same.mermaid)"
    Write-Result ($mmdChanged.ExitCode -eq 0 -and @(Get-Pictures).Count -eq $mmdBefore + 4) `
        'a changed picture of a node draws the diagram again' $mmdChanged.Log
    Copy-Item (Join-Path $repo 'Icon.png') (Join-Path $guide 'pic.png') -Force

    # A sequence diagram is drawn by the filter itself, as a code block and as a .mmd picture: it is not left as
    # written, and no marker is left in the cache.
    Set-Content (Join-Path $guide 'talk.mmd') -Value "sequenceDiagram`n    Alice->>Bob: Hello`n    Bob-->>Alice: Hi"
    $sequences = @'
```mermaid
sequenceDiagram
    participant Client
    participant Server
    Client->>+Server: Request
    Server-->>-Client: Response
```

![t](talk.mmd)
'@
    $sequencesBefore = @(Get-Pictures).Count
    $sequenceMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $sequence = Invoke-Filter 'mermaid-sequence' $sequences
    Write-Result ($sequence.ExitCode -eq 0 -and $sequence.Html -notmatch '<code' -and
        $sequence.Html -match 'generated/canvasnet/mermaid-' -and $sequence.Html -match 'generated/canvasnet/talk-' -and
        @(Get-Pictures).Count -eq $sequencesBefore + 2 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $sequenceMarkersBefore -and
        $sequence.Log -notmatch 'left as written') `
        'a sequence block and a sequence .mmd picture are drawn by the filter itself' "$($sequence.Log)`n$($sequence.Html)"

    # A class diagram is drawn by the filter itself too: the block becomes a picture, and no marker is left.
    $classes = @'
```mermaid
classDiagram
    class Animal {
        +String name
        +speak() String
    }
    Animal <|-- Dog
```
'@
    $classesBefore = @(Get-Pictures).Count
    $classMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $class = Invoke-Filter 'mermaid-class' $classes
    Write-Result ($class.ExitCode -eq 0 -and $class.Html -notmatch '<code' -and
        $class.Html -match 'generated/canvasnet/mermaid-' -and @(Get-Pictures).Count -eq $classesBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $classMarkersBefore -and
        $class.Log -notmatch 'left as written') `
        'a class block is drawn' "$($class.Log)`n$($class.Html)"

    # A state diagram is drawn by the filter itself too: the block becomes a picture, and no marker is left.
    $states = @'
```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Busy : job
    Busy --> Idle : done
    Busy --> [*]
```
'@
    $statesBefore = @(Get-Pictures).Count
    $stateMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $state = Invoke-Filter 'mermaid-state' $states
    Write-Result ($state.ExitCode -eq 0 -and $state.Html -notmatch '<code' -and
        $state.Html -match 'generated/canvasnet/mermaid-' -and @(Get-Pictures).Count -eq $statesBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $stateMarkersBefore -and
        $state.Log -notmatch 'left as written') `
        'a state block is drawn' "$($state.Log)`n$($state.Html)"

    # An ER diagram is drawn by the filter itself too: the block becomes a picture, and no marker is left.
    $entities = @'
```mermaid
erDiagram
    CUSTOMER ||--o{ ORDER : places
    ORDER {
        int id PK
        date placed
    }
```
'@
    $entitiesBefore = @(Get-Pictures).Count
    $erMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $er = Invoke-Filter 'mermaid-er' $entities
    Write-Result ($er.ExitCode -eq 0 -and $er.Html -notmatch '<code' -and
        $er.Html -match 'generated/canvasnet/mermaid-' -and @(Get-Pictures).Count -eq $entitiesBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $erMarkersBefore -and
        $er.Log -notmatch 'left as written') `
        'an ER block is drawn' "$($er.Log)`n$($er.Html)"

    # A pie chart is drawn by the filter itself too: the block becomes a picture, and no marker is left.
    $slices = @'
```mermaid
pie title Pets
    "Dogs" : 386
    "Cats" : 85
```
'@
    $piesBefore = @(Get-Pictures).Count
    $pieMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $pie = Invoke-Filter 'mermaid-pie' $slices
    Write-Result ($pie.ExitCode -eq 0 -and $pie.Html -notmatch '<code' -and
        $pie.Html -match 'generated/canvasnet/mermaid-' -and @(Get-Pictures).Count -eq $piesBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $pieMarkersBefore -and
        $pie.Log -notmatch 'left as written') `
        'a pie block is drawn' "$($pie.Log)`n$($pie.Html)"

    # A gantt chart is drawn by the filter itself too: the block becomes a picture, and no marker is left.
    $tasks = @'
```mermaid
gantt
    dateFormat YYYY-MM-DD
    section Build
    Design    :des, 2024-06-03, 5d
    Implement :after des, 8d
```
'@
    $ganttsBefore = @(Get-Pictures).Count
    $ganttMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $gantt = Invoke-Filter 'mermaid-gantt' $tasks
    Write-Result ($gantt.ExitCode -eq 0 -and $gantt.Html -notmatch '<code' -and
        $gantt.Html -match 'generated/canvasnet/mermaid-' -and @(Get-Pictures).Count -eq $ganttsBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $ganttMarkersBefore -and
        $gantt.Log -notmatch 'left as written') `
        'a gantt block is drawn' "$($gantt.Log)`n$($gantt.Html)"

    # A mindmap is drawn by the filter itself too: the block becomes a picture, and no marker is left.
    $branches = @'
```mermaid
mindmap
  root((Garden))
    Soil
    Plants
      beans[Beans]
```
'@
    $mindmapsBefore = @(Get-Pictures).Count
    $mindmapMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $mindmap = Invoke-Filter 'mermaid-mindmap' $branches
    Write-Result ($mindmap.ExitCode -eq 0 -and $mindmap.Html -notmatch '<code' -and
        $mindmap.Html -match 'generated/canvasnet/mermaid-' -and @(Get-Pictures).Count -eq $mindmapsBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $mindmapMarkersBefore -and
        $mindmap.Log -notmatch 'left as written') `
        'a mindmap block is drawn' "$($mindmap.Log)`n$($mindmap.Html)"

    # A packet diagram is drawn by the filter itself too: the block becomes a picture, and no marker is left.
    $fields = @'
```mermaid
packet
    0-15: "Source"
    +16: "Target"
    +8: "Flags"
```
'@
    $packetsBefore = @(Get-Pictures).Count
    $packetMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $packet = Invoke-Filter 'mermaid-packet' $fields
    Write-Result ($packet.ExitCode -eq 0 -and $packet.Html -notmatch '<code' -and
        $packet.Html -match 'generated/canvasnet/mermaid-' -and @(Get-Pictures).Count -eq $packetsBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $packetMarkersBefore -and
        $packet.Log -notmatch 'left as written') `
        'a packet block is drawn' "$($packet.Log)`n$($packet.Html)"

    # A git graph is drawn by the filter itself too: the block becomes a picture, and no marker is left.
    $history = @'
```mermaid
gitGraph
    commit id: "init"
    branch develop
    commit id: "api"
    checkout main
    merge develop tag: "v1"
```
'@
    $graphsBefore = @(Get-Pictures).Count
    $graphMarkersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $gitGraph = Invoke-Filter 'mermaid-gitgraph' $history
    Write-Result ($gitGraph.ExitCode -eq 0 -and $gitGraph.Html -notmatch '<code' -and
        $gitGraph.Html -match 'generated/canvasnet/mermaid-' -and @(Get-Pictures).Count -eq $graphsBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $graphMarkersBefore -and
        $gitGraph.Log -notmatch 'left as written') `
        'a gitGraph block is drawn' "$($gitGraph.Log)`n$($gitGraph.Html)"

    # A diagram type the tool does not draw is left as written (the document shows its code), with a warning that
    # names it, and a marker in the cache remembers it: the next run warns from the marker and does not draw it.
    Set-Content (Join-Path $guide 'zoo.mmd') -Value "journey`n    title Ducks"
    $journeys = @'
```mermaid
journey
    title Pets
```

![s](zoo.mmd)
'@
    $journeysBefore = @(Get-Pictures).Count
    $unsupported = Invoke-Filter 'mermaid-unsupported' $journeys
    Write-Result ($unsupported.ExitCode -eq 0 -and $unsupported.Html -match '<code class="[^"]*mermaid"' -and
        $unsupported.Html -match 'Pets' -and
        $unsupported.Html -match 'src="zoo\.mmd"' -and @(Get-Pictures).Count -eq $journeysBefore) `
        'an unsupported diagram type is left as written, as a code block and as a picture' "$($unsupported.Log)`n$($unsupported.Html)"
    Write-Result (([regex]::Matches($unsupported.Log, 'it is left as written and not drawn')).Count -eq 2 -and
        $unsupported.Log -match '\[WARNING\]' -and $unsupported.Log -match 'are not drawn by this version' -and
        $unsupported.Log.Contains('canvasnet.lua: mermaid block (journey): ') -and $unsupported.Log.Contains('canvasnet.lua: zoo.mmd: ')) `
        'an unsupported diagram type is a warning that names it, with the tool message' $unsupported.Log
    $markers = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported')
    Write-Result ($markers.Count -eq 2) 'an unsupported diagram leaves a marker in the cache' "$($markers.Count) markers"
    foreach ($marker in $markers) {
        Set-Content -LiteralPath $marker.FullName -Value 'remembered-unsupported' -NoNewline
    }
    $remembered = Invoke-Filter 'mermaid-unsupported' $journeys
    Write-Result ($remembered.ExitCode -eq 0 -and ([regex]::Matches($remembered.Log, 'remembered-unsupported')).Count -eq 2) `
        'a later run takes an unsupported diagram from its marker without drawing it' $remembered.Log

    # A flowchart that embeds a diagram of a type the tool does not draw is still drawn: the report about the
    # embedded picture (which names it in its origin) is an ordinary warning, not the whole picture unsupported.
    Set-Content (Join-Path $guide 'embeds-journey.mmd') -Value "flowchart LR`n    A --> B@{ img: `"zoo.mmd`", h: 60, constraint: `"on`" }"
    $embedBefore = @(Get-Pictures).Count
    $markersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count
    $embedded = Invoke-Filter 'mermaid-embeds-unsupported' '![e](embeds-journey.mmd)'
    Write-Result ($embedded.ExitCode -eq 0 -and $embedded.Html -match 'generated/canvasnet/embeds-journey-' -and
        @(Get-Pictures).Count -eq $embedBefore + 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.unsupported').Count -eq $markersBefore -and
        $embedded.Log -match 'are not drawn by this version' -and $embedded.Log -notmatch 'left as written') `
        'a flowchart embedding an unsupported diagram is drawn, with the embedded report as a warning' "$($embedded.Log)`n$($embedded.Html)"

    # --- PlantUML diagrams: code blocks, .puml/.plantuml/.pu pictures with includes, and the types not drawn ----
    # A plantuml code block becomes the picture (a figure with a caption); .puml and .plantuml pictures are drawn and
    # their !include files are hashed, so a changed include draws them again; a .pu legacy activity diagram is left as written.
    Set-Content (Join-Path $guide 'talk.puml') -Value "@startuml`n!include people.iuml`nAlice -> Bob : Hello`n@enduml"
    Set-Content (Join-Path $guide 'people.iuml') -Value "participant Alice`nparticipant Bob"
    Copy-Item (Join-Path $guide 'talk.puml') (Join-Path $guide 'same.plantuml')
    Set-Content (Join-Path $guide 'cars.pu') -Value "@startuml`n(*) --> First`nFirst --> Second`n@enduml"
    $plantUml = @'
```{.plantuml #talk caption="The talk" width=60%}
Alice -> Bob : Hello
Bob --> Alice : Hi
```

![t](talk.puml)

![s](same.plantuml)

![c](cars.pu)
'@
    $pumlBefore = @(Get-Pictures).Count
    $puml = Invoke-Filter 'plantuml' $plantUml
    Write-Result ($puml.ExitCode -eq 0 -and $puml.Html -match '<figure[^>]*id="talk"' -and
        $puml.Html -match 'generated/canvasnet/plantuml-' -and $puml.Html -match 'generated/canvasnet/talk-' -and
        $puml.Html -match 'generated/canvasnet/same-' -and $puml.Html -match 'src="cars\.pu"' -and
        @(Get-Pictures).Count -eq $pumlBefore + 3) `
        'a plantuml block and .puml and .plantuml pictures are drawn; a .pu legacy activity diagram is left as written' "$($puml.Log)`n$($puml.Html)"
    Write-Result (@(Get-ChildItem -LiteralPath $cache -Filter '*.puml').Count -ge 1 -and
        $puml.Log.Contains('canvasnet.lua: cars.pu: ') -and $puml.Log -match 'it is left as written and not drawn') `
        'the text of a plantuml block is written to the cache folder, and a legacy activity diagram is a warning' $puml.Log
    $pumlStamp = Get-Stamp
    $pumlAgain = Invoke-Filter 'plantuml' $plantUml
    Write-Result ($pumlAgain.ExitCode -eq 0 -and (Get-Stamp) -eq $pumlStamp) 'a second run draws no PlantUML diagram again' $pumlAgain.Log
    Set-Content (Join-Path $guide 'people.iuml') -Value "participant Alice`nparticipant Carol`nparticipant Bob"
    $pumlChanged = Invoke-Filter 'plantuml' $plantUml
    Write-Result ($pumlChanged.ExitCode -eq 0 -and @(Get-Pictures).Count -eq $pumlBefore + 5) `
        'a changed !include file draws the PlantUML pictures that include it again' $pumlChanged.Log

    # --- MathML equations: code blocks and .mml pictures, drawn sharp and shown at their natural width ------------
    # A mathml code block becomes the picture (a figure with a caption); a .mml picture is drawn too. Both are drawn at
    # scale 2 and get the width of their natural size in em (style="width:...em" in HTML), so they show at the size of the
    # text; a picture in a sentence is also set inline on the text's baseline; an author's width is kept as written.
    Set-Content (Join-Path $guide 'ohm.mml') -Value (
        '<math xmlns="http://www.w3.org/1998/Math/MathML" display="block">' +
        '<mi>V</mi><mo>=</mo><mi>I</mi><mo>&InvisibleTimes;</mo><mi>R</mi></math>')
    $mathMl = @'
```{.mathml #quadratic caption="The quadratic formula"}
<math xmlns="http://www.w3.org/1998/Math/MathML" display="block">
  <mi>x</mi><mo>=</mo>
  <mfrac>
    <mrow><mo>&minus;</mo><mi>b</mi><mo>&PlusMinus;</mo><msqrt><msup><mi>b</mi><mn>2</mn></msup><mo>&minus;</mo><mn>4</mn><mi>a</mi><mi>c</mi></msqrt></mrow>
    <mrow><mn>2</mn><mi>a</mi></mrow>
  </mfrac>
</math>
```

![Ohm's law](ohm.mml)

![Ohm's law, wide](ohm.mml){width=50%}

By Ohm's law ![V equals I R](ohm.mml) the current follows.
'@
    $mmlBefore = @(Get-Pictures).Count
    $mml = Invoke-Filter 'mathml' $mathMl
    $ohmWidth = [regex]::Match($mml.Html, '<img\s+src="[^"]*generated/canvasnet/ohm-[^"]*"\s+style="width:([\d.]+)em"')
    $ohmInline = [regex]::Match($mml.Html, '<img\s+src="[^"]*generated/canvasnet/ohm-[^"]*"\s+style="display:inline;margin:0;vertical-align:(-[\d.]+em|0);width:([\d.]+)em"')
    Write-Result ($mml.ExitCode -eq 0 -and $mml.Html -match '<figure[^>]*id="quadratic"' -and
        $mml.Html -match 'generated/canvasnet/mathml-' -and $mml.Html -match 'generated/canvasnet/ohm-' -and
        $mml.Html -notmatch 'src="ohm\.mml"' -and @(Get-Pictures).Count -eq $mmlBefore + 2) `
        'a mathml block and a .mml picture are drawn (the same picture twice is drawn once)' "$($mml.Log)`n$($mml.Html)"
    Write-Result ($ohmWidth.Success -and [double]$ohmWidth.Groups[1].Value -gt 0 -and $mml.Html -match 'style="width:50(\.0)?%"' -and
        ([regex]::Matches($mml.Html, 'style="width:[\d.]+em"')).Count -eq 2 -and $mml.Html -notmatch '<img\s[^>]*\swidth="' -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.mml').Count -ge 1) `
        'equations show at their natural width in em, an author''s width is kept, and the block text is in the cache folder' $mml.Html
    Write-Result ($ohmInline.Success -and $ohmInline.Groups[2].Value -eq $ohmWidth.Groups[1].Value) `
        'an equation in a sentence is set inline on the text''s baseline at the same width' $mml.Html
    $mmlStamp = Get-Stamp
    $mmlAgain = Invoke-Filter 'mathml' $mathMl
    Write-Result ($mmlAgain.ExitCode -eq 0 -and (Get-Stamp) -eq $mmlStamp -and $mmlAgain.Html -eq $mml.Html) `
        'a second run draws no equation again and gives the same document' $mmlAgain.Log
    $mmlTheme = Invoke-Filter 'mathml-theme' '![e](ohm.mml){theme=dark}'
    Write-Result ($mmlTheme.ExitCode -ne 0 -and $mmlTheme.Log -match 'theme applies to Mermaid diagrams only') `
        'theme on an equation is an error' $mmlTheme.Log

    # --- LaTeX math: $...$ and $$...$$ drawn by default through the MathML path; canvasnet-math: false opts out ----
    # Pandoc's texmath writes the MathML the shim hands to the tool; inline math sits on the baseline, display math
    # does not; matrices, aligned equations, and cases render; with canvasnet-math: false the math is left to Pandoc.
    $latex = @'
The roots are $x=\frac{-b\pm\sqrt{b^2-4ac}}{2a}$ and $\alpha+\beta\text{ if }x$.

$$\sum_{i=1}^{n} i=\int_0^\infty e^{-x}dx$$

$$\begin{pmatrix}a&b\\c&d\end{pmatrix}$$

$$\begin{aligned}a&=b\\c&=d\end{aligned}$$

$$f(x)=\begin{cases}1&x>0\\0&x\le0\end{cases}$$
'@
    $texBefore = @(Get-Pictures).Count
    $tex = Invoke-Filter 'latex-math' $latex
    Write-Result ($tex.ExitCode -eq 0 -and @(Get-Pictures).Count -eq $texBefore + 6 -and $tex.Html -notmatch '<math' -and
        ([regex]::Matches($tex.Html, 'style="display:inline;margin:0;vertical-align:[^"]*width:[\d.]+em"')).Count -eq 2 -and
        ([regex]::Matches($tex.Html, '<img\s+src="[^"]*generated/canvasnet/mathml-[^"]*"\s+style="width:[\d.]+em"')).Count -eq 4) `
        'LaTeX math is drawn: inline on the baseline, display, matrix, aligned, and cases alike' "$($tex.Log)`n$($tex.Html)"
    $texOff = Invoke-Filter 'latex-math-off' "---`ncanvasnet-math: false`n---`nNot drawn: `$x^2`$."
    Write-Result ($texOff.ExitCode -eq 0 -and $texOff.Html -match 'math' -and $texOff.Html -notmatch 'generated/canvasnet') `
        'LaTeX math is left to Pandoc with canvasnet-math: false' $texOff.Html
    $texDefault = Invoke-Filter 'latex-math-default' 'Drawn by default: $x^2$.'
    Write-Result ($texDefault.ExitCode -eq 0 -and $texDefault.Html -match 'generated/canvasnet' -and $texDefault.Html -notmatch '<math') `
        'LaTeX math is drawn by default, without any metadata' $texDefault.Html

    # --- Vega-Lite and OpenSCAD blocks: a chart block is drawn, a model block only with .draw ------------------
    # A vega-lite block becomes the picture (a figure with a caption) drawn from a .vl.json file in the cache; an
    # openscad block marked .draw becomes a picture without the classes openscad and draw; a plain openscad block stays
    # code. A block has no folder, so a chart block that reads a data file or a model block that includes a file stops
    # the build with a message that says to link a picture instead.
    $chartAndModel = @'
```{.vega-lite #visits caption="Visits per day" scale=2}
{"data": {"values": [{"day": "Mon", "visits": 3}, {"day": "Tue", "visits": 5}]},
 "mark": "bar",
 "encoding": {"x": {"field": "day", "type": "nominal"}, "y": {"field": "visits", "type": "quantitative"}}}
```

```{.openscad .draw .wide view=iso size=320x240}
cube([10, 20, 5]);
```

```openscad
sphere(5);
```
'@
    $cmBefore = @(Get-Pictures).Count
    $cm = Invoke-Filter 'chart-model-blocks' $chartAndModel
    Write-Result ($cm.ExitCode -eq 0 -and $cm.Html -match '<figure[^>]*id="visits"' -and
        $cm.Html -match 'generated/canvasnet/vegalite-' -and
        $cm.Html -match '<img\s+src="[^"]*generated/canvasnet/scad-[^"]*"\s+class="wide"' -and
        $cm.Html -match '<pre class="openscad"><code>sphere\(5\);</code></pre>' -and
        $cm.Html -notmatch 'class="[^"]*\bdraw\b' -and @(Get-Pictures).Count -eq $cmBefore + 2 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.vl.json').Count -ge 1 -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.scad').Count -ge 1) `
        'a vega-lite block and an openscad .draw block are drawn, and a plain openscad block stays code' "$($cm.Log)`n$($cm.Html)"
    $cmStamp = Get-Stamp
    $cmAgain = Invoke-Filter 'chart-model-blocks' $chartAndModel
    Write-Result ($cmAgain.ExitCode -eq 0 -and (Get-Stamp) -eq $cmStamp -and $cmAgain.Html -eq $cm.Html) `
        'a second run draws no chart or model block again and gives the same document' $cmAgain.Log
    $chartBlockWithUrl = @'
```vega-lite
{"data": {"url": "sales.csv"}, "mark": "bar"}
```
'@
    $chartFile = Invoke-Filter 'chart-block-data-url' $chartBlockWithUrl
    Write-Result ($chartFile.ExitCode -ne 0 -and $chartFile.Log -match "reads the data file 'sales\.csv' at line 1, but a code block has no folder") `
        'a vega-lite block whose data.url names a local file stops the build with a hint to use a picture' $chartFile.Log
    $modelBlockWithInclude = @'
```{.openscad .draw}
cube(1);
include <lib.scad>
```
'@
    $modelFile = Invoke-Filter 'model-block-include' $modelBlockWithInclude
    Write-Result ($modelFile.ExitCode -ne 0 -and $modelFile.Log -match "includes 'lib\.scad' at line 2, but a code block has no folder") `
        'an openscad .draw block with an include stops the build with a hint to use a picture' $modelFile.Log

    # Pandoc runs the filters in command-line order, a defaults file's filters where its --defaults option is: with
    # "--defaults ... --lua-filter later.lua", canvasnet.lua sees the mermaid blocks first, and the later filter sees
    # only the blocks left as written. A small Lua filter that marks every code block it sees is the later filter here.
    Set-Content (Join-Path $root 'defaults.yaml') -Value "filters:`n  - docs/filters/canvasnet.lua"
    Set-Content (Join-Path $root 'observe.lua') -Value (
        'function CodeBlock(b) return pandoc.Para{ pandoc.Str("OBSERVED-" .. (b.text:match("^(%S+)") or "")) } end')
    Set-Content (Join-Path $guide 'order.md') -Value $blocks.Replace('X --> Y', 'X --> Y --> Z') -NoNewline
    Add-Content (Join-Path $guide 'order.md') -Value ("`n`n" + $journeys.Replace('![s](zoo.mmd)', ''))
    Push-Location $tree
    try {
        $orderLog = & dotnet pandoc --defaults (Join-Path $root 'defaults.yaml') --lua-filter (Join-Path $root 'observe.lua') `
            --from markdown --to html5 --resource-path docs/guide --output docs/guide/generated/order.html docs/guide/order.md 2>&1 |
            Out-String
        $orderCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    $orderHtml = Get-Content -LiteralPath (Join-Path $guide 'generated/order.html') -Raw -ErrorAction SilentlyContinue
    Write-Result ($orderCode -eq 0 -and $orderHtml -match 'OBSERVED-journey' -and $orderHtml -notmatch 'OBSERVED-flowchart' -and
        ([regex]::Matches($orderHtml, 'generated/canvasnet/mermaid-')).Count -eq 2) `
        'defaults-file filters run before a command-line filter, which sees only the unsupported blocks' "$orderLog`n$orderHtml"

    # --- SVG pictures: ones without local links are left alone, the others get a self-contained copy ------
    $svgDir = Join-Path $guide 'svg'
    New-Item -ItemType Directory -Force -Path $svgDir | Out-Null
    Copy-Item (Join-Path $guide 'x.png') (Join-Path $svgDir 'logo.png')
    Set-Content (Join-Path $svgDir 'flow.mmd') -Value "flowchart LR`n    A[Start] --> B[Done]`n    style A fill:#000000,color:#ffffff`n    style B fill:#000000,color:#ffffff"
    Set-Content (Join-Path $svgDir 'plain.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100"><rect width="200" height="100" fill="#cccccc"/>' +
        '<image href="https://example.com/logo.png" width="50" height="50"/><image href="#none" width="5" height="5"/></svg>')
    # The reported case: a drawing with text whose only links are photos by relative paths. Pandoc embeds it as a data:
    # URI, in which the relative links find nothing, so it must be shown through a self-contained copy
    Set-Content (Join-Path $svgDir 'photo.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100"><text x="10" y="20">Board</text>' +
        '<image href="logo.png" y="30" width="60" height="60"/></svg>')
    $composite = '<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="400" height="200" viewBox="0 0 400 200">' +
        "`n  <title>a frame drawn as vectors</title>`n" +
        '  <rect x="2" y="2" width="396" height="196" fill="none" stroke="#000000" stroke-width="4"/>' + "`n" +
        '  <text x="10" y="190" font-size="14">Composite</text>' + "`n" +
        '  <image href="flow.mmd" x="10" y="10" width="280" height="160"/>' + "`n" +
        '  <image xlink:href="logo.png" x="300" y="10" width="80" height="80"/>' + "`n</svg>"
    Set-Content (Join-Path $svgDir 'comp.svg') -Value $composite
    Set-Content (Join-Path $svgDir 'outer.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="400" height="200"><image href="comp.svg" width="400" height="200"/></svg>')
    Set-Content (Join-Path $svgDir 'hidden.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100"><defs><image id="h" href="flow.mmd" width="50" height="50"/></defs></svg>')
    function Get-Copies {
        if (Test-Path -LiteralPath $cache) {
            @(Get-ChildItem -LiteralPath $cache -Filter '*.svg' | Where-Object { $_.Name -notmatch '\.partial\.svg$' })
        }
        else {
            @()
        }
    }

    $plainSvg = Invoke-Filter 'svg-plain' '![p](svg/plain.svg){width=50%}'
    Write-Result ($plainSvg.ExitCode -eq 0 -and $plainSvg.Html -match 'src="svg/plain\.svg"' -and @(Get-Copies).Count -eq 0) `
        'an SVG picture without local links is left unchanged' "$($plainSvg.Log)`n$($plainSvg.Html)"

    $photo = Invoke-Filter 'svg-photo' '![p](svg/photo.svg){width=50%}'
    $photoSrc = [regex]::Match($photo.Html, 'src="(\.\./\.\./generated/canvasnet/photo-[0-9a-f]+\.svg)"').Groups[1].Value
    $photoCopy = if ($photoSrc) { Get-Content -LiteralPath (Join-Path (Split-Path $photo.HtmlPath) $photoSrc) -Raw } else { '' }
    Write-Result ($photo.ExitCode -eq 0 -and $photoCopy -match 'href="data:image/png;base64,' -and $photoCopy -notmatch 'logo\.png' -and
        $photoCopy -match '<text x="10" y="20">Board</text>') `
        'an SVG picture that links only a local PNG points at a self-contained copy that embeds the PNG' "$($photo.Log)`n$($photo.Html)"
    $photoLinks = [regex]::Matches($photoCopy, 'href="([^"]*)"') | ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -notmatch '^data:' }
    Write-Result (@($photoLinks).Count -eq 0) 'the self-contained copy has no relative link left' ($photoLinks -join ', ')

    $compDoc = '![c](svg/comp.svg){width=80%}'
    $comp = Invoke-Filter 'svg-comp' $compDoc
    $compSrc = [regex]::Match($comp.Html, 'src="(\.\./\.\./generated/canvasnet/comp-[0-9a-f]+\.svg)"').Groups[1].Value
    Write-Result ($comp.ExitCode -eq 0 -and $compSrc) 'a composite SVG picture points at a flattened copy' "$($comp.Log)`n$($comp.Html)"
    $copyPath = if ($compSrc) { Join-Path (Split-Path $comp.HtmlPath) $compSrc } else { '' }
    $copy = if ($copyPath -and (Test-Path -LiteralPath $copyPath)) { Get-Content -LiteralPath $copyPath -Raw } else { '' }
    # The diagram is spliced in as vector graphics (its ids carry the prefix cnv1-), so the only PNG picture left is the photo
    Write-Result ($copy -match 'href="data:image/png;base64,' -and $copy -notmatch 'href="flow\.mmd"' -and $copy -match 'id="cnv1-clip"' -and
        $copy -match '<title>a frame drawn as vectors</title>' -and $copy -match '<text x="10" y="190"') `
        'the copy has the diagram as vector graphics and keeps everything else' $copy
    Write-Result ($copy -notmatch 'logo\.png' -and ([regex]::Matches($copy, 'href="data:image/png;base64,')).Count -eq 1) `
        'the raster of the copy is embedded as a data: URI, so the copy needs no other file' $copy

    $svgStamp = (Get-Copies | Sort-Object Name | ForEach-Object { "$($_.Name):$($_.LastWriteTimeUtc.Ticks)" }) -join '|'
    $compAgain = Invoke-Filter 'svg-comp' $compDoc
    $svgStampAgain = (Get-Copies | Sort-Object Name | ForEach-Object { "$($_.Name):$($_.LastWriteTimeUtc.Ticks)" }) -join '|'
    Write-Result ($compAgain.ExitCode -eq 0 -and $svgStampAgain -eq $svgStamp) 'a second run flattens nothing again' $compAgain.Log
    $copies = @(Get-Copies).Count
    $scaled = Invoke-Filter 'svg-scale' '![c](svg/comp.svg){scale=2}'
    Write-Result ($scaled.ExitCode -eq 0 -and @(Get-Copies).Count -eq $copies + 1 -and $scaled.Html -notmatch 'scale=') `
        'scale draws a new copy and is consumed, not kept' "$($scaled.Log)`n$($scaled.Html)"
    Add-Content (Join-Path $svgDir 'flow.mmd') -Value '    B --> C[Again]'
    $changed = Invoke-Filter 'svg-comp' $compDoc
    Write-Result ($changed.ExitCode -eq 0 -and @(Get-Copies).Count -eq $copies + 2) `
        'a changed linked diagram flattens the drawing again' $changed.Log

    # The same drawing in another folder gets its own copy, which embeds the files of that folder
    $movedDir = Join-Path $guide 'svg-moved'
    New-Item -ItemType Directory -Force -Path $movedDir | Out-Null
    foreach ($file in 'comp.svg', 'flow.mmd', 'logo.png') {
        Copy-Item (Join-Path $svgDir $file) (Join-Path $movedDir $file)
    }
    $moved = Invoke-Filter 'svg-moved' '![c](svg-moved/comp.svg){width=80%}'
    $movedSrc = [regex]::Match($moved.Html, 'src="(\.\./\.\./generated/canvasnet/comp-[0-9a-f]+\.svg)"').Groups[1].Value
    $movedPath = if ($movedSrc) { Join-Path (Split-Path $moved.HtmlPath) $movedSrc } else { '' }
    $movedCopy = if ($movedPath -and (Test-Path -LiteralPath $movedPath)) { Get-Content -LiteralPath $movedPath -Raw } else { '' }
    Write-Result ($moved.ExitCode -eq 0 -and @(Get-Copies).Count -eq $copies + 3 -and $movedCopy -notmatch 'logo\.png' -and
        ([regex]::Matches($movedCopy, 'href="data:image/png;base64,')).Count -eq 1 -and $movedCopy -match 'id="cnv1-clip"') `
        'the same drawing in another folder gets its own copy, which embeds the files of that folder' "$($moved.Log)`n$movedCopy"
    $nested = Invoke-Filter 'svg-nested' '![o](svg/outer.svg)'
    Write-Result ($nested.ExitCode -eq 0 -and $nested.Html -match 'generated/canvasnet/outer-[0-9a-f]+\.svg') `
        'an SVG picture that links a composite SVG file is flattened' "$($nested.Log)`n$($nested.Html)"
    $hidden = Invoke-Filter 'svg-hidden' '![h](svg/hidden.svg)'
    Write-Result ($hidden.ExitCode -eq 0 -and $hidden.Html -match 'generated/canvasnet/hidden-[0-9a-f]+\.svg' -and
        $hidden.Log -match 'is not shown by the drawing' -and @(Get-ChildItem -LiteralPath $cache -Filter '*.plain').Count -eq 0) `
        'a drawing whose diagram is never shown gets a self-contained copy with a warning (it links a local file)' "$($hidden.Log)`n$($hidden.Html)"

    # The pre-scan reads the markup as the tool does: a ">" in a quoted attribute does not end the tag
    Set-Content (Join-Path $svgDir 'quoted.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100">' +
        '<image aria-label="a > b" data-note=''x > y'' href="flow.mmd" width="100" height="50"/></svg>')
    $quoted = Invoke-Filter 'svg-quoted' '![q](svg/quoted.svg)'
    Write-Result ($quoted.ExitCode -eq 0 -and $quoted.Html -match 'generated/canvasnet/quoted-[0-9a-f]+\.svg') `
        'a link after a quoted ">" in an image tag is found and flattened' "$($quoted.Log)`n$($quoted.Html)"

    # A link to a diagram that does not exist (directly, or in a nested SVG file) starts the tool, which reports it and
    # writes the self-contained copy (the drawing links a local file); a second build reuses the copy and shows the warning
    # again from the warnings kept with it, and creating the file flattens the drawing again
    Set-Content (Join-Path $svgDir 'gone.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100"><image href="gone.mmd" width="100" height="50"/></svg>')
    Set-Content (Join-Path $svgDir 'gone-outer.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100"><image href="gone-inner.svg" width="200" height="100"/></svg>')
    Set-Content (Join-Path $svgDir 'gone-inner.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100"><image href="gone-too.mmd" width="100" height="50"/></svg>')
    $gone = Invoke-Filter 'svg-gone' '![g](svg/gone.svg)'
    $goneSrc = [regex]::Match($gone.Html, 'generated/canvasnet/gone-[0-9a-f]+\.svg').Value
    Write-Result ($gone.ExitCode -eq 0 -and $goneSrc -and $gone.Log -match 'canvasnet\.lua: svg/gone\.svg: .*gone\.mmd') `
        'a link to a missing diagram starts the tool, which reports it as a warning' "$($gone.Log)`n$($gone.Html)"
    $goneAgain = Invoke-Filter 'svg-gone' '![g](svg/gone.svg)'
    Write-Result ($goneAgain.ExitCode -eq 0 -and $goneAgain.Html -match [regex]::Escape($goneSrc)) `
        'a second build reuses the copy of a drawing with a missing diagram' "$($goneAgain.Log)`n$($goneAgain.Html)"
    Write-Result ($goneAgain.ExitCode -eq 0 -and $goneAgain.Log -match 'canvasnet\.lua: svg/gone\.svg: .*gone\.mmd') `
        'the warning about a missing diagram is shown again from the warnings kept with the copy' $goneAgain.Log
    $goneNested = Invoke-Filter 'svg-gone-nested' '![g](svg/gone-outer.svg)'
    Write-Result ($goneNested.ExitCode -eq 0 -and $goneNested.Log -match 'gone-too\.mmd') `
        'a missing diagram linked by a nested SVG file is reported' "$($goneNested.Log)`n$($goneNested.Html)"
    Copy-Item (Join-Path $svgDir 'flow.mmd') (Join-Path $svgDir 'gone.mmd')
    $goneMade = Invoke-Filter 'svg-gone' '![g](svg/gone.svg)'
    Write-Result ($goneMade.ExitCode -eq 0 -and $goneMade.Html -match 'generated/canvasnet/gone-[0-9a-f]+\.svg' -and
        $goneMade.Html -notmatch [regex]::Escape($goneSrc)) `
        'creating the missing diagram flattens the drawing again (the cache noted it as missing)' "$($goneMade.Log)`n$($goneMade.Html)"

    # Image tags in a comment or a CDATA section are not markup: this drawing links no local file (checked below)
    Set-Content (Join-Path $svgDir 'commented.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100">' +
        '<!-- <image href="flow.mmd" width="50" height="50"/> -->' +
        '<style><![CDATA[ /* <image href="flow.mmd"/> */ rect { fill: #cccccc; } ]]></style>' +
        '<?note <image href="flow.mmd"/> ?><rect width="200" height="100"/></svg>')
    # A prefixed href outside the XLink namespace is not a link (checked below), but any prefix bound to
    # the XLink namespace is
    Set-Content (Join-Path $svgDir 'foreign-href.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" xmlns:foo="urn:example:foo" width="200" height="100">' +
        '<image foo:href="part.scad" width="50" height="50"/>' +
        '<g xmlns:xlink="urn:example:not-xlink"><image xlink:href="flow.mmd" width="50" height="50"/></g></svg>')
    Set-Content (Join-Path $svgDir 'other-prefix.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" xmlns:l="http://www.w3.org/1999/xlink" width="200" height="100">' +
        '<image l:href="flow.mmd" width="100" height="50"/></svg>')
    # A link is read as the tool reads it: cut at "?" or "#", then percent-decoded, so flow%2Emmd is the diagram
    Set-Content (Join-Path $svgDir 'encoded.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100"><image href="flow%2Emmd" width="100" height="50"/></svg>')
    $encoded = Invoke-Filter 'svg-encoded' '![e](svg/encoded.svg)'
    $encodedSrc = [regex]::Match($encoded.Html, 'src="(\.\./\.\./generated/canvasnet/encoded-[0-9a-f]+\.svg)"').Groups[1].Value
    $encodedCopy = if ($encodedSrc) { Get-Content -LiteralPath (Join-Path (Split-Path $encoded.HtmlPath) $encodedSrc) -Raw } else { '' }
    Write-Result ($encoded.ExitCode -eq 0 -and $encodedCopy -match 'id="cnv1-clip"' -and $encodedCopy -notmatch 'flow%2Emmd' -and
        $encodedCopy -notmatch 'data:image/png') `
        'a percent-encoded link to a diagram (flow%2Emmd) is flattened' "$($encoded.Log)`n$($encoded.Html)"
    $otherPrefix = Invoke-Filter 'svg-other-prefix' '![o](svg/other-prefix.svg)'
    Write-Result ($otherPrefix.ExitCode -eq 0 -and $otherPrefix.Html -match 'generated/canvasnet/other-prefix-[0-9a-f]+\.svg') `
        'an href under another prefix bound to the XLink namespace is found and flattened' "$($otherPrefix.Log)`n$($otherPrefix.Html)"

    # These drawings link no local file, so they are left unchanged and no copy is made
    $commented = Invoke-Filter 'svg-commented' '![c](svg/commented.svg)'
    Write-Result ($commented.ExitCode -eq 0 -and $commented.Html -match 'src="svg/commented\.svg"' -and
        @(Get-ChildItem -LiteralPath $cache -Filter 'commented-*.svg').Count -eq 0) `
        'an SVG whose diagram links are only in a comment, CDATA, or a processing instruction is left unchanged' `
        "$($commented.Log)`n$($commented.Html)"
    $foreign = Invoke-Filter 'svg-foreign-href' '![f](svg/foreign-href.svg)'
    Write-Result ($foreign.ExitCode -eq 0 -and $foreign.Html -match 'src="svg/foreign-href\.svg"' -and
        @(Get-ChildItem -LiteralPath $cache -Filter 'foreign-href-*.svg').Count -eq 0) `
        'an SVG whose only prefixed hrefs are outside the XLink namespace is left unchanged' `
        "$($foreign.Log)`n$($foreign.Html)"

    # WeasyPrint, which draws the HTML into the PDF, shows the flattened copy: its page is darker than the page of a
    # control document that shows the original drawing (whose diagram WeasyPrint cannot draw), and the control page
    # still shows the frame and the text that both have.
    $controlHtml = Join-Path $guide 'generated/svg-control.html'
    Set-Content -LiteralPath $controlHtml -Value '<p><img src="../svg/comp.svg" style="width: 80%" alt="c"></p>'
    $means = @{}
    Push-Location $tree
    try {
        foreach ($html in @{ flat = $comp.HtmlPath; control = $controlHtml }.GetEnumerator()) {
            $pdf = Join-Path $root "$($html.Key).pdf"
            $png = Join-Path $root "$($html.Key).png"
            & dotnet weasyprint $html.Value $pdf 2>&1 | Out-Null
            & $toolParts[0] @($toolParts | Select-Object -Skip 1) render $pdf --dpi 48 -o $png 2>&1 | Out-Null
            $colors = & $toolParts[0] @($toolParts | Select-Object -Skip 1) inspect colors $png --json 2>$null | Out-String
            $means[$html.Key] = if ($colors) { ($colors | ConvertFrom-Json).luma.mean } else { $null }
        }
    }
    finally {
        Pop-Location
    }
    Write-Result ($null -ne $means.flat -and $null -ne $means.control -and $means.flat -lt $means.control - 1 -and $means.control -lt 255) `
        'WeasyPrint draws the flattened diagram in the PDF, and the frame of the original' "flat $($means.flat), control $($means.control)"

    # The reported case end to end: Pandoc embeds the drawing that links a photo (--embed-resources), and WeasyPrint draws
    # the HTML. Through the self-contained copy the photo reaches the PDF, with no relative link that WeasyPrint cannot
    # resolve; the page is darker than the one of a control built without the filter, whose embedded drawing links the
    # photo by a relative path that WeasyPrint reports as "Not an absolute URI" (the reported bug).
    Set-Content -LiteralPath (Join-Path $guide 'svg-photo-embedded.md') -Value '![p](svg/photo.svg){width=50%}' -Encoding utf8
    $embedded = @{}
    Push-Location $tree
    try {
        foreach ($run in @{ flat = @('--lua-filter', 'docs/filters/canvasnet.lua'); control = @() }.GetEnumerator()) {
            # The HTML is written to the working directory, so the relative src the filter gives is also where Pandoc
            # finds the copy to embed
            $html = "svg-photo-embedded-$($run.Key).html"
            $pdf = Join-Path $root "photo-$($run.Key).pdf"
            $png = Join-Path $root "photo-$($run.Key).png"
            $pandocLog = & dotnet pandoc --from markdown --to html5 --standalone --embed-resources --metadata title=photo `
                --resource-path docs/guide @($run.Value) --output $html docs/guide/svg-photo-embedded.md 2>&1 | Out-String
            $weasyLog = & dotnet weasyprint $html $pdf 2>&1 | Out-String
            & $toolParts[0] @($toolParts | Select-Object -Skip 1) render $pdf --dpi 48 -o $png 2>&1 | Out-Null
            $colors = & $toolParts[0] @($toolParts | Select-Object -Skip 1) inspect colors $png --json 2>$null | Out-String
            $embedded[$run.Key] = [pscustomobject]@{
                Log  = "$pandocLog`n$weasyLog"
                Mean = $(if ($colors) { ($colors | ConvertFrom-Json).luma.mean } else { $null })
            }
        }
    }
    finally {
        Pop-Location
    }
    $embeddedProblems = { param($log) ($log -split "`n" | Where-Object { $_ -match 'Not an absolute URI|Could not fetch|ERROR' }) -join "`n" }
    Write-Result ($null -ne $embedded.flat.Mean -and $null -ne $embedded.control.Mean -and $embedded.flat.Mean -lt $embedded.control.Mean -and
        $embedded.control.Log -match 'Not an absolute URI' -and -not (& $embeddedProblems $embedded.flat.Log)) `
        'with --embed-resources, WeasyPrint draws the photo of the self-contained copy, which the original drawing loses' `
        "flat $($embedded.flat.Mean), control $($embedded.control.Mean)`nflat: $(& $embeddedProblems $embedded.flat.Log)`ncontrol: $(& $embeddedProblems $embedded.control.Log)"

    # --- Only what the tool draws starts it ---------------------------------------------------------------
    # The shim starts the tool only for a code block with one of the classes the tool draws (mermaid, plantuml, mathml,
    # vega-lite, vegalite), a code block with the class draw and one of the classes it draws only then (openscad), or a
    # local picture whose name ends in one of the suffixes it draws; --write-shim writes the lists from the tool's tables.
    # With a tool that cannot start, a document that does not need it builds, and one that does is a clear error.
    # (Pandoc lowercases the language of a bare fence, so the class Mermaid is written as an attribute, {.Mermaid}.)
    $saved = $env:CANVASNET_TOOL
    $env:CANVASNET_TOOL = 'no-such-program-canvasnet'
    try {
        $plainMarkdown = @(
            '![plain](x.png)', '![photo](photo.jpg)', '![bitmap](a.bmp)', '![scan](scan.tif)', '![icon](favicon.ico)',
            '![new](photo.avif)', '![bare](diagram)', '![page](mesh-shading.pdf#page=2)', '![query](t.vl.json?x)',
            '![web](https://example.com/a.scad)', "``````bash`necho hi`n``````", "``````yaml`na: 1`n``````",
            "``````csharp`nvar x = 1;`n``````", "``````text`nonly the text block`n``````", "``````{.Mermaid}`nflowchart LR`n``````",
            "``````openscad`ncube(1);`n``````", "``````json`n{`"mark`": `"bar`"}`n``````") -join "`n`n"
        $plain = Invoke-Filter 'plain' $plainMarkdown
        Write-Result ($plain.ExitCode -eq 0 -and $plain.Html.Contains('src="a.bmp"') -and $plain.Html.Contains('only the text block')) `
            'code blocks of other classes, rasters, extension-less, fragment, and remote pictures never start the tool' $plain.Log
        $missing = Invoke-Filter 'missing-tool' '![model](bad.scad)'
        Write-Result ($missing.ExitCode -ne 0 -and $missing.Log -match 'canvasnet\.lua: cannot run the canvasnet tool') `
            'a tool that cannot start is a clear error' $missing.Log
        $block = Invoke-Filter 'missing-tool-block' "``````mermaid`nflowchart LR`n  A --> B`n``````"
        Write-Result ($block.ExitCode -ne 0 -and $block.Log -match 'cannot run the canvasnet tool') `
            'one mermaid block starts the tool' $block.Log
        $pumlBlock = Invoke-Filter 'missing-tool-plantuml-block' "``````plantuml`nAlice -> Bob`n``````"
        Write-Result ($pumlBlock.ExitCode -ne 0 -and $pumlBlock.Log -match 'cannot run the canvasnet tool') `
            'one plantuml block starts the tool' $pumlBlock.Log
        $mmlBlock = Invoke-Filter 'missing-tool-mathml-block' "``````mathml`n<math><mi>x</mi></math>`n``````"
        Write-Result ($mmlBlock.ExitCode -ne 0 -and $mmlBlock.Log -match 'cannot run the canvasnet tool') `
            'one mathml block starts the tool' $mmlBlock.Log
        $vlBlock = Invoke-Filter 'missing-tool-vega-lite-block' "``````vega-lite`n{`"mark`": `"bar`"}`n``````"
        Write-Result ($vlBlock.ExitCode -ne 0 -and $vlBlock.Log -match 'cannot run the canvasnet tool') `
            'one vega-lite block starts the tool' $vlBlock.Log
        $scadBlock = Invoke-Filter 'missing-tool-openscad-block' "``````{.openscad .draw}`ncube(1);`n``````"
        Write-Result ($scadBlock.ExitCode -ne 0 -and $scadBlock.Log -match 'cannot run the canvasnet tool') `
            'one openscad .draw block starts the tool' $scadBlock.Log

        # The shim lists the classes the tool draws, and those it draws only together with the class draw
        $shimClasses = [System.IO.File]::ReadAllText((Join-Path $tree 'docs/filters/canvasnet.lua'))
        Write-Result ($shimClasses.Contains('local CLASSES = { "mermaid", "plantuml", "mathml", "vega-lite", "vegalite" }') -and
            $shimClasses.Contains('local DRAW_CLASSES = { "openscad" }')) `
            'the shim lists the code-block classes the tool draws, and openscad only with draw' $shimClasses

        # Every suffix the shim lists starts the tool, in any letter case; the list is the one the engine draws
        $shimSource = [System.IO.File]::ReadAllText((Join-Path $tree 'docs/filters/canvasnet.lua'))
        $suffixLine = [regex]::Match($shimSource, 'local SUFFIXES = \{([^}]*)\}')
        $suffixes = @([regex]::Matches($suffixLine.Groups[1].Value, '"([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
        Write-Result (($suffixes -join ' ') -ceq '.svg .vl.json .vl .scad .vsdx .vsdm .pptx .pdf .mmd .mermaid .puml .plantuml .pu .mml') `
            'the shim lists the picture suffixes the tool draws' ($suffixes -join ' ')
        $notStarted = @()
        foreach ($suffix in $suffixes) {
            foreach ($name in "fast$suffix", "FAST$($suffix.ToUpperInvariant())") {
                $run = Invoke-Filter 'missing-tool-suffix' "![x]($name)"
                if ($run.ExitCode -eq 0 -or $run.Log -notmatch 'cannot run the canvasnet tool') {
                    $notStarted += $name
                }
            }
        }
        Write-Result ($suffixes.Count -gt 0 -and $notStarted.Count -eq 0) 'every picture suffix the tool draws starts it' `
            "did not start for: $($notStarted -join ', ')"
    }
    finally {
        $env:CANVASNET_TOOL = $saved
    }

    # --- Whatever pandoc.pipe raises, the shim reports one clear message --------------------------------------
    # "pandoc lua" loads the shim with a stubbed pandoc.pipe that raises a string, a table without error_code, a table
    # whose error_code is not a number, a userdata, a table whose fields and text raise, and the failure tables of a
    # tool that ran (with and without a JSON error document). Each must be one "canvasnet.lua:" message, never a
    # secondary error such as "attempt to index".
    $harness = Join-Path $root 'pipe-errors.lua'
    Set-Content -LiteralPath $harness -Encoding utf8 -Value @'
local shim = arg[1]
FORMAT, PANDOC_SCRIPT_FILE = "html5", shim
dofile(shim)
local doc = pandoc.Pandoc({ pandoc.CodeBlock("flowchart LR", pandoc.Attr("", { "mermaid" })) })
local hostile = setmetatable({}, {
  __index = function() error("no fields here") end,
  __tostring = function() error("no text either") end,
})
local cases = {
  { "string", "spawn failed: no such file" },
  { "table-without-code", { command = "dotnet" } },
  { "text-code", { error_code = "1", output = "" } },
  { "userdata", io.stdout },
  { "hostile-table", hostile },
  { "exit-json", { command = "dotnet", error_code = 83,
    output = '{"ok":false,"error":{"code":"size-limit","message":"too big","hint":"use scale"}}' } },
  { "exit-silent", { command = "dotnet", error_code = 2, output = "not json" } },
}
for _, case in ipairs(cases) do
  pandoc.pipe = function() error(case[2], 0) end
  local ok, message = pcall(Pandoc, doc)
  print(case[1] .. "|" .. tostring(ok) .. "|" .. tostring(message):gsub("[\r\n]", " "))
end
'@
    $saved = $env:CANVASNET_TOOL
    Remove-Item -Path env:CANVASNET_TOOL -ErrorAction SilentlyContinue
    try {
        $pipeLog = & dotnet pandoc lua $harness (Join-Path $tree 'docs/filters/canvasnet.lua') 2>&1 | Out-String
    }
    finally {
        $env:CANVASNET_TOOL = $saved
    }
    $pipeResults = @{}
    foreach ($line in ($pipeLog -split "`r?`n")) {
        $fields = $line -split '\|', 3
        if ($fields.Count -eq 3) {
            $pipeResults[$fields[0]] = [pscustomobject]@{ Ok = $fields[1]; Message = $fields[2] }
        }
    }
    $cannotRun = "canvasnet.lua: cannot run the canvasnet tool ('dotnet canvasnet'): "
    $expected = [ordered]@{
        'string'             = "${cannotRun}spawn failed: no such file. Pin "
        'table-without-code' = "${cannotRun}table: "
        'text-code'          = "${cannotRun}table: "
        'userdata'           = "${cannotRun}file ("
        'hostile-table'      = "${cannotRun}an error that cannot be shown. Pin "
        'exit-json'          = 'canvasnet.lua: too big (use scale)'
        'exit-silent'        = 'canvasnet.lua: the canvasnet tool exited with code 2 and printed no message'
    }
    foreach ($case in $expected.Keys) {
        $result = $pipeResults[$case]
        Write-Result ($null -ne $result -and $result.Ok -eq 'false' -and $result.Message.StartsWith($expected[$case], [System.StringComparison]::Ordinal) -and
            $result.Message -notmatch 'attempt to') "a pandoc.pipe failure ($case) is one clear canvasnet.lua message" $pipeLog
    }

    # --- The shim and the command: protocol, --write-shim, one tool start, jobs ---------------------------
    # A copy of the shim of an older protocol is an error that names the command that writes it again.
    $shimText = [System.IO.File]::ReadAllText((Join-Path $tree 'docs/filters/canvasnet.lua'))
    $oldShim = $shimText -replace 'local PROTOCOL = "\d+"', 'local PROTOCOL = "0"'
    [System.IO.File]::WriteAllText((Join-Path $tree 'docs/filters/old-shim.lua'), $oldShim)
    $outdated = Invoke-Filter 'old-shim' '![model](t.scad)' -Filter 'docs/filters/old-shim.lua'
    Write-Result ($oldShim -ne $shimText -and $outdated.ExitCode -ne 0 -and $outdated.Log -match 'speaks protocol 0' -and
        $outdated.Log -match '--write-shim docs/filters/old-shim\.lua') `
        'an outdated shim (protocol 0) stops the build with the --write-shim command that fixes it' $outdated.Log

    # --write-shim writes the shim of this repository.
    $written = Join-Path $root 'written/canvasnet.lua'
    Push-Location $tree
    try {
        $writeLog = & $toolParts[0] @($toolParts | Select-Object -Skip 1) pandoc-filter --write-shim $written 2>&1 | Out-String
    }
    finally {
        Pop-Location
    }
    $writtenShim = if (Test-Path -LiteralPath $written) { [System.IO.File]::ReadAllText($written) -replace "`r`n", "`n" } else { '' }
    Write-Result ($writtenShim -ne '' -and $writtenShim -ceq ($shimText -replace "`r`n", "`n")) `
        '--write-shim writes the repository''s shim' $writeLog

    # The tool starts once per Pandoc run, however many pictures the document has: CANVASNET_TOOL runs a wrapper that
    # notes each start in a file and passes the bytes of standard input and output through unchanged. With
    # CANVASNET_JOBS=1 and =4 the same pictures (deleted in between, so both runs draw them) give the same HTML,
    # warnings, and cache files.
    $counter = Join-Path $root 'count.ps1'
    $starts = Join-Path $root 'starts.txt'
    Set-Content -LiteralPath $counter -Value @'
Add-Content -LiteralPath $args[0] -Value 'start'
$start = [System.Diagnostics.ProcessStartInfo]::new($args[1])
foreach ($arg in @($args | Select-Object -Skip 2)) { $start.ArgumentList.Add($arg) }
$start.UseShellExecute = $false
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$process = [System.Diagnostics.Process]::Start($start)
[Console]::OpenStandardInput().CopyTo($process.StandardInput.BaseStream)
$process.StandardInput.Close()
$stdout = [Console]::OpenStandardOutput()
$process.StandardOutput.BaseStream.CopyTo($stdout)
$stdout.Flush()
$process.WaitForExit()
exit $process.ExitCode
'@
    $wrapper = @((Get-Process -Id $PID).Path, '-NoProfile', '-File', $counter, $starts) + $toolParts
    $caption = "Gr$([char]0xFC)$([char]0xDF)e"
    $five = @"
![m](t.scad){define-h=11 view=front}

![c](t.vl.json){scale=3}

![e](echo.scad){view=top}

``````{.mermaid caption="$caption"}
flowchart LR
    Once1 --> Once2
``````

``````mermaid
flowchart TD
    Once3 --> Once4
``````
"@
    $runs = @{}
    $saved = $env:CANVASNET_TOOL
    try {
        $env:CANVASNET_TOOL = ($wrapper | ForEach-Object { '"' + $_ + '"' }) -join ' '
        foreach ($jobs in '1', '4') {
            Remove-Item -LiteralPath $starts -ErrorAction SilentlyContinue
            $before = @(Get-ChildItem -LiteralPath $cache -File | ForEach-Object Name)
            $env:CANVASNET_JOBS = $jobs
            $run = Invoke-Filter 'five' $five
            $new = @(Get-ChildItem -LiteralPath $cache -File | Where-Object { $before -notcontains $_.Name })
            $runs[$jobs] = [pscustomobject]@{
                Run    = $run
                Starts = $(if (Test-Path -LiteralPath $starts) { @(Get-Content -LiteralPath $starts).Count } else { 0 })
                Names  = (@($new | ForEach-Object Name | Sort-Object) -join "`n")
                Drawn  = @($new | Where-Object { $_.Name -match '\.png$' }).Count
            }
            $new | Remove-Item -Force
        }
    }
    finally {
        $env:CANVASNET_TOOL = $saved
        Remove-Item -Path env:CANVASNET_JOBS -ErrorAction SilentlyContinue
    }
    $one = $runs['1']
    $four = $runs['4']
    Write-Result ($one.Run.ExitCode -eq 0 -and $one.Starts -eq 1 -and $one.Drawn -eq 5 -and $one.Run.Html.Contains($caption)) `
        'a document with five pictures starts the tool exactly once' "starts $($one.Starts), drawn $($one.Drawn)`n$($one.Run.Log)"
    Write-Result ($four.Run.ExitCode -eq 0 -and $four.Starts -eq 1 -and $four.Run.Html -ceq $one.Run.Html -and
        $four.Run.Log -ceq $one.Run.Log -and $four.Names -ceq $one.Names -and $one.Names -ne '') `
        'CANVASNET_JOBS=1 and CANVASNET_JOBS=4 give the same HTML, warnings, and cache files' `
        "starts $($four.Starts)`njobs 1:`n$($one.Names)`njobs 4:`n$($four.Names)`n$($four.Run.Log)"

    # --- Diagnostics and failures -----------------------------------------------------------------------
    $echo = Invoke-Filter 'echo' '![model](echo.scad)'
    Write-Result ($echo.ExitCode -eq 0 -and $echo.Log -match 'canvasnet\.lua: echo\.scad: .*hello from the model') `
        'echo() output becomes a warning' $echo.Log
    $bad = Invoke-Filter 'bad' '![model](bad.scad)'
    Write-Result ($bad.ExitCode -ne 0 -and $bad.Log -match 'SCAD syntax error') `
        'a model that cannot be drawn stops the build with the tool message' $bad.Log

    # --- Attribute and path errors ------------------------------------------------------------------------
    $errors = [ordered]@{
        'size and scale together'    = @('![m](t.scad){size=800x600 scale=2}', 'both size and scale')
        'a bad size'                 = @('![m](t.scad){size=big}', 'WIDTHxHEIGHT')
        'view on a chart'            = @('![m](t.vl.json){view=top}', 'view applies to .scad models only')
        'page on a model'            = @('![m](t.scad){page=2}', 'page applies to')
        'dpi on a chart'             = @('![m](t.vl.json){dpi=96}', 'dpi applies to')
        'a bad page'                 = @('![m](slide.pptx){page=0}', 'counting from 1')
        'a fractional vsdx dpi'      = @('![m](davehoward-test4-connectors.vsdx){dpi=96.5}', 'a whole number')
        'a bad define name'          = @('![m](t.scad){define-1x=3}', 'variable name')
        'an out-of-range elevation'  = @('![m](t.scad){elevation=120}', 'elevation')
        'a missing file'             = @('![m](nothing-here.scad)', "cannot find 'nothing-here.scad' in the document's resource path")
        'theme on a model'           = @('![m](t.scad){theme=dark}', 'theme applies to Mermaid diagrams only')
        'a bad theme'                = @('![m](flow.mmd){theme=sepia}', 'write default, base, dark, forest or neutral')
        'a bad code block attribute' = @("``````{.mermaid page=2}`nflowchart LR`n    A --> B`n``````", "'mermaid block (flowchart LR)' has page=2")
    }
    foreach ($case in $errors.Keys) {
        $run = Invoke-Filter ('err-' + ($case -replace '\W', '-')) $errors[$case][0]
        Write-Result ($run.ExitCode -ne 0 -and $run.Log -match [regex]::Escape($errors[$case][1])) `
            "rejects $case" $run.Log
    }

    # --- Paths are resolved like Pandoc does; the filter has no containment rule --------------------------
    # An image src may leave the document's folder with "../" (the tree is docs/guide, so three levels up is
    # the temporary root), and an absolute src is used as it is.
    $upward = Invoke-Filter 'up-image' '![m](../../../outside.pdf){dpi=48}'
    Write-Result ($upward.ExitCode -eq 0 -and $upward.Html -match 'generated/canvasnet/outside-') `
        'a ../ image src outside the document folder renders' $upward.Log
    $abs = ((Join-Path $root 'outside.pdf') -replace '\\', '/')
    $absolute = Invoke-Filter 'abs-image' "![m](<$abs>){dpi=48}"
    Write-Result ($absolute.ExitCode -eq 0 -and $absolute.Html -match 'generated/canvasnet/outside-') `
        'an absolute image src renders' $absolute.Log

    # An include or data url that leaves its folder is followed and hashed; the tool's file-access policy
    # decides whether it may read it, and its default (like Pandoc) reads it, so the picture is drawn.
    $sub = Join-Path $guide 'esc'
    New-Item -ItemType Directory -Force -Path $sub | Out-Null
    Set-Content (Join-Path $guide 'outer.scad') -Value 'module outer() { cube([3, 3, 3]); }'
    Set-Content (Join-Path $guide 'outer.csv') -Value "k,v`na,1`nb,2"
    Set-Content (Join-Path $sub 'm.scad') -Value "include <../outer.scad>`ncube(5);"
    Set-Content (Join-Path $sub 'c.vl.json') -Value $urlSpec.Replace('URL', '../outer.csv')
    foreach ($dep in 'm.scad', 'c.vl.json') {
        $run = Invoke-Filter ('esc-dep-' + ($dep -replace '\W', '-')) "![x](esc/$dep)"
        Write-Result ($run.ExitCode -eq 0 -and $run.Html -match 'generated/canvasnet/') `
            "a dependency outside the folder is read by default ($dep)" $run.Log
    }

    # --- Opt-in file access: CANVASNET_FILE_ACCESS and CANVASNET_ROOTS ------------------------------------
    # Under a restrictive mode the same dependencies are denied by the tool, and the build stops.
    foreach ($dep in 'm.scad', 'c.vl.json') {
        $run = Invoke-FilterWith @{ CANVASNET_FILE_ACCESS = 'roots'; CANVASNET_ROOTS = $sub } ('esc-roots-' + ($dep -replace '\W', '-')) "![x](esc/$dep)"
        Write-Result ($run.ExitCode -ne 0 -and $run.Log -match 'denied') `
            "CANVASNET_FILE_ACCESS=roots refuses a dependency outside the roots ($dep)" $run.Log
    }

    # A drawing whose only link is a nested drawing outside the roots is not left to Pandoc: the flatten reports the
    # denied drawing and the build stops, while by default the nested drawing is embedded in a self-contained copy
    Set-Content (Join-Path $guide 'outer-inner.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20"><rect width="20" height="20" fill="red"/></svg>')
    Set-Content (Join-Path $sub 'n.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20"><image href="../outer-inner.svg" width="20" height="20"/></svg>')
    $nestOpen = Invoke-Filter 'esc-nested-svg' '![n](esc/n.svg)'
    Write-Result ($nestOpen.ExitCode -eq 0 -and $nestOpen.Html -match 'generated/canvasnet/n-[0-9a-f]+\.svg') `
        'a drawing that links only a plain nested drawing points at a self-contained copy by default' "$($nestOpen.Log)`n$($nestOpen.Html)"
    $nestDenied = Invoke-FilterWith @{ CANVASNET_FILE_ACCESS = 'roots'; CANVASNET_ROOTS = $sub } 'esc-nested-svg-roots' '![n](esc/n.svg)'
    Write-Result ($nestDenied.ExitCode -ne 0 -and $nestDenied.Log -match 'denied') `
        'CANVASNET_FILE_ACCESS=roots stops the build on a nested drawing outside the roots' $nestDenied.Log

    # CANVASNET_ROOTS is a list separated like PATH; the include is in the second folder
    $rootList = $sub + [System.IO.Path]::PathSeparator + $guide
    $listed = Invoke-FilterWith @{ CANVASNET_ROOTS = $rootList } 'esc-list' '![x](esc/m.scad)'
    Write-Result ($listed.ExitCode -eq 0 -and $listed.Html -match 'generated/canvasnet/') `
        'CANVASNET_ROOTS takes folders separated like PATH' $listed.Log

    # A relative CANVASNET_ROOTS folder is taken from the working directory (the tree), as its absolute form: it
    # allows the same include, reuses the picture drawn with the absolute form, and a relative folder that leaves
    # the include out denies it
    $absoluteRoot = Invoke-FilterWith @{ CANVASNET_ROOTS = $guide } 'esc-absolute-root' '![x](esc/m.scad)'
    $absoluteCount = @(Get-Pictures).Count
    $relativeRoot = Invoke-FilterWith @{ CANVASNET_ROOTS = 'docs/guide' } 'esc-relative-root' '![x](esc/m.scad)'
    $absoluteSrc = [regex]::Match($absoluteRoot.Html, 'generated/canvasnet/[^"]+').Value
    Write-Result ($absoluteRoot.ExitCode -eq 0 -and $relativeRoot.ExitCode -eq 0 -and $absoluteSrc -ne '' -and
        $relativeRoot.Html.Contains($absoluteSrc) -and @(Get-Pictures).Count -eq $absoluteCount) `
        'a relative CANVASNET_ROOTS folder allows what its absolute form allows, with the same picture' `
        "absolute: $($absoluteRoot.Log)`nrelative: $($relativeRoot.Log)"
    $relativeDenied = Invoke-FilterWith @{ CANVASNET_ROOTS = 'docs/guide/esc' } 'esc-relative-deny' '![x](esc/m.scad)'
    Write-Result ($relativeDenied.ExitCode -ne 0 -and $relativeDenied.Log -match 'SCAD include denied') `
        'a relative CANVASNET_ROOTS folder that leaves the include out denies it' $relativeDenied.Log

    # CANVASNET_ROOTS alone implies roots and passes --file-access roots explicitly, so it names the same picture as
    # CANVASNET_FILE_ACCESS=roots with the same folders
    $rootsExplicit = Invoke-FilterWith @{ CANVASNET_FILE_ACCESS = 'roots'; CANVASNET_ROOTS = $guide } 'esc-roots-explicit' '![x](esc/m.scad)'
    $rootsExplicitCount = @(Get-Pictures).Count
    $rootsExplicitSrc = [regex]::Match($rootsExplicit.Html, 'generated/canvasnet/[^"]+').Value
    Write-Result ($rootsExplicit.ExitCode -eq 0 -and $absoluteSrc -ne '' -and $rootsExplicitSrc -eq $absoluteSrc -and
        $rootsExplicitCount -eq $absoluteCount) `
        'CANVASNET_ROOTS alone passes the roots mode explicitly (the same picture as roots with the same folders)' `
        "roots only: $absoluteSrc; explicit: $rootsExplicitSrc`n$($rootsExplicit.Log)"

    # Under roots without CANVASNET_ROOTS the tool's default folders come from the working directory, so the filter
    # names them and the picture's name depends on them: the include is allowed from the tree, which holds it, and
    # the same document built from the model's folder, which does not, is drawn again and denied
    $wd = Join-Path $guide 'wd'
    New-Item -ItemType Directory -Force -Path $wd | Out-Null
    Set-Content (Join-Path $guide 'wd-outer.scad') -Value 'module wd_outer() { cube([2, 2, 2]); }'
    Set-Content (Join-Path $wd 'm.scad') -Value "include <../wd-outer.scad>`ncylinder(r = 3, h = 6);"
    $fromTree = Invoke-FilterWith @{ CANVASNET_FILE_ACCESS = 'roots' } 'wd-roots' '![x](wd/m.scad)'
    Write-Result ($fromTree.ExitCode -eq 0 -and $fromTree.Html -match 'generated/canvasnet/m-') `
        'roots without CANVASNET_ROOTS allows an include under the working directory' $fromTree.Log
    $env:CANVASNET_FILE_ACCESS = 'roots'
    Push-Location $wd
    try {
        $fromModel = & dotnet pandoc --from markdown --to html5 --resource-path .. --lua-filter ../../filters/canvasnet.lua `
            --output ../generated/wd-roots-moved.html ../wd-roots.md 2>&1 | Out-String
        $fromModelCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
        Remove-Item -Path env:CANVASNET_FILE_ACCESS -ErrorAction SilentlyContinue
    }
    Write-Result ($fromModelCode -ne 0 -and $fromModel -match 'SCAD include denied') `
        'roots without CANVASNET_ROOTS from another working directory does not reuse the picture and is denied' $fromModel

    # The variables are part of every picture's name: the same picture under roots is drawn again
    Invoke-Filter 'access-hash' '![m](t.scad)' | Out-Null
    $hashBefore = @(Get-Pictures).Count
    $hashed = Invoke-FilterWith @{ CANVASNET_FILE_ACCESS = 'roots' } 'access-hash' '![m](t.scad)'
    $hashAfter = @(Get-Pictures).Count
    Write-Result ($hashed.ExitCode -eq 0 -and $hashAfter -eq $hashBefore + 1) `
        'the file-access variables are part of the hash' "before $hashBefore, after $hashAfter`n$($hashed.Log)"

    # A picture the mode denies is only a warning of the tool, but it stops a restrictive build
    $deny = Join-Path $guide 'deny'
    New-Item -ItemType Directory -Force -Path $deny | Out-Null
    Copy-Item (Join-Path $guide 'x.png') (Join-Path $guide 'outside-pic.png')
    Set-Content (Join-Path $guide 'outside-flow.mmd') -Value "flowchart LR`n    A[Out] --> B[Side]"
    Set-Content (Join-Path $deny 'd.mmd') -Value "flowchart LR`n    A[Start] --> p@{ img: `"../outside-pic.png`", w: 40, h: 40, constraint: `"on`" }"
    Set-Content (Join-Path $deny 'f.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100"><image href="../outside-flow.mmd" width="50" height="50"/></svg>')
    $deniedRender = Invoke-FilterWith @{ CANVASNET_ROOTS = $deny } 'deny-render' '![d](deny/d.mmd)'
    Write-Result ($deniedRender.ExitCode -ne 0 -and $deniedRender.Log -match 'denied by CANVASNET_FILE_ACCESS/CANVASNET_ROOTS') `
        'a picture the mode denies stops the build (render)' $deniedRender.Log
    $markersBefore = @(Get-ChildItem -LiteralPath $cache -Filter '*.plain').Count
    $deniedFlatten = Invoke-FilterWith @{ CANVASNET_ROOTS = $deny } 'deny-flatten' '![f](deny/f.svg)'
    Write-Result ($deniedFlatten.ExitCode -ne 0 -and $deniedFlatten.Log -match 'denied by CANVASNET_FILE_ACCESS/CANVASNET_ROOTS' -and
        @(Get-ChildItem -LiteralPath $cache -Filter '*.plain').Count -eq $markersBefore -and
        @(Get-ChildItem -LiteralPath $cache -Filter 'f-*.svg').Count -eq 0) `
        'a picture the mode denies stops the build and leaves no marker (flatten)' $deniedFlatten.Log

    # A mistake in the variables stops the build before the tool runs
    $unknownMode = Invoke-FilterWith @{ CANVASNET_FILE_ACCESS = 'everything' } 'access-unknown' '![m](t.scad)'
    Write-Result ($unknownMode.ExitCode -ne 0 -and $unknownMode.Log -match "CANVASNET_FILE_ACCESS is 'everything'") `
        'an unknown CANVASNET_FILE_ACCESS stops the build' $unknownMode.Log
    $conflict = Invoke-FilterWith @{ CANVASNET_FILE_ACCESS = 'any'; CANVASNET_ROOTS = $guide } 'access-conflict' '![m](t.scad)'
    Write-Result ($conflict.ExitCode -ne 0 -and $conflict.Log -match 'CANVASNET_ROOTS cannot be used with CANVASNET_FILE_ACCESS=any') `
        'CANVASNET_ROOTS with CANVASNET_FILE_ACCESS=any stops the build' $conflict.Log

    # An absolute data url and a file: URI without a host are local files the tool reads, so they are hashed
    $absCsv = (Join-Path $root 'abs.csv') -replace '\\', '/'
    $fileUri = 'file://' + $(if ($absCsv.StartsWith('/')) { $absCsv } else { '/' + $absCsv })
    Set-Content (Join-Path $guide 'abs.vl.json') -Value $urlSpec.Replace('URL', $absCsv)
    Set-Content (Join-Path $guide 'uri.vl.json') -Value $urlSpec.Replace('URL', $fileUri)
    foreach ($case in @(@('abs', 'an absolute data url is hashed'), @('uri', 'a file: data url is hashed'))) {
        Set-Content (Join-Path $root 'abs.csv') -Value "k,v`na,1`nb,2"
        $absFirst = Invoke-Filter "data-$($case[0])" "![c]($($case[0]).vl.json)"
        $absBefore = @(Get-Pictures).Count
        Set-Content (Join-Path $root 'abs.csv') -Value "k,v`na,1`nb,$(7 + $case[0].Length)"
        $absRun = Invoke-Filter "data-$($case[0])" "![c]($($case[0]).vl.json)"
        $absAfter = @(Get-Pictures).Count
        Write-Result ($absFirst.ExitCode -eq 0 -and $absRun.ExitCode -eq 0 -and $absAfter -eq $absBefore + 1) $case[1] `
            "before $absBefore, after $absAfter`n$($absFirst.Log)`n$($absRun.Log)"
    }

    # An SVG drawing that links a diagram by an absolute path is composite, so it is flattened
    $absFlow = (Join-Path $svgDir 'flow.mmd') -replace '\\', '/'
    Set-Content (Join-Path $svgDir 'abs-link.svg') -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100"><image href="' + $absFlow + '" width="50" height="50"/></svg>')
    $absLink = Invoke-Filter 'svg-abs-link' '![a](svg/abs-link.svg)'
    Write-Result ($absLink.ExitCode -eq 0 -and $absLink.Html -match 'generated/canvasnet/abs-link-[0-9a-f]+\.svg') `
        'an SVG that links a diagram by an absolute path is flattened' "$($absLink.Log)`n$($absLink.Html)"

    # An include cycle ends in the filter, and the tool then reports the cycle.
    Set-Content (Join-Path $guide 'cyc-a.scad') -Value "include <cyc-b.scad>`ncube(3);"
    Set-Content (Join-Path $guide 'cyc-b.scad') -Value "include <cyc-a.scad>`ncube(2);"
    $cycle = Invoke-Filter 'cycle' '![m](cyc-a.scad)'
    Write-Result ($cycle.ExitCode -ne 0 -and $cycle.Log -match 'Include cycle' -and $cycle.Log -notmatch 'levels deep|limit is 512') `
        'an include cycle ends in the filter and fails with the tool''s message' $cycle.Log
    # --- Dependency limit ---------------------------------------------------------------------------------
    # A chart that names more data files than the filter hashes (512) must fail, not draw from a partial hash.
    $many = Join-Path $guide 'many'
    New-Item -ItemType Directory -Force -Path $many | Out-Null
    function New-ManyChart([int]$Count) {
        $layers = foreach ($n in 1..$Count) {
            Set-Content (Join-Path $many "d$n.csv") -Value "k,v`na,$n"
            '{"data":{"url":"d' + $n + '.csv"},"mark":"bar"}'
        }
        Set-Content (Join-Path $many "chart$Count.vl.json") -Value (
            '{"$schema":"https://vega.github.io/schema/vega-lite/v5.json","width":120,"height":80,"layer":[' +
            ($layers -join ',') + ']}')
    }
    New-ManyChart 513
    $over = Invoke-Filter 'many-over' '![c](many/chart513.vl.json)'
    Write-Result ($over.ExitCode -ne 0 -and $over.Log -match 'chart513\.vl\.json' -and
        $over.Log -match 'names 513 data files; the limit is 512') `
        'a chart with more than 512 data files fails naming the source and the limit' $over.Log
    New-ManyChart 512
    $at = Invoke-Filter 'many-at' '![c](many/chart512.vl.json)'
    # The filter must hash all 512; the tool then applies its own, lower data-file limit (MaxDataFiles), which is fine here.
    Write-Result (($at.ExitCode -eq 0 -or $at.Log -match 'MaxDataFiles') -and $at.Log -notmatch 'the limit is 512') `
        'a chart with exactly 512 data files is not rejected by the limit' $at.Log

    # The same limit for a model: the model plus 512 included files is 513 hashed files.
    foreach ($n in 1..512) {
        Set-Content (Join-Path $many "i$n.scad") -Value "module m$n() { cube($n); }"
    }
    Set-Content (Join-Path $many 'big.scad') -Value ((1..512 | ForEach-Object { "include <i$_.scad>" }) -join "`n")
    $bigModel = Invoke-Filter 'many-scad' '![m](many/big.scad)'
    Write-Result ($bigModel.ExitCode -ne 0 -and $bigModel.Log -match 'includes are more than 512 files') `
        'a model that includes too many files fails with the limit' $bigModel.Log
}
catch {
    $script:failures++
    Write-Host "FAIL  the test itself stopped: $_"
}
finally {
    if ($Keep) {
        Write-Host "Kept $root"
    }
    else {
        Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($script:failures -gt 0) {
    Write-Host "$($script:failures) check(s) FAILED"
    exit 1
}
Write-Host 'All checks passed'
# Expected tool failures above leave a nonzero $LASTEXITCODE that would otherwise become this script's exit code.
exit 0
