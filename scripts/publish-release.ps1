# CI helper (UTF-8 with BOM): creates or updates the GitHub Release for a version tag.
param([string]$ProjectRoot = (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)))
$ErrorActionPreference = 'Stop'
$root = $ProjectRoot
$tag = if ($env:GITHUB_REF -like 'refs/tags/v*') { $env:GITHUB_REF.Substring(10) } else { 'v1.0.0' }
$version = $tag.TrimStart('v')
$zip = Get-ChildItem -LiteralPath (Join-Path $root 'dist') -Filter "PulsePad-$version-win-x64.zip" | Select-Object -First 1
if (-not $zip) { throw 'Release archive was not produced.' }
$notes = @"
PulsePad $version — 轻量、离线的 Windows XInput 手柄映射工作台。

## 主要功能
- **输入**：XInput 手柄 24 个输入（A/B/X/Y、LB/RB、LT/RT、Back/Start、L3/R3、十字键、左右摇杆四向），带 Raw HID 回退。
- **输出**：键盘按键与组合键（Ctrl/Alt/Shift/Win）、鼠标五键、滚轮、宏、摇杆控制鼠标。
- **触发方式**：按住 (Hold)、连发锁定 (Toggle：按一下开始连发并锁定，再按同一键停止，1–50 Hz)、按住连发 (Turbo：按住连发，松开即停)。
- **Shift 双层映射**：独立管理器任选激活键；按住激活键切到第二套映射。
- **宏**：多步骤键盘/鼠标序列，每步独立按住与间隔；单次执行 / 按住循环 / 按一下循环再按停止三种循环方式。
- **配置**：自动保存、新建/复制/重命名/删除、JSON 导入导出、损坏文件隔离恢复、3 个内置示例。

## 下载
- ``PulsePad-$version-win-x64.zip``：解压后双击 ``PulsePad.exe`` 即可运行，无需安装、无需联网、无需 .NET SDK（使用 Windows 10/11 自带的 .NET Framework 4.x）。

## 验证
- 128 项映射引擎/配置/服务/系统输入测试通过。
- 86 项 WinForms 界面与弹窗测试通过。
- 8 项打包 EXE 真实窗口验收通过。
- 空载工作集约 47 MB，私有内存约 25 MB。

## 说明与边界
- 独立原创实现，采用 MIT 许可，与 reWASD 无关联；不包含虚拟手柄输出、陀螺仪、触摸板、RGB 或原生 ``.rewasd`` 导入。
- 开发与测试环境没有物理 XInput 手柄，真实手柄到游戏的端到端响应尚未实测。
- 详细使用说明、配置文件字段与故障排查见仓库 [docs/使用说明.md](https://github.com/cyankaras/PulsePad/blob/main/docs/%E4%BD%BF%E7%94%A8%E8%AF%B4%E6%98%8E.md)。
"@
$notesFile = Join-Path $root 'build\release-notes.md'
[System.IO.File]::WriteAllText($notesFile, $notes, (New-Object System.Text.UTF8Encoding($false)))
& gh release view $tag --json isDraft,url *> $null
if ($LASTEXITCODE -eq 0) {
    & gh release edit $tag --title "PulsePad $version" --notes-file $notesFile --latest
    if ($LASTEXITCODE -ne 0) { throw 'Updating the existing GitHub Release failed.' }
    & gh release upload $tag $zip.FullName --clobber
    if ($LASTEXITCODE -ne 0) { throw 'Replacing the existing release asset failed.' }
} else {
    & gh release create $tag $zip.FullName --title "PulsePad $version" --notes-file $notesFile --latest
    if ($LASTEXITCODE -ne 0) { throw 'Creating the GitHub Release failed.' }
}
Write-Output ("Release published: " + $tag + " asset=" + $zip.Name + " (" + $zip.Length + " bytes)")
