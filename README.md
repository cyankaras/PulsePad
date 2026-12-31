# PulsePad 手柄映射工作台

[![Version](https://img.shields.io/badge/version-1.0.0-47e3ba)](#下载)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078d4)](#下载与运行)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.x-512bd4)](#从源码构建)
[![Tests](https://img.shields.io/badge/tests-128%20engine%20%2B%2086%20UI-brightgreen)](#验证)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

PulsePad 是一款为 Windows 10 / 11 设计的轻量、离线 XInput 手柄映射工具：把 Xbox 风格手柄的按键、扳机与摇杆转换为键盘按键、鼠标按键、滚轮、鼠标移动或宏序列。它采用原生 .NET Framework WinForms 实现，单进程、单文件，**不注入游戏、不安装驱动、不联网**，空载工作集约 **47 MB**。

> 独立实现。不是 reWASD 的官方版本、安装包或完整克隆；不包含 reWASD 的代码、品牌或资源。功能边界见[使用说明](docs/使用说明.md)。

![PulsePad 映射工作台](docs/screenshots/映射工作台.png)

## 功能亮点

| 模块 | 能力 |
| --- | --- |
| 输入 | XInput 手柄 24 个输入：A / B / X / Y、LB / RB、LT / RT、Back / Start、L3 / R3、十字键四向、左右摇杆四向；附带 Raw HID 回退 |
| 键盘 / 鼠标输出 | 任意键盘按键与组合键（Ctrl / Alt / Shift / Win 修饰）、鼠标五键、滚轮上下 |
| 按住 (Hold) | 按住保持输出，松开立即释放 |
| 连发锁定 (Toggle) | **按一下开始连发并锁定，再按同一手柄键停止**；频率 1–50 Hz；停止映射、切换配置或拔掉手柄自动复位 |
| 按住连发 (Turbo) | 按住期间按 1–50 Hz 连续脉冲，松开立即停止 |
| 基础映射与 Shift 映射 | 列表顶部两个清晰页签；独立的「Shift 激活键」管理器，可任选按键 / 扳机 / 摇杆方向作为激活键，按住时整套映射切到第二层 |
| 宏 | 多步骤键盘 / 鼠标序列、每步独立按住与间隔时间；**单次执行 / 按住循环 / 按一下循环再按停止** 三种模式 |
| 摇杆控制鼠标 | 左右摇杆独立开关、敏感度、死区、响应曲线、反转 Y 轴、实时位置与输出预览 |
| 配置管理 | 自动保存、新建、切换、复制、重命名、删除、JSON 导出 / 导入、损坏文件隔离恢复、3 个内置示例 |
| 体验 | 现代深色原生界面、手柄实时高亮、悬停提示不闪烁、完整可滚动使用指南、可选开机启动 |

## 下载与运行

1. 在仓库右侧 **Releases** 下载 `PulsePad-1.0.0-win-x64.zip`（约 117 KB），或从 `dist/` 获取。
2. 解压到任意可写目录，双击 `PulsePad.exe`。无需安装、无需 .NET SDK、无需联网。
3. 用 USB 或无线接收器连接支持 XInput 的手柄；在「映射工作台」选择按键并分配输出，然后点击右上角 **启动映射**。

> 需要系统自带 .NET Framework 4.x（Windows 10 1803+ 默认包含）。首次启动会在程序目录生成 `data/profiles.json` 保存配置。

![宏编辑器 — 按一下循环 · 再按停止](docs/screenshots/宏编辑器.png)

更多截图：[使用指南](docs/screenshots/使用指南.png) · [Shift 激活键管理器](docs/screenshots/Shift激活键管理器.png) · [连发锁定 Toggle 弹窗](docs/screenshots/连发锁定Toggle.png) · [摇杆与鼠标](docs/screenshots/摇杆与鼠标.png)

## 快速上手

### 1. 基本映射
1. 点击手柄示意图上的按键，或下方列表中的输入行。
2. 点击输出框，在弹窗选择「键盘按键 / 鼠标按键 / 滚轮 / 宏」并保存。
3. 在「触发方式」选择：
   - **按住 (Hold)**：按住输出，松开释放。
   - **连发锁定 (Toggle)**：按一下开始连发并锁定，再按同一手柄键停止；右侧可设 1–50 Hz。
   - **按住连发 (Turbo)**：按住时连发，松开停止。

### 2. Shift 映射（两层按键）
1. 先在「基础映射」页签分配平时使用的输出。
2. 点击页签右侧「＋ 添加激活键…」，在弹出的 **Shift 激活键** 管理器点击一个或多个输入使其变紫，然后「保存设置」。
3. 点击「Shift 映射」页签，为需要的输入分配第二套输出。
4. 启动映射后：按住激活键 → 使用 Shift 映射；松开 → 恢复基础映射。激活键本身不输出普通按键。

### 3. 宏：一键循环
1. 映射输出类型选择「宏」→「＋ 新建宏…」。
2. 添加步骤，设置按键、按住 (ms) 与间隔 (ms)。
3. 在顶部「循环方式」选择 **「按一下循环 · 再按停止」**，保存宏与映射。
4. 启动映射后，按一下绑定键开始循环（松开手柄仍继续）；再按同一键一次立即停止并释放当前步骤按键。

## 验证

| 验证 | 结果 | 说明 |
| --- | --- | --- |
| 映射引擎 / 配置 / 服务 / 系统输入 | **128 项通过** | 键盘鼠标滚轮、修饰键、Toggle 连发锁定相位、Turbo、死区迟滞、Shift 层、宏循环与停止、配置恢复、真实 `SendInput` F13 按下释放 |
| WinForms 界面与弹窗 | **86 项通过** | 布局不重叠、24 输入命中、指南多尺寸滚动、悬停无重绘与 Tooltip 缓存、Toggle 弹窗、宏循环方式三态、Shift 管理器、配置持久化 |
| 打包 EXE 实机验收 | **8 项通过** | 独立进程原生窗口操作：切换页签、打开 Shift 管理器、选 LB 保存、重开取消并确认配置写入 |
| 内存空载（3 次平均） | **47.20 MB 工作集 / 25.06 MB 私有** | Windows 10 19045 x64、100% 缩放、无手柄连接；详见[内存与验证报告](reports/内存测量.md) |

**当前限制**：开发与测试环境没有物理 XInput 手柄，真实手柄到游戏的端到端响应未实测；未包含虚拟手柄输出、陀螺仪、触摸板、RGB、云同步、原生 `.rewasd` 配置导入。请阅读[使用说明](docs/使用说明.md)中的完整范围差异与故障排查。

## 从源码构建

要求 Windows 10 / 11 x64 与系统自带 .NET Framework 4.x 的 C# 编译器（`csc.exe`）；不需要 Visual Studio、.NET SDK 或任何第三方包。在仓库根目录的 PowerShell 中执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -RunTests
```

脚本会：
- 编译 `build\PulsePad.exe`（约 172 KB）并复制到 `dist\PulsePad\`；
- 编译并运行引擎测试 `build\PulsePad.Tests.exe`、界面测试 `build\PulsePad.UiSmoke.exe`。

也可单独执行：

```powershell
.\build\PulsePad.Tests.exe .\build\test-results.txt     # 128 项引擎测试
.\scripts\compile.ps1 -Target ui
.\build\PulsePad.UiSmoke.exe .\build\ui-smoke          # 86 项界面测试
.\scripts\live-check.ps1                                # 对 dist 中 EXE 做 8 项真实窗口验收
```

## 项目结构

```text
controller-mapper/
├─ src/                      C# 源码（无第三方依赖）
│  ├─ Core.cs                配置模型、JSON 存取、内置示例、MappingEngine 状态机
│  ├─ Native.cs              XInput 轮询、Raw HID 回退、SendInput 输出
│  ├─ Runtime.cs             后台映射服务、线程生命周期与输出释放
│  ├─ Theme.cs               深色主题、自绘按钮/开关、输入对话框
│  ├─ BufferedPanel.cs       双缓冲整块自绘列表表面（消除悬停闪烁）
│  ├─ MappingPage.cs         手柄示意图与映射列表
│  ├─ Dialogs.cs             映射编辑、Shift 激活键管理器、宏编辑器
│  ├─ MainForm.cs            主窗体、配置管理、摇杆鼠标页、自适应指南页
│  └─ Program.cs             应用入口与自检参数
├─ tests/                    TestRunner.cs、UiSmoke.cs、HoverProbe.cs
├─ scripts/                  compile.ps1、live-check.ps1
├─ assets/                   原创应用图标
├─ docs/                     中文使用说明与界面截图
├─ reports/                  测试结果与内存测量报告
├─ dist/                     可运行便携包与 zip
└─ build.ps1                 一键构建 / 测试 / 打包脚本
```

## 配置文件

配置位于程序目录的 `data/profiles.json`（UTF-8 JSON），字段说明见[使用说明的配置文件章节](docs/使用说明.md#配置文件格式)。关键字段：

- `Mappings[].Mode`：`0` 按住，`1` 连发锁定 Toggle，`2` 按住连发 Turbo；`TurboHz` 为 1–50。
- `Macros[].LoopToggle`：`true` 时按一下循环、再按一次停止；`LoopWhileHeld` 为 `true` 时按住循环；两者皆 `false` 时按 `Repeat` 单次重复。
- `ShiftActivators`：Shift 激活键的 `Source` 编号列表。

## 安全与边界

- 全部功能在本机运行：无网络线程、无遥测、无自动更新、无后台服务。
- 输入输出依赖系统 `SendInput`；不会绕过游戏反作弊或管理员权限限制。
- 只读取手柄并发送模拟键鼠事件，不记录键盘输入或屏幕内容。
- 仅在点击「启动映射」后才会输出；默认启动时处于停止状态。

## 致谢与许可

本项目为独立原创实现，采用 [MIT License](LICENSE)。PulsePad 与 reWASD 无关联；reWASD 是其各自权利人的商标。
