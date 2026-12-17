# FN Boost — установщик.
#
# Запуск из CMD или PowerShell:
#   powershell -c "irm https://raw.githubusercontent.com/Kkillua23/FNBoost/main/install.ps1 | iex"
#
# Что делает: скачивает FNBoost.zip из последнего релиза на GitHub, проверяет SHA-256,
# ставит программу в %LOCALAPPDATA%\Programs\FNBoost (права администратора не нужны),
# создаёт ярлыки на рабочем столе и в «Пуске» и запускает FN Boost.
# Работает в обычном Windows PowerShell 5.1 и не требует менять ExecutionPolicy.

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

    # ---------------------------------------------------------------- console setup

    $Interactive = $true
    try { $Interactive = -not [Console]::IsOutputRedirected } catch { }

    $Width = 100
    try { if ([Console]::WindowWidth -gt 0) { $Width = [Console]::WindowWidth } } catch { }

    # 24-bit colours need virtual terminal mode; Windows Terminal has it, the classic console must be asked.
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

    # Windows Terminal fonts have braille and check marks; the classic console font may not.
    if ($env:WT_SESSION) {
        $Spin  = @('⠋', '⠙', '⠹', '⠸', '⠼', '⠴', '⠦', '⠧', '⠇', '⠏')
        $Glyph = @{ Ok = '✔'; Fail = '✖'; Down = '↓'; Line = '─' }
    } else {
        $Spin  = @('|', '/', '-', '\')
        $Glyph = @{ Ok = '√'; Fail = 'x'; Down = '↓'; Line = '─' }
    }

    $Esc    = [char]27
    $Purple = @(168, 85, 247)
    $Indigo = @(99, 102, 241)
    $Cyan   = @(34, 211, 238)
    $Green  = @(52, 211, 153)
    $Red    = @(248, 113, 113)
    $Yellow = @(251, 191, 36)
    $Gray   = @(148, 163, 184)
    $Dim    = @(71, 85, 105)
    $White  = @(241, 245, 249)

    function Paint([string]$Text, [int[]]$Rgb) {
        if (-not $Vt -or -not $Rgb) { return $Text }
        return "$Esc[38;2;$($Rgb[0]);$($Rgb[1]);$($Rgb[2])m$Text$Esc[0m"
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

    function Get-Gradient([double]$T) {
        if ($T -lt 0) { $T = 0 }
        if ($T -gt 1) { $T = 1 }
        if ($T -le 0.5) { $a = $Purple; $b = $Indigo; $k = $T / 0.5 }
        else { $a = $Indigo; $b = $Cyan; $k = ($T - 0.5) / 0.5 }
        return @(
            [int]($a[0] + ($b[0] - $a[0]) * $k),
            [int]($a[1] + ($b[1] - $a[1]) * $k),
            [int]($a[2] + ($b[2] - $a[2]) * $k)
        )
    }

    function Format-Size([double]$Bytes) {
        if ($Bytes -ge 1MB) { return '{0:N1} МБ' -f ($Bytes / 1MB) }
        if ($Bytes -ge 1KB) { return '{0:N0} КБ' -f ($Bytes / 1KB) }
        return '{0:N0} Б' -f $Bytes
    }

    # ---------------------------------------------------------------- logo

    function Show-Logo {
        $font = @{
            'F' = @('███████╗', '██╔════╝', '█████╗  ', '██╔══╝  ', '██║     ', '╚═╝     ')
            'N' = @('███╗   ██╗', '████╗  ██║', '██╔██╗ ██║', '██║╚██╗██║', '██║ ╚████║', '╚═╝  ╚═══╝')
            'B' = @('██████╗ ', '██╔══██╗', '██████╔╝', '██╔══██╗', '██████╔╝', '╚═════╝ ')
            'O' = @(' ██████╗ ', '██╔═══██╗', '██║   ██║', '██║   ██║', '╚██████╔╝', ' ╚═════╝ ')
            'S' = @('███████╗', '██╔════╝', '███████╗', '╚════██║', '███████║', '╚══════╝')
            'T' = @('████████╗', '╚══██╔══╝', '   ██║   ', '   ██║   ', '   ██║   ', '   ╚═╝   ')
            ' ' = @('  ', '  ', '  ', '  ', '  ', '  ')
        }
        $rows = foreach ($r in 0..5) {
            (('FN BOOST').ToCharArray() | ForEach-Object { $font[[string]$_][$r] }) -join ' '
        }
        $wide = $rows[0].Length

        Write-Host ''
        if ($Width -lt $wide + 4) {
            Say '  FN BOOST' $Purple 'Magenta'
        } elseif (-not $Vt) {
            $colors = 'Magenta', 'Magenta', 'Blue', 'Blue', 'Cyan', 'Cyan'
            for ($r = 0; $r -lt 6; $r++) { Write-Host ('  ' + $rows[$r]) -ForegroundColor $colors[$r] }
        } else {
            $full = [char]0x2588
            for ($r = 0; $r -lt 6; $r++) {
                $line = $rows[$r]
                $sb = New-Object System.Text.StringBuilder
                [void]$sb.Append('  ')
                for ($c = 0; $c -lt $line.Length; $c++) {
                    $ch = $line[$c]
                    if ($ch -eq ' ') { [void]$sb.Append(' '); continue }
                    $rgb = Get-Gradient ($c / [double]($wide - 1))
                    if ($ch -ne $full) { $rgb = @([int]($rgb[0] * 0.5), [int]($rgb[1] * 0.5), [int]($rgb[2] * 0.6)) }
                    [void]$sb.Append("$Esc[38;2;$($rgb[0]);$($rgb[1]);$($rgb[2])m$ch")
                }
                [void]$sb.Append("$Esc[0m")
                Write-Host $sb.ToString()
            }
        }
        Write-Host ''
        Say '  Безопасные твики для Fortnite: больше FPS, меньше input lag' $Gray 'Gray'
        Say "  github.com/$Repo" $Dim 'DarkGray'
        Write-Host ''
    }

    # ---------------------------------------------------------------- steps with a spinner

    function Write-StepResult([bool]$Ok, [string]$Title) {
        Clear-Line
        if ($Ok) { Say ('  ' + $Glyph.Ok + '  ') $Green 'Green' -NoNewline }
        else { Say ('  ' + $Glyph.Fail + '  ') $Red 'Red' -NoNewline }
        Say $Title $White 'White'
    }

    # Runs $Action in a background runspace and animates a spinner until it finishes.
    function Invoke-Step {
        param([string]$Title, [scriptblock]$Action, [hashtable]$Arguments = @{})

        $ps = [PowerShell]::Create()
        [void]$ps.AddScript($Action.ToString())
        foreach ($key in $Arguments.Keys) { [void]$ps.AddParameter($key, $Arguments[$key]) }
        $async = $ps.BeginInvoke()

        $timer = [Diagnostics.Stopwatch]::StartNew()
        $i = 0
        while (-not $async.IsCompleted -or ($Interactive -and $timer.ElapsedMilliseconds -lt 400)) {
            if ($Interactive) {
                Write-Host -NoNewline ("`r  " + (Paint $Spin[$i % $Spin.Count] (Get-Gradient (($i % 12) / 11.0))) + '  ' + (Paint $Title $Gray))
            }
            Start-Sleep -Milliseconds 80
            $i++
        }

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
            Write-StepResult $false $Title
            throw $failure
        }
        Write-StepResult $true $Title
        if ($result -and $result.Count -eq 1) { return $result[0] }
        return $result
    }

    # ---------------------------------------------------------------- download with a progress bar

    function Show-Progress([long]$Done, [long]$Total, [double]$Seconds) {
        $barWidth = 30
        $pct = 0
        if ($Total -gt 0) { $pct = [int][math]::Min(100, [math]::Floor($Done * 100.0 / $Total)) }
        $filled = [int][math]::Floor($barWidth * $pct / 100.0)
        $speed = 0
        if ($Seconds -gt 0.01) { $speed = $Done / $Seconds }
        $size = Format-Size $Done
        if ($Total -gt 0) { $size = (Format-Size $Done) + ' / ' + (Format-Size $Total) }
        $tail = '  {0,3}%  {1}  {2}/с   ' -f $pct, $size, (Format-Size $speed)

        if ($Vt) {
            $sb = New-Object System.Text.StringBuilder
            for ($i = 0; $i -lt $barWidth; $i++) {
                if ($i -lt $filled) { [void]$sb.Append((Paint '█' (Get-Gradient ($i / [double]($barWidth - 1))))) }
                else { [void]$sb.Append((Paint '░' $Dim)) }
            }
            Write-Host -NoNewline ("`r     " + $sb.ToString() + (Paint $tail $Gray))
        } else {
            Write-Host -NoNewline "`r     "
            Write-Host -NoNewline ('█' * $filled) -ForegroundColor Cyan
            Write-Host -NoNewline ('░' * ($barWidth - $filled)) -ForegroundColor DarkGray
            Write-Host -NoNewline $tail -ForegroundColor Gray
        }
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
        try {
            while (($read = $netStream.Read($buffer, 0, $buffer.Length)) -gt 0) {
                $output.Write($buffer, 0, $read)
                $done += $read
                if ($Interactive -and ($timer.ElapsedMilliseconds - $lastDraw) -ge 50) {
                    Show-Progress $done $total $timer.Elapsed.TotalSeconds
                    $lastDraw = $timer.ElapsedMilliseconds
                }
            }
        } finally {
            $output.Dispose()
            $netStream.Dispose()
            $response.Dispose()
        }
        if ($Interactive) {
            Show-Progress $done $total $timer.Elapsed.TotalSeconds
            Write-Host ''
        } else {
            Say ('     скачано ' + (Format-Size $done) + ' за ' + ('{0:N1}' -f $timer.Elapsed.TotalSeconds) + ' с') $Gray 'Gray'
        }
        if ($total -gt 0 -and $done -ne $total) { throw 'Загрузка оборвалась. Проверь интернет и попробуй ещё раз.' }
    }

    # ---------------------------------------------------------------- install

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

        [void](Invoke-Step ('Устанавливаю в ' + $InstallDir) {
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
        Say ('  ' + ($Glyph.Line * 56)) $Dim 'DarkGray'
        Say ('  ' + $Glyph.Ok + '  ') $Green 'Green' -NoNewline
        Say ("$AppName $($release.Tag) установлен!") $White 'White'
        Say ('     Папка:   ' + $InstallDir) $Gray 'Gray'
        Say  '     Ярлыки:  рабочий стол и меню «Пуск»' $Gray 'Gray'
        if (-not $launched) {
            Say '     Программа не запустилась сама — открой её ярлыком «FN Boost» на рабочем столе.' $Yellow 'Yellow'
        }
        Say ('  ' + ($Glyph.Line * 56)) $Dim 'DarkGray'
        Write-Host ''
    } catch {
        Write-Host ''
        Say ('  ' + $Glyph.Fail + '  Установка не удалась: ' + $_.Exception.Message) $Red 'Red'
        Say '     Проверь интернет и попробуй ещё раз. Или скачай FNBoost.zip вручную:' $Gray 'Gray'
        Say "     https://github.com/$Repo/releases/latest" $Cyan 'Cyan'
        Write-Host ''
    } finally {
        if (Test-Path -LiteralPath $tempZip) { Remove-Item -LiteralPath $tempZip -Force -ErrorAction SilentlyContinue }
        if ($cursorHidden) { try { [Console]::CursorVisible = $true } catch { } }
        if ($Vt) { Write-Host -NoNewline "$Esc[0m" }
    }
}
