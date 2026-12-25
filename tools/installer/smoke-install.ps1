# 本文件须保持 UTF-8 BOM：Windows PowerShell 5.1 对无 BOM 文件按 ANSI 读，中文会破坏语法
# 安装包冒烟：静默安装 setup.exe，启动装出来的主程序，要求它存活一段时间。
#
# 背景：v0.2.0/v0.2.1 的安装包把主程序改名成 DevToolbox.exe，而 WinUI3 非打包应用按
#       「<exe 名>.pri」查找资源索引，装完启动即崩（0xC000027B）；当时只验证过构建输出，
#       没启动过安装产物。release.yml 在上传产物前调用本脚本，失败即阻断发布。
#
# 注意：静默安装会写当前用户的卸载注册表项与快捷方式（与真实安装同一 AppId），
#       只在一次性环境（CI runner）运行；检测到本机已有 DevToolbox 安装时拒绝运行。
param(
  [string] $Setup,                  # 要冒烟的 setup.exe
  [string] $AppDir,                 # 只冒烟一个现成的应用目录（跳过安装与卸载），用于自测
  [string] $InstallDir,             # 安装目录，默认 <TEMP>\dev-toolbox-installer-smoke
  [string] $MainExe = 'DevToolbox.App.exe',
  [int] $AliveSeconds = 15
)

$ErrorActionPreference = 'Stop'

# 短路径（8.3）转长路径。CI runner 的 %TEMP% 是 C:\Users\RUNNER~1\... 这种短形式，而 Inno 写进
# 快捷方式、进程映像路径里的都是长路径（C:\Users\runneradmin\...）——两边比较之前必须规范成同一种形式，
# 否则快捷明明指对了也会判失败（2026-12-25 首次干跑即因此误报）。路径不存在时取不到长路径，原样返回。
Add-Type -Namespace DevToolbox.Smoke -Name NativePath -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint buffer);
'@
function Get-LongPath([string] $Path) {
  if (-not $Path) { return $Path }
  $buffer = New-Object System.Text.StringBuilder 1024
  $len = [DevToolbox.Smoke.NativePath]::GetLongPathName($Path, $buffer, $buffer.Capacity)
  if ($len -gt 0 -and $len -lt $buffer.Capacity) { return $buffer.ToString() }
  return $Path
}
$uninstallKeys = @(
  'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{5F3E9A1B-8C42-4B7D-9A26-D14E0F5C7B31}_is1',
  'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{5F3E9A1B-8C42-4B7D-9A26-D14E0F5C7B31}_is1',
  'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{5F3E9A1B-8C42-4B7D-9A26-D14E0F5C7B31}_is1'
)

# 启动主程序并等待；存活返回 $null，否则返回失败原因（带事件日志里的崩溃签名）
function Test-AppAlive([string] $Dir) {
  if (-not (Test-Path (Join-Path $Dir $MainExe))) { return "安装目录没有 $MainExe" }
  $since = Get-Date
  $t0 = Get-Date
  $p = Start-Process -FilePath (Join-Path $Dir $MainExe) -WorkingDirectory $Dir -PassThru
  try {
    $null = $p.Handle
    $deadline = (Get-Date).AddSeconds($AliveSeconds)
    do { Start-Sleep -Milliseconds 500; $p.Refresh() } while (-not $p.HasExited -and (Get-Date) -lt $deadline)
    $p.Refresh()
    if ($p.HasExited) {
      $text = '启动 {0:N1}s 后退出，退出码 0x{1:X8}' -f ((Get-Date) - $t0).TotalSeconds, $p.ExitCode
      $event = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Id = 1000; StartTime = $since } -ErrorAction SilentlyContinue |
        Where-Object { $_.Message -match [regex]::Escape($MainExe) } | Select-Object -First 1
      if ($event) { $flat = $event.Message -replace '\s+', ' '; $text += '; 事件日志: ' + $flat.Substring(0, [Math]::Min(300, $flat.Length)) }
      return $text
    }
    Write-Host ('主程序存活 {0:N1}s：pid={1} hwnd={2} title=''{3}''' -f ((Get-Date) - $t0).TotalSeconds, $p.Id, $p.MainWindowHandle, $p.MainWindowTitle)
    return $null
  } finally {
    # 连同它拉起的 dev-toolbox.exe serve 一起结束（进程映像路径是长路径，$Dir 可能是短路径）。
    # 清理本身不能抛异常：finally 里抛出的异常会盖掉真实结果，所以整段兜住，只告警不失败。
    try {
      $dirLong = (Get-LongPath $Dir).TrimEnd('\') + '\'
      foreach ($proc in @(Get-Process -Name 'DevToolbox.App', 'dev-toolbox' -ErrorAction SilentlyContinue)) {
        $path = $null
        try { $path = $proc.Path } catch { $path = $null }   # 枚举之后进程恰好退出、或无权读取时取 Path 会抛
        if ($path -and (Get-LongPath $path).StartsWith($dirLong, [StringComparison]::OrdinalIgnoreCase)) {
          Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        }
      }
    } catch {
      Write-Warning "清理冒烟进程失败：$($_.Exception.Message)"
    }
  }
}

