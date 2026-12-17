# FN Boost — установщик.
#
# Запуск из CMD или PowerShell:
#   powershell -c "irm https://raw.githubusercontent.com/Kkillua23/FNBoost/main/install.ps1 | iex"
#
# Что делает: скачивает FNBoost.zip из последнего релиза на GitHub, проверяет SHA-256,
# ставит программу в %LOCALAPPDATA%\Programs\FNBoost (права администратора не нужны),
# создаёт ярлыки на рабочем столе и в «Пуске» и запускает FN Boost.
# Работает в обычном Windows PowerShell 5.1 и не требует менять ExecutionPolicy.
# В терминалах с поддержкой цвета (Windows Terminal, консоль Windows 10/11) — анимации,
# в остальных — простой цветной вывод.

& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'

    $Repo       = 'Kkillua23/FNBoost'
    $AppName    = 'FN Boost'
    $ExeName    = 'FNBoost.exe'
    $AssetName  = 'FNBoost.zip'
    $InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\FNBoost'

    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    } catch { }

    # ================================================================ console setup

    $Interactive = $true
    try { $Interactive = -not [Console]::IsOutputRedirected } catch { }

    $Width = 100
    try { if ([Console]::WindowWidth -gt 0) { $Width = [Console]::WindowWidth } } catch { }

    # 24-bit colour and cursor movement need virtual terminal mode; the classic console must be asked for it.
    $Vt = $false
    if ($Interactive) {
        if ($env:WT_SESSION) {
            $Vt = $true
        } else {
            try {
                if (-not ('FNBoostSetup.Native' -as [type])) {
                    Add-Type -Namespace FNBoostSetup -Name Native -MemberDefinition @'
[DllImport("kernel32.dll")] public static extern IntPtr GetStdHandle(int handle);
[DllImport("kernel32.dll")] public static extern bool GetConsoleMode(IntPtr handle, out uint mode);
[DllImport("kernel32.dll")] public static extern bool SetConsoleMode(IntPtr handle, uint mode);
'@
                }
                $handle = [FNBoostSetup.Native]::GetStdHandle(-11)
                $mode = [uint32]0
                if ([FNBoostSetup.Native]::GetConsoleMode($handle, [ref]$mode)) {
                    $Vt = [FNBoostSetup.Native]::SetConsoleMode($handle, [uint32]($mode -bor 4))
                }
            } catch {
                $Vt = $false
            }
        }
    }
    $Anim = $Vt

    # Modern terminal fonts have braille, eighth blocks and stars; the classic console font may not.
    $Fancy = [bool]($env:WT_SESSION -or $env:TERM_PROGRAM)
    if ($Fancy) {
        $Spin    = @('⠋', '⠙', '⠹', '⠸', '⠼', '⠴', '⠦', '⠧', '⠇', '⠏')
        $Glyph   = @{ Ok = '✔'; Fail = '✖'; Down = '↓' }
        $Spark   = @('✦', '✧', '•', '·')
        $Box     = @('╭', '╮', '╰', '╯', '─', '│')
        $Eighths = @(' ', '▏', '▎', '▍', '▌', '▋', '▊', '▉')
    } else {
        $Spin    = @('|', '/', '-', '\')
        $Glyph   = @{ Ok = '√'; Fail = 'x'; Down = '↓' }
        $Spark   = @('*', '+', '·', '.')
        $Box     = @('┌', '┐', '└', '┘', '─', '│')
        $Eighths = $null
    }

    $Esc    = [char]27
    $Reset  = "$Esc[0m"
    $Full   = [char]0x2588
    $Green  = @(52, 211, 153)
    $Red    = @(248, 113, 113)
    $Yellow = @(251, 191, 36)
    $Cyan   = @(34, 211, 238)
    $Gray   = @(148, 163, 184)
    $Dim    = @(71, 85, 105)
    $White  = @(241, 245, 249)

    function Esc-Rgb([double[]]$Rgb) { return "$Esc[38;2;$([int]$Rgb[0]);$([int]$Rgb[1]);$([int]$Rgb[2])m" }

    # Cyclic gradient purple -> indigo -> cyan -> purple, precomputed as escape strings so animation frames
    # are just array lookups. $Lut[level][hue]: level 0 = shaded, 1 = base, 2..4 = brighter towards white.
    $HueCount = 48
    $Lut = $null
    $Shim = $null
    if ($Vt) {
        $stops = @(@(168, 85, 247), @(99, 102, 241), @(34, 211, 238))
        $lift = @(-0.5, 0.0, 0.3, 0.6, 0.92)
        $Lut = New-Object 'object[]' $lift.Count
        for ($l = 0; $l -lt $lift.Count; $l++) {
            $row = New-Object 'string[]' $HueCount
            for ($h = 0; $h -lt $HueCount; $h++) {
                $x = $h * 3.0 / $HueCount
                $i = [int][math]::Floor($x)
                $k = $x - $i
                $a = $stops[$i % 3]
                $b = $stops[($i + 1) % 3]
                $rgb = New-Object 'double[]' 3
                for ($ch = 0; $ch -lt 3; $ch++) {
                    $v = $a[$ch] + ($b[$ch] - $a[$ch]) * $k
                    if ($lift[$l] -ge 0) { $v = $v + (255 - $v) * $lift[$l] } else { $v = $v * (1 + $lift[$l]) }
                    $rgb[$ch] = $v
                }
                $row[$h] = Esc-Rgb $rgb
            }
            $Lut[$l] = $row
        }
        # Grey -> white shimmer for step titles.
        $Shim = New-Object 'string[]' 5
        for ($l = 0; $l -lt 5; $l++) {
            $t = $l / 4.0
            $Shim[$l] = Esc-Rgb @((110 + 145 * $t), (122 + 133 * $t), (145 + 110 * $t))
        }
    }
    $DimEsc = Esc-Rgb @(51, 65, 85)

    function Paint([string]$Text, [int[]]$Rgb) {
        if (-not $Vt -or -not $Rgb) { return $Text }
        return (Esc-Rgb $Rgb) + $Text + $Reset
    }

    function Say {
        param([string]$Text = '', [int[]]$Rgb = $null, [string]$Fallback = 'Gray', [switch]$NoNewline)
        if ($Vt) { Write-Host -NoNewline:$NoNewline (Paint $Text $Rgb) }
        else { Write-Host -NoNewline:$NoNewline $Text -ForegroundColor $Fallback }
    }

    function Clear-Line {
        if (-not $Interactive) { return }
        if ($Vt) { Write-Host -NoNewline "`r$Esc[2K" }
        else { Write-Host -NoNewline ("`r" + (' ' * [math]::Max(1, $Width - 1)) + "`r") }
    }

    function Format-Size([double]$Bytes) {
        if ($Bytes -ge 1MB) { return '{0:N1} МБ' -f ($Bytes / 1MB) }
        if ($Bytes -ge 1KB) { return '{0:N0} КБ' -f ($Bytes / 1KB) }
        return '{0:N0} Б' -f $Bytes
    }

    # Gradient text: each character gets its own hue.
    function Get-GradientText([string]$Text, [int]$Level = 1, [int]$Shift = 0) {
        if (-not $Vt) { return $Text }
        $sb = New-Object System.Text.StringBuilder ($Text.Length * 20)
        for ($c = 0; $c -lt $Text.Length; $c++) {
            $hue = ([int][math]::Floor($c * 32.0 / [math]::Max(1, $Text.Length)) + $Shift) % $HueCount
            [void]$sb.Append($Lut[$Level][$hue]).Append($Text[$c])
        }
        return $sb.Append($Reset).ToString()
    }

    # Prints text a few characters at a time, like it is being typed.
    function Write-Typed([string]$Text, [string]$Color) {
        if (-not $Anim) { Write-Host $Text; return }
        Write-Host -NoNewline $Color
        for ($c = 0; $c -lt $Text.Length; $c += 3) {
            Write-Host -NoNewline $Text.Substring($c, [math]::Min(3, $Text.Length - $c))
            Start-Sleep -Milliseconds 8
        }
        Write-Host $Reset
    }

    # ================================================================ logo

    function Get-LogoRows {
        $font = @{
            'F' = @('███████╗', '██╔════╝', '█████╗  ', '██╔══╝  ', '██║     ', '╚═╝     ')
            'N' = @('███╗   ██╗', '████╗  ██║', '██╔██╗ ██║', '██║╚██╗██║', '██║ ╚████║', '╚═╝  ╚═══╝')
            'B' = @('██████╗ ', '██╔══██╗', '██████╔╝', '██╔══██╗', '██████╔╝', '╚═════╝ ')
            'O' = @(' ██████╗ ', '██╔═══██╗', '██║   ██║', '██║   ██║', '╚██████╔╝', ' ╚═════╝ ')
            'S' = @('███████╗', '██╔════╝', '███████╗', '╚════██║', '███████║', '╚══════╝')
            'T' = @('████████╗', '╚══██╔══╝', '   ██║   ', '   ██║   ', '   ██║   ', '   ╚═╝   ')
            ' ' = @('  ', '  ', '  ', '  ', '  ', '  ')
        }
        foreach ($r in 0..5) {
            (('FN BOOST').ToCharArray() | ForEach-Object { $font[[string]$_][$r] }) -join ' '
        }
    }

    # One frame of the logo, redrawn in place over the previous 6 lines.
    #   $Reveal - columns up to this one are visible (with a white scan line at the edge when $Scan)
    #   $Shine  - column of the moving highlight
    #   $Shift  - hue offset, makes the colours flow
    function Write-LogoFrame([string[]]$Rows, [double]$Reveal, [double]$Shine, [int]$Shift, [bool]$Scan) {
        $wide = $Rows[0].Length
        $scanEsc = "$Esc[38;2;255;255;255m"
        $sb = New-Object System.Text.StringBuilder 12000
        [void]$sb.Append("$Esc[6A")
        for ($r = 0; $r -lt 6; $r++) {
            [void]$sb.Append("`r$Esc[2K  ")
            $line = $Rows[$r]
            $prev = ''
            for ($c = 0; $c -lt $wide; $c++) {
                if ($c -gt $Reveal) { break }
                $ch = $line[$c]
                if ($ch -eq ' ') { [void]$sb.Append(' '); continue }
                if ($Scan -and ($Reveal - $c) -lt 2) {
                    $color = $scanEsc
                } else {
                    $hue = ([int][math]::Floor($c * 32.0 / $wide) + $Shift) % $HueCount
                    $d = [math]::Abs($c - $Shine)
                    $level = 1
                    if ($d -lt 2) { $level = 4 } elseif ($d -lt 4) { $level = 3 } elseif ($d -lt 7) { $level = 2 }
                    if ($ch -ne $Full) { $level = [math]::Max(0, $level - 1) }
                    $color = $Lut[$level][$hue]
                }
                # Only send a colour code when it changes: keeps each frame small so terminals keep up.
                if ($color -ne $prev) { [void]$sb.Append($color); $prev = $color }
                [void]$sb.Append($ch)
            }
            [void]$sb.Append($Reset).Append("`n")
        }
        Write-Host -NoNewline $sb.ToString()
    }

    function Show-Logo {
        $rows = @(Get-LogoRows)
        $wide = $rows[0].Length
        Write-Host ''
        if ($Width -lt $wide + 4) {
            Say '  FN BOOST' @(168, 85, 247) 'Magenta'
        } elseif (-not $Anim) {
            $colors = 'Magenta', 'Magenta', 'Blue', 'Blue', 'Cyan', 'Cyan'
            for ($r = 0; $r -lt 6; $r++) { Write-Host ('  ' + $rows[$r]) -ForegroundColor $colors[$r] }
        } else {
            Write-Host -NoNewline ("`n" * 6)
            # 1) scan line reveals the logo left to right
            for ($x = -2; $x -le $wide + 2; $x += 3) {
                Write-LogoFrame $rows $x -100 0 $true
                Start-Sleep -Milliseconds 10
            }
            # 2) a highlight sweeps across while the colours start flowing
            $shift = 0
            for ($s = -14; $s -le $wide + 14; $s += 3) {
                $shift = ($shift + 1) % $HueCount
                Write-LogoFrame $rows ($wide + 5) $s $shift $false
                Start-Sleep -Milliseconds 8
            }
            Write-LogoFrame $rows ($wide + 5) -100 $shift $false
        }
        Write-Host ''
        if ($Anim) {
            Write-Typed '  Безопасные твики для Fortnite: больше FPS, меньше input lag' (Esc-Rgb $Gray)
            Write-Typed "  github.com/$Repo" (Esc-Rgb $Dim)
        } else {
            Say '  Безопасные твики для Fortnite: больше FPS, меньше input lag' $Gray 'Gray'
            Say "  github.com/$Repo" $Dim 'DarkGray'
        }
        Write-Host ''
    }

    # ================================================================ steps with a spinner

    function Write-StepFrame([string]$Title, [int]$Tick) {
        $sb = New-Object System.Text.StringBuilder 2048
        [void]$sb.Append("`r$Esc[2K  ")
        [void]$sb.Append($Lut[3][($Tick * 2) % $HueCount]).Append($Spin[$Tick % $Spin.Count]).Append($Reset).Append('  ')
        $pos = (($Tick * 1.6) % ($Title.Length + 18)) - 9
        $prev = ''
        for ($c = 0; $c -lt $Title.Length; $c++) {
            $d = [math]::Abs($c - $pos)
            $lv = 0
            if ($d -lt 1.5) { $lv = 4 } elseif ($d -lt 3) { $lv = 3 } elseif ($d -lt 5) { $lv = 2 } elseif ($d -lt 7) { $lv = 1 }
            if ($Shim[$lv] -ne $prev) { [void]$sb.Append($Shim[$lv]); $prev = $Shim[$lv] }
            [void]$sb.Append($Title[$c])
        }
        $dots = @('   ', '.  ', '.. ', '...')[[int][math]::Floor($Tick / 4) % 4]
        [void]$sb.Append($Shim[1]).Append($dots).Append($Reset)
        Write-Host -NoNewline $sb.ToString()
    }

    function Write-StepResult([bool]$Ok, [string]$Title, [double]$Seconds) {
        Clear-Line
        $time = '{0:N1} с' -f $Seconds
        if ($Vt) {
            $mark = Paint $Glyph.Fail $Red
            if ($Ok) { $mark = Paint $Glyph.Ok $Green }
            Write-Host ('  ' + $mark + '  ' + (Paint $Title $White) + '  ' + (Paint $time $Dim))
        } else {
            if ($Ok) { Write-Host -NoNewline ('  ' + $Glyph.Ok + '  ') -ForegroundColor Green }
            else { Write-Host -NoNewline ('  ' + $Glyph.Fail + '  ') -ForegroundColor Red }
            Write-Host -NoNewline $Title -ForegroundColor White
            Write-Host ('  ' + $time) -ForegroundColor DarkGray
        }
    }

    # Runs $Action in a background runspace and animates the step line until it finishes.
    function Invoke-Step {
        param([string]$Title, [scriptblock]$Action, [hashtable]$Arguments = @{})

        $ps = [PowerShell]::Create()
        [void]$ps.AddScript($Action.ToString())
        foreach ($key in $Arguments.Keys) { [void]$ps.AddParameter($key, $Arguments[$key]) }
        $async = $ps.BeginInvoke()

        $timer = [Diagnostics.Stopwatch]::StartNew()
        $workSeconds = -1.0
        $minMs = 0
        if ($Interactive) { $minMs = 550 }
        $tick = 0
        while (-not $async.IsCompleted -or $timer.ElapsedMilliseconds -lt $minMs) {
            if ($async.IsCompleted -and $workSeconds -lt 0) { $workSeconds = $timer.Elapsed.TotalSeconds }
            if ($Anim) { Write-StepFrame $Title $tick }
            elseif ($Interactive) { Write-Host -NoNewline ("`r  " + $Spin[$tick % $Spin.Count] + '  ' + $Title) -ForegroundColor Gray }
            Start-Sleep -Milliseconds 40
            $tick++
        }
        if ($workSeconds -lt 0) { $workSeconds = $timer.Elapsed.TotalSeconds }

        $result = $null
        $failure = $null
        try {
            $result = $ps.EndInvoke($async)
            if ($ps.Streams.Error.Count -gt 0) { $failure = $ps.Streams.Error[0].Exception.Message }
        } catch {
            $inner = $_.Exception
            while ($inner.InnerException) { $inner = $inner.InnerException }
            $failure = $inner.Message
        } finally {
            $ps.Dispose()
        }

        if ($failure) {
            Write-StepResult $false $Title $workSeconds
            throw $failure
        }
        Write-StepResult $true $Title $workSeconds
        if ($result -and $result.Count -eq 1) { return $result[0] }
        return $result
    }

    # ================================================================ download with a progress bar

    # Animated bar: smooth eighth-block edge, gradient fill and a moving highlight.
    function Write-BarFrame([double]$Frac, [double]$ShownBytes, [long]$Total, [double]$Speed, [int]$Tick) {
        $w = 34
        $cells = $Frac * $w
        $fullCells = [int][math]::Floor($cells)
        $part = $cells - $fullCells
        $shine = (($Tick * 1.3) % ($w + 14)) - 7
        $sb = New-Object System.Text.StringBuilder 4096
        [void]$sb.Append("`r$Esc[2K     ")
        $prev = ''
        for ($c = 0; $c -lt $w; $c++) {
            $hue = [int][math]::Floor($c * 32.0 / $w)
            if ($c -lt $fullCells) {
                $d = [math]::Abs($c - $shine)
                $lv = 1
                if ($d -lt 1.5) { $lv = 4 } elseif ($d -lt 3) { $lv = 3 } elseif ($d -lt 5) { $lv = 2 }
                $color = $Lut[$lv][$hue]
                $glyphChar = [string]$Full
            } elseif ($c -eq $fullCells -and $Eighths -and $part -gt 0.12) {
                $color = $Lut[1][$hue]
                $glyphChar = $Eighths[[int][math]::Floor($part * 8)]
            } else {
                $color = $DimEsc
                $glyphChar = '░'
            }
            if ($color -ne $prev) { [void]$sb.Append($color); $prev = $color }
            [void]$sb.Append($glyphChar)
        }
        $pct = [int][math]::Floor($Frac * 100)
        [void]$sb.Append($Reset).Append('  ')
        [void]$sb.Append((Esc-Rgb $White)).Append(('{0,3}%' -f $pct))
        $size = Format-Size $ShownBytes
        if ($Total -gt 0) { $size = (Format-Size $ShownBytes) + ' / ' + (Format-Size $Total) }
        [void]$sb.Append((Esc-Rgb $Gray)).Append('  ').Append($size)
        [void]$sb.Append((Esc-Rgb $Cyan)).Append('  ').Append((Format-Size $Speed)).Append('/с')
        if ($Speed -gt 0 -and $Total -gt 0 -and $Frac -lt 1) {
            $eta = ($Total - $ShownBytes) / $Speed
            [void]$sb.Append((Esc-Rgb $Dim)).Append('  ещё ').Append(('{0:N0} с' -f [math]::Ceiling($eta)))
        }
        [void]$sb.Append($Reset)
        Write-Host -NoNewline $sb.ToString()
    }

    # Plain bar for consoles without colour support.
    function Write-SimpleBar([long]$Done, [long]$Total, [double]$Speed) {
        $w = 30
        $pct = 0
        if ($Total -gt 0) { $pct = [int][math]::Min(100, [math]::Floor($Done * 100.0 / $Total)) }
        $filled = [int][math]::Floor($w * $pct / 100.0)
        Write-Host -NoNewline "`r     "
        Write-Host -NoNewline ('█' * $filled) -ForegroundColor Cyan
        Write-Host -NoNewline ('░' * ($w - $filled)) -ForegroundColor DarkGray
        Write-Host -NoNewline ('  {0,3}%  {1}  {2}/с   ' -f $pct, (Format-Size $Done), (Format-Size $Speed)) -ForegroundColor Gray
    }

    function Save-WithProgress([string]$Url, [string]$OutFile) {
        $request = [Net.HttpWebRequest]::Create($Url)
        $request.UserAgent = 'FNBoost-Installer'
        $request.AllowAutoRedirect = $true
        $response = $request.GetResponse()
        $total = $response.ContentLength
        $netStream = $response.GetResponseStream()
        $output = [IO.File]::Create($OutFile)
        $buffer = New-Object byte[] 65536
        $done = [long]0
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $lastDraw = [long]-1000
        $shown = 0.0
        $tick = 0
        try {
            while (($read = $netStream.Read($buffer, 0, $buffer.Length)) -gt 0) {
                $output.Write($buffer, 0, $read)
                $done += $read
                if ($Interactive -and ($timer.ElapsedMilliseconds - $lastDraw) -ge 30) {
                    $speed = $done / [math]::Max(0.001, $timer.Elapsed.TotalSeconds)
                    if ($Anim -and $total -gt 0) {
                        $shown += ($done / [double]$total - $shown) * 0.35
                        Write-BarFrame $shown ($shown * $total) $total $speed $tick
                        $tick++
                    } elseif ($Anim) {
                        Write-BarFrame 0 $done $total $speed $tick
                        $tick++
                    } else {
                        Write-SimpleBar $done $total $speed
                    }
                    $lastDraw = $timer.ElapsedMilliseconds
                }
            }
        } finally {
            $output.Dispose()
            $netStream.Dispose()
            $response.Dispose()
        }
        $seconds = [math]::Max(0.001, $timer.Elapsed.TotalSeconds)
        $speed = $done / $seconds
        if ($total -gt 0 -and $done -ne $total) { throw 'Загрузка оборвалась. Проверь интернет и попробуй ещё раз.' }

        if ($Anim) {
            # The data is already here: let the bar glide to 100% and the highlight run over it once more.
            while ($shown -lt 0.999) {
                $shown += (1 - $shown) * 0.28
                if ((1 - $shown) -lt 0.004) { $shown = 1.0 }
                Write-BarFrame $shown ($shown * $done) $done $speed $tick
                $tick++
                Start-Sleep -Milliseconds 22
            }
            for ($k = 0; $k -lt 16; $k++) {
                Write-BarFrame 1.0 $done $done $speed $tick
                $tick++
                Start-Sleep -Milliseconds 22
            }
            Write-BarFrame 1.0 $done $done $speed -100
            Write-Host ('  ' + (Paint $Glyph.Ok $Green))
        } elseif ($Interactive) {
            Write-SimpleBar $done $done $speed
            Write-Host ''
        } else {
            Say ('     скачано ' + (Format-Size $done) + ' за ' + ('{0:N1}' -f $seconds) + ' с') $Gray 'Gray'
        }
    }

    # ================================================================ finale

    # A burst of sparks flying out from the centre, then erased.
    function Show-Burst {
        if (-not $Anim) { return }
        $w = [math]::Min(64, $Width - 6)
        $h = 5
        $cx = ($w - 1) / 2.0
        $cy = ($h - 1) / 2.0
        $rand = New-Object System.Random
        $particles = for ($i = 0; $i -lt 54; $i++) {
            $angle = $rand.NextDouble() * 2 * [math]::PI
            $speed = 0.35 + $rand.NextDouble() * 0.8
            , @(([math]::Cos($angle) * $speed), ([math]::Sin($angle) * $speed), $rand.Next($HueCount))
        }
        Write-Host -NoNewline ("`n" * $h)
        $frames = 22
        for ($f = 1; $f -le $frames; $f++) {
            $t = $f / [double]$frames
            $ease = 1 - (1 - $t) * (1 - $t)
            $age = [int][math]::Min(3, [math]::Floor($t * 4))
            $level = [math]::Max(1, 4 - $age)
            $grid = New-Object 'string[]' ($w * $h)
            foreach ($p in $particles) {
                $x = [int][math]::Round($cx + $p[0] * $ease * $cx * 1.1)
                $y = [int][math]::Round($cy + $p[1] * $ease * $cy * 1.7)
                if ($x -ge 0 -and $x -lt $w -and $y -ge 0 -and $y -lt $h) {
                    $grid[$y * $w + $x] = $Lut[$level][$p[2]] + $Spark[$age]
                }
            }
            $sb = New-Object System.Text.StringBuilder 8192
            [void]$sb.Append("$Esc[${h}A")
            for ($y = 0; $y -lt $h; $y++) {
                [void]$sb.Append("`r$Esc[2K  ")
                for ($x = 0; $x -lt $w; $x++) {
                    $cell = $grid[$y * $w + $x]
                    if ($cell) { [void]$sb.Append($cell) } else { [void]$sb.Append(' ') }
                }
                [void]$sb.Append($Reset).Append("`n")
            }
            Write-Host -NoNewline $sb.ToString()
            Start-Sleep -Milliseconds 28
        }
        Write-Host -NoNewline ("$Esc[${h}A" + ("`r$Esc[2K`n" * $h) + "$Esc[${h}A")
    }

    # Rounded box with a gradient border that slides in line by line.
    #   $Lines: array of @(text, rgb) pairs
    function Show-Box([object[]]$Lines) {
        $inner = 0
        foreach ($l in $Lines) { $inner = [math]::Max($inner, $l[0].Length) }
        $inner = [math]::Min($inner + 4, [math]::Max(20, $Width - 8))

        if (-not $Vt) {
            Write-Host ('  ' + ('─' * ($inner + 2))) -ForegroundColor DarkGray
            foreach ($l in $Lines) { Write-Host ('    ' + $l[0]) -ForegroundColor Gray }
            Write-Host ('  ' + ('─' * ($inner + 2))) -ForegroundColor DarkGray
            return
        }

        $span = $inner + 2
        $border = {
            param([string]$Text)
            $sb = New-Object System.Text.StringBuilder ($Text.Length * 20)
            for ($c = 0; $c -lt $Text.Length; $c++) {
                [void]$sb.Append($Lut[1][[int][math]::Floor($c * 32.0 / $span)]).Append($Text[$c])
            }
            $sb.Append($Reset).ToString()
        }
        $left = $Lut[1][0] + $Box[5] + $Reset
        $right = $Lut[1][31] + $Box[5] + $Reset

        $out = New-Object System.Collections.Generic.List[string]
        $out.Add('  ' + (& $border ($Box[0] + ($Box[4] * $inner) + $Box[1])))
        foreach ($l in $Lines) {
            $text = $l[0]
            if ($text.Length -gt $inner - 4) { $text = $text.Substring(0, $inner - 5) + '…' }
            $pad = ' ' * ($inner - 4 - $text.Length)
            $out.Add('  ' + $left + '  ' + (Paint $text $l[1]) + $pad + '  ' + $right)
        }
        $out.Add('  ' + (& $border ($Box[2] + ($Box[4] * $inner) + $Box[3])))

        foreach ($line in $out) {
            Write-Host $line
            if ($Anim) { Start-Sleep -Milliseconds 45 }
        }
    }

    # ================================================================ install

    $tempZip = Join-Path ([IO.Path]::GetTempPath()) ('FNBoost-' + [guid]::NewGuid().ToString('N') + '.zip')
    $cursorHidden = $false
    try {
        if ($Interactive) {
            try { [Console]::CursorVisible = $false; $cursorHidden = $true } catch { }
        }

        Show-Logo

        $release = Invoke-Step 'Ищу последнюю версию на GitHub' {
            param($Repo, $Asset)
            $ErrorActionPreference = 'Stop'
            [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
            $fallback = [pscustomobject]@{
                Tag    = 'latest'
                Url    = "https://github.com/$Repo/releases/latest/download/$Asset"
                Digest = $null
            }
            try {
                $r = Invoke-RestMethod -UseBasicParsing -Uri "https://api.github.com/repos/$Repo/releases/latest" `
                    -Headers @{ 'User-Agent' = 'FNBoost-Installer'; 'Accept' = 'application/vnd.github+json' }
            } catch {
                return $fallback  # API rate limit or hiccup: the direct "latest" link still works
            }
            $a = @($r.assets | Where-Object { $_.name -eq $Asset }) | Select-Object -First 1
            if (-not $a) { throw "В релизе $($r.tag_name) нет файла $Asset" }
            [pscustomobject]@{ Tag = $r.tag_name; Url = $a.browser_download_url; Digest = $a.digest }
        } @{ Repo = $Repo; Asset = $AssetName }
        Say ('     версия ' + $release.Tag) $Dim 'DarkGray'

        Say ('  ' + $Glyph.Down + '  ') $Cyan 'Cyan' -NoNewline
        Say ('Скачиваю ' + $AssetName) $White 'White'
        Save-WithProgress $release.Url $tempZip

        if ("$($release.Digest)" -match '^sha256:([0-9a-fA-F]{64})$') {
            $expected = $Matches[1].ToLowerInvariant()
            [void](Invoke-Step 'Проверяю целостность файла (SHA-256)' {
                param($Path, $Expected)
                $ErrorActionPreference = 'Stop'
                $sha = [Security.Cryptography.SHA256]::Create()
                $stream = [IO.File]::OpenRead($Path)
                try { $actual = -join ($sha.ComputeHash($stream) | ForEach-Object { $_.ToString('x2') }) }
                finally { $stream.Dispose(); $sha.Dispose() }
                if ($actual -ne $Expected) { throw 'Контрольная сумма не совпала — файл повреждён. Попробуй ещё раз.' }
            } @{ Path = $tempZip; Expected = $expected })
        }

        $running = @(Get-Process -Name 'FNBoost' -ErrorAction SilentlyContinue)
        if ($running.Count -gt 0) {
            [void](Invoke-Step 'Закрываю запущенный FN Boost' {
                param($Ids)
                $ErrorActionPreference = 'Stop'
                try { foreach ($id in $Ids) { Stop-Process -Id $id -Force } }
                catch { throw 'Закрой окно FN Boost и запусти установку ещё раз.' }
                Start-Sleep -Milliseconds 600
            } @{ Ids = @($running | ForEach-Object { $_.Id }) })
        }

        [void](Invoke-Step 'Устанавливаю в %LOCALAPPDATA%\Programs\FNBoost' {
            param($Zip, $Dir, $Exe)
            $ErrorActionPreference = 'Stop'
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $staging = $Dir + '.new'
            if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
            [IO.Compression.ZipFile]::ExtractToDirectory($Zip, $staging)
            if (-not (Test-Path -LiteralPath (Join-Path $staging $Exe))) { throw "В архиве нет $Exe" }
            if (Test-Path -LiteralPath $Dir) { Remove-Item -LiteralPath $Dir -Recurse -Force }
            $parent = Split-Path -Parent $Dir
            if (-not (Test-Path -LiteralPath $parent)) { [void](New-Item -ItemType Directory -Path $parent) }
            Move-Item -LiteralPath $staging -Destination $Dir
        } @{ Zip = $tempZip; Dir = $InstallDir; Exe = $ExeName })

        $exePath = Join-Path $InstallDir $ExeName

        [void](Invoke-Step 'Создаю ярлыки на рабочем столе и в «Пуске»' {
            param($Exe, $Dir, $Name)
            $ErrorActionPreference = 'Stop'
            $shell = New-Object -ComObject WScript.Shell
            $folders = @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))
            foreach ($folder in $folders) {
                if (-not $folder) { continue }
                $link = $shell.CreateShortcut((Join-Path $folder ($Name + '.lnk')))
                $link.TargetPath = $Exe
                $link.WorkingDirectory = $Dir
                $link.IconLocation = "$Exe,0"
                $link.Description = 'Безопасные твики для Fortnite'
                $link.Save()
            }
        } @{ Exe = $exePath; Dir = $InstallDir; Name = $AppName })

        $launched = $true
        try {
            [void](Invoke-Step 'Запускаю FN Boost (если Windows спросит — нажми «Да»)' {
                param($Exe, $Dir)
                $ErrorActionPreference = 'Stop'
                Start-Process -FilePath $Exe -WorkingDirectory $Dir
            } @{ Exe = $exePath; Dir = $InstallDir })
        } catch {
            $launched = $false
        }

        Write-Host ''
        Show-Burst
        $lines = @(
            , @(($Glyph.Ok + '  ' + $AppName + ' ' + $release.Tag + ' установлен!'), $Green)
            , @('', $null)
            , @(('Папка:   ' + $InstallDir), $Gray)
            , @('Ярлыки:  рабочий стол и меню «Пуск»', $Gray)
        )
        if (-not $launched) {
            $lines += , @('Открой программу ярлыком «FN Boost» на рабочем столе.', $Yellow)
        }
        Show-Box $lines
        Write-Host ''
        if ($Anim) {
            Write-Host ('  ' + (Get-GradientText 'Приятной игры и побольше FPS!' 3))
            Write-Host ''
        }
    } catch {
        Write-Host ''
        Say ('  ' + $Glyph.Fail + '  Установка не удалась: ' + $_.Exception.Message) $Red 'Red'
        Say '     Проверь интернет и попробуй ещё раз. Или скачай FNBoost.zip вручную:' $Gray 'Gray'
        Say "     https://github.com/$Repo/releases/latest" $Cyan 'Cyan'
        Write-Host ''
    } finally {
        if (Test-Path -LiteralPath $tempZip) { Remove-Item -LiteralPath $tempZip -Force -ErrorAction SilentlyContinue }
        if ($cursorHidden) { try { [Console]::CursorVisible = $true } catch { } }
        if ($Vt) { Write-Host -NoNewline $Reset }
    }
}
