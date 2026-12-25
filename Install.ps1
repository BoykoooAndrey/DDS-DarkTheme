#requires -Version 5.1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$packageRoot = $PSScriptRoot
$temporaryBuild = $null

try {
    $configPath = Join-Path $packageRoot 'config.psd1'
    $sourcePath = Join-Path $packageRoot 'DarkTreeCommand.cs'
    $manifestPath = Join-Path $packageRoot 'DdsDarkTheme.addin'

    foreach ($requiredFile in @($configPath, $sourcePath, $manifestPath)) {
        if (-not (Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
            throw "Не найден файл пакета: $requiredFile"
        }
    }

    $config = Import-PowerShellDataFile -LiteralPath $configPath
    if (-not $config.ContainsKey('DdsRoot') -or [string]::IsNullOrWhiteSpace([string]$config.DdsRoot)) {
        throw 'В config.psd1 не указан DdsRoot.'
    }

    $configuredPath = [Environment]::ExpandEnvironmentVariables([string]$config.DdsRoot)
    if (-not [System.IO.Path]::IsPathRooted($configuredPath)) {
        throw 'В config.psd1 укажите полный путь DdsRoot, например C:\DirectumLauncher\etc\_builds\DevelopmentStudio.'
    }
    $studioRoot = [System.IO.Path]::GetFullPath($configuredPath)
    $studioBin = Join-Path $studioRoot 'bin'
    $addinsDir = Join-Path $studioRoot 'AddIns'
    $studioExe = Join-Path $studioBin 'DevelopmentStudio.exe'
    $coreDll = Join-Path $studioBin 'ICSharpCode.Core.dll'

    foreach ($requiredFile in @($studioExe, $coreDll)) {
        if (-not (Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
            throw "Файл не найден: $requiredFile. Проверьте DdsRoot в config.psd1."
        }
    }
    if (-not (Test-Path -LiteralPath $addinsDir -PathType Container)) {
        throw "Папка AddIns не найдена: $addinsDir. Проверьте DdsRoot в config.psd1."
    }
    if (Get-Process -Name 'DevelopmentStudio' -ErrorAction SilentlyContinue) {
        throw 'Закройте все окна Development Studio и повторите установку.'
    }

    $frameworkPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
    $wpfPath = Join-Path $frameworkPath 'WPF'
    $compiler = Join-Path $frameworkPath 'csc.exe'
    $references = @(
        $coreDll,
        (Join-Path $frameworkPath 'System.Windows.Forms.dll'),
        (Join-Path $frameworkPath 'System.Drawing.dll'),
        (Join-Path $frameworkPath 'System.Xaml.dll'),
        (Join-Path $wpfPath 'WindowsBase.dll'),
        (Join-Path $wpfPath 'PresentationCore.dll'),
        (Join-Path $wpfPath 'PresentationFramework.dll')
    )
    foreach ($requiredFile in @($compiler) + $references) {
        if (-not (Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
            throw "Для сборки не найден файл: $requiredFile"
        }
    }

    # Проверяем конфигурацию расширения до записи в DDS.
    [xml]$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8
    $identityNode = $manifest.SelectSingleNode('/AddIn/Manifest/Identity')
    if ($null -eq $identityNode -or $identityNode.GetAttribute('name') -ne 'DdsDarkTheme') {
        throw 'Неверный идентификатор в DdsDarkTheme.addin.'
    }

    $temporaryBuild = Join-Path ([System.IO.Path]::GetTempPath()) ('DdsDarkTheme-build-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temporaryBuild | Out-Null
    $newDll = Join-Path $temporaryBuild 'DdsDarkTheme.dll'
    $compilerArgs = @('/nologo', '/target:library', "/out:$newDll")
    foreach ($reference in $references) {
        $compilerArgs += "/reference:$reference"
    }
    $compilerArgs += $sourcePath

    Write-Host "DDS: $studioRoot"
    Write-Host 'Сборка плагина...'
    & $compiler @compilerArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Ошибка компиляции (код $LASTEXITCODE). Установленные файлы не изменены."
    }
    if (-not (Test-Path -LiteralPath $newDll -PathType Leaf)) {
        throw 'Компилятор не создал DLL. Установленные файлы не изменены.'
    }
    $assemblyName = [System.Reflection.AssemblyName]::GetAssemblyName($newDll)
    if ($assemblyName.Name -ne 'DdsDarkTheme') {
        throw 'Собрана DLL с неожиданным именем сборки. Установленные файлы не изменены.'
    }

    # Предыдущие файлы сохраняем в профиле пользователя, отдельно от DDS.
    $destDll = Join-Path $addinsDir 'DdsDarkTheme.dll'
    $destManifest = Join-Path $addinsDir 'DdsDarkTheme.addin'
    $hadDll = Test-Path -LiteralPath $destDll -PathType Leaf
    $hadManifest = Test-Path -LiteralPath $destManifest -PathType Leaf
    $backupDir = $null
    if ($hadDll -or $hadManifest) {
        $backupBase = Join-Path $env:LOCALAPPDATA 'DdsDarkTheme\Backups'
        $backupName = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
        $backupDir = Join-Path $backupBase $backupName
        New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
        if ($hadDll) { Copy-Item -LiteralPath $destDll -Destination (Join-Path $backupDir 'DdsDarkTheme.dll') }
        if ($hadManifest) { Copy-Item -LiteralPath $destManifest -Destination (Join-Path $backupDir 'DdsDarkTheme.addin') }
    }

    # Повторно проверяем перед записью: DDS могли запустить во время сборки.
    if (Get-Process -Name 'DevelopmentStudio' -ErrorAction SilentlyContinue) {
        throw 'DDS была запущена во время сборки. Закройте её и повторите установку; файлы не изменены.'
    }

    try {
        Copy-Item -LiteralPath $newDll -Destination $destDll -Force
        Copy-Item -LiteralPath $manifestPath -Destination $destManifest -Force
        $expectedHash = (Get-FileHash -LiteralPath $newDll -Algorithm SHA256).Hash
        $actualHash = (Get-FileHash -LiteralPath $destDll -Algorithm SHA256).Hash
        if ($actualHash -ne $expectedHash) { throw 'Проверка скопированной DLL не пройдена.' }
    }
    catch {
        $installationError = $_
        try {
            if ($hadDll) { Copy-Item -LiteralPath (Join-Path $backupDir 'DdsDarkTheme.dll') -Destination $destDll -Force }
            elseif (Test-Path -LiteralPath $destDll) { Remove-Item -LiteralPath $destDll -Force }
            if ($hadManifest) { Copy-Item -LiteralPath (Join-Path $backupDir 'DdsDarkTheme.addin') -Destination $destManifest -Force }
            elseif (Test-Path -LiteralPath $destManifest) { Remove-Item -LiteralPath $destManifest -Force }
        }
        catch {
            throw "Ошибка установки: $installationError. Не удалось автоматически восстановить файлы: $_. Резервная копия: $backupDir"
        }
        throw "Ошибка установки: $installationError. Прежнее состояние восстановлено."
    }

    Write-Host ''
    Write-Host 'Плагин собран и установлен.' -ForegroundColor Green
    Write-Host "DLL: $destDll"
    if ($backupDir) { Write-Host "Резервная копия: $backupDir" }
    Write-Host 'Теперь можно запустить Development Studio.'
    Write-Host 'Настройки подсветки редактора кода установщик не изменяет.'
}
catch {
    Write-Host ''
    Write-Host "ОШИБКА: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    if ($temporaryBuild -and (Test-Path -LiteralPath $temporaryBuild)) {
        Remove-Item -LiteralPath $temporaryBuild -Recurse -Force -ErrorAction SilentlyContinue
    }
}