# 启动失败时的定位线索：主程序必须保持构建产物名，资源索引与运行时配置都必须与 exe 同名
function Get-LayoutGaps([string] $Dir) {
  $stem = [IO.Path]::GetFileNameWithoutExtension($MainExe)
  $stray = Get-ChildItem -Path $Dir -Filter "$(($stem -split '\.')[0])*.exe" | Where-Object { $_.Name -ne $MainExe }
  if ($stray) { "定位：目录里有 $($stray.Name -join '、')，主程序名与构建产物（$MainExe）不一致" }
  foreach ($ext in 'pri', 'runtimeconfig.json', 'deps.json') {
    if (-not (Test-Path (Join-Path $Dir "$stem.$ext"))) {
      "定位：安装目录缺 $stem.$ext（WinUI3 按 <exe 名>.pri 找资源索引，.NET 按 <exe 名>.runtimeconfig.json/.deps.json 找配置，主程序不能改名）"
    }
  }
}

$failure = $null
$installedHere = $false
try {
  if (-not $AppDir) {
    if (-not $Setup) { throw '需要 -Setup <setup.exe> 或 -AppDir <应用目录>' }
    foreach ($key in $uninstallKeys) {
      if (Get-ItemProperty -Path $key -ErrorAction SilentlyContinue) {
        throw "本机已安装 DevToolbox（$key），冒烟会顶掉它的卸载项与快捷方式；请在一次性环境运行"
      }
    }
    $Setup = (Resolve-Path $Setup).Path
    if (-not $InstallDir) { $InstallDir = Join-Path $env:TEMP 'dev-toolbox-installer-smoke' }
    if (Test-Path $InstallDir) { Remove-Item -Recurse -Force $InstallDir }
    "安装 $($Setup | Split-Path -Leaf) -> $InstallDir"
    $installer = Start-Process -FilePath $Setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$InstallDir`"" -Wait -PassThru
    if ($installer.ExitCode -ne 0) { throw "安装程序退出码 $($installer.ExitCode)" }
    $installedHere = $true
    $AppDir = $InstallDir

    # 快捷方式必须指向装出来的主程序（用户级与公共开始菜单都查）
    $programs = @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('CommonPrograms')) | Where-Object { $_ }
    $lnks = $programs | ForEach-Object { Join-Path $_ 'DevToolbox.lnk' } | Where-Object { Test-Path $_ }
    if (-not $lnks) { throw "开始菜单没有生成快捷方式（已查：$($programs -join '、')）" }
    $expected = Get-LongPath (Join-Path $InstallDir $MainExe)
    foreach ($lnk in $lnks) {
      $target = Get-LongPath ((New-Object -ComObject WScript.Shell).CreateShortcut($lnk).TargetPath)
      if (-not [string]::Equals($target.TrimEnd('\'), $expected.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
        throw "快捷方式 $lnk 指向 $target，应为 $expected"
      }
      "开始菜单快捷方式 $lnk -> $target"
    }
  }

  $failure = Test-AppAlive $AppDir
  if ($failure) {
    $gaps = @(Get-LayoutGaps $AppDir)
    throw ("主程序未存活：{0}{1}{2}" -f $failure, [Environment]::NewLine, ($gaps -join [Environment]::NewLine))
  }
  'PASS：安装产物可以启动'
} catch {
  $failure = $_.Exception.Message
} finally {
  if ($installedHere) {
    $uninstaller = Join-Path $InstallDir 'unins000.exe'
    if (Test-Path $uninstaller) {
      Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
    }
    Remove-Item -Recurse -Force $InstallDir -ErrorAction SilentlyContinue
  }
}
if ($failure) { "FAIL：$failure"; exit 1 }
exit 0
