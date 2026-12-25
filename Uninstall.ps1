#requires -Version 5.1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

try {
    $configPath = Join-Path $PSScriptRoot 'config.psd1'
    if (-not (Test-Path -LiteralPath $configPath -PathType Leaf)) {
        throw "Не найден файл настроек: $configPath"
    }
    $config = Import-PowerShellDataFile -LiteralPath $configPath
    if (-not $config.ContainsKey('DdsRoot') -or [string]::IsNullOrWhiteSpace([string]$config.DdsRoot)) {
        throw 'В config.psd1 не указан DdsRoot.'
    }
    $configuredPath = [Environment]::ExpandEnvironmentVariables([string]$config.DdsRoot)
    if (-not [System.IO.Path]::IsPathRooted($configuredPath)) {
        throw 'В config.psd1 укажите полный путь к папке DevelopmentStudio.'
    }
    $studioRoot = [System.IO.Path]::GetFullPath($configuredPath)
    $studioExe = Join-Path $studioRoot 'bin\DevelopmentStudio.exe'
    $addinsDir = Join-Path $studioRoot 'AddIns'
    if (-not (Test-Path -LiteralPath $studioExe -PathType Leaf) -or
        -not (Test-Path -LiteralPath $addinsDir -PathType Container)) {
        throw "Папка DDS не найдена или указана неверно: $studioRoot. Проверьте DdsRoot в config.psd1."
    }
    if (Get-Process -Name 'DevelopmentStudio' -ErrorAction SilentlyContinue) {
        throw 'Закройте все окна Development Studio и повторите удаление.'
    }

    $files = @(
        (Join-Path $addinsDir 'DdsDarkTheme.addin'),
        (Join-Path $addinsDir 'DdsDarkTheme.dll')
    )
    $existing = @($files | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
    if ($existing.Count -eq 0) {
        Write-Host 'Файлы плагина не найдены. Удалять нечего.' -ForegroundColor Yellow
    }
    else {
        # Сохраняем текущие файлы на случай необходимости вернуть плагин.
        $backupBase = Join-Path $env:LOCALAPPDATA 'DdsDarkTheme\UninstallBackups'
        $backupName = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
        $backupDir = Join-Path $backupBase $backupName
        New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
        foreach ($file in $existing) { Copy-Item -LiteralPath $file -Destination $backupDir }
        if (Get-Process -Name 'DevelopmentStudio' -ErrorAction SilentlyContinue) {
            throw 'DDS была запущена во время подготовки. Закройте её и повторите удаление; файлы не изменены.'
        }
        try {
            foreach ($file in $existing) { Remove-Item -LiteralPath $file -Force }
        }
        catch {
            $removeError = $_.Exception.Message
            try {
                foreach ($file in $existing) {
                    $saved = Join-Path $backupDir ([System.IO.Path]::GetFileName($file))
                    Copy-Item -LiteralPath $saved -Destination $file -Force
                }
            }
            catch {
                throw "Ошибка удаления: $removeError. Не удалось восстановить файлы автоматически: $($_.Exception.Message). Резервная копия: $backupDir"
            }
            throw "Ошибка удаления: $removeError. Файлы плагина восстановлены."
        }
        Write-Host 'Плагин удалён. При следующем запуске DDS тема плагина применяться не будет.' -ForegroundColor Green
        Write-Host "Резервная копия удалённых файлов: $backupDir"
    }
    Write-Host 'Настройки цветов редактора не изменены.'
}
catch {
    Write-Host "ОШИБКА: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
