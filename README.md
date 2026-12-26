# HyperV-Switch v2.3.1 · 三角洲战术版

在三角洲行动和 Docker Desktop / WSL 2 之间切换 Hyper-V 启动设置。**模式只看当前 Windows 启动项的 `hypervisorlaunchtype`。** 核实为 `Off` 时，雷达中心显示绿色三角洲图标。核实为 `Auto` 时，显示蓝色 Docker 鲸鱼图标。

[下载 Windows EXE](https://github.com/SAOFrsm/HyperV-Switch/releases/download/v2.3.1/HyperV-Switch.exe) · [单文件 CMD](https://github.com/SAOFrsm/HyperV-Switch/releases/download/v2.3.1/HyperV-Switch-Single.cmd) · [文件校验值](SHA256SUMS.txt) · [查看开场动画](docs/preview.gif)

适用于 Windows 10 / 11 x64，需 .NET Framework 4.8。推荐直接双击 [HyperV-Switch.exe](HyperV-Switch.exe)。EXE 可单独复制，启动时不依赖 PowerShell，也无需另装 .NET SDK。

v2.3.1 只保留三角洲战术版。打开软件时，战术扫描线扫过地图，锁定框收拢到雷达中心。整段开场动画约 1.5 秒，每次打开只播放一次。启动项在后台读取，核实后即可操作，无需等动画结束。切到其他页面或最小化窗口会停止播放。动画遵循 Windows 界面动画设置。

![三角洲战术版开场动画](docs/preview.gif)

> 截图和动画都使用测试数据，实际状态以你电脑上的检测结果为准。

## 切换模式

1. 双击 `HyperV-Switch.exe`。按 [Windows 的 BCD 权限要求](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--enum)，完整读取启动项需要管理员权限。取消授权会进入只读界面，也可以先用 `-ReadOnly` 打开。
2. 在「切换模式」中点击目标模式，查看影响并点击「确认切换」。程序写入后会重新读取启动项，核实成功后更新图标和对勾。
3. 如果出现「待重启」，先保存工作并停止容器和虚拟机。可以自行重启，也可以点「重启电脑」并确认 30 秒倒计时。
4. 重启后，首页仍按启动项显示模式。需要查看运行中的组件时，点「查看运行状态」或进入「系统检测」。

| 选项 | 写入的 hypervisorlaunchtype | 重启后 |
| --- | --- | --- |
| 三角洲模式 | Off | 请求 Windows 不加载 Hypervisor。适用于需要该配置的游戏环境 |
| Docker 模式 | Auto | 允许自动加载 Hypervisor，用于已有的 WSL 2、Docker Desktop 和 Hyper-V 环境 |

**切换只写入 `hypervisorlaunchtype`。** 程序不改动 VBS、内存完整性、凭据保护、BIOS / UEFI 设置或 Windows 可选功能，也不启停 Docker、WSL、ACE 或游戏进程。游戏要求和系统配置可能随版本变化，请以启动器提示为准。

关闭 Hypervisor 可能使 WSL 2、Hyper-V 虚拟机及依赖它们的 Docker 容器无法运行，也可能影响内存完整性等安全功能。启用设备加密或 BitLocker 时，请先确认能取得恢复密钥。操作前应备份重要数据。可参考 [Microsoft 的 BCDEdit 设置说明](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--set)、[内存完整性与虚拟化安全](https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity) 和 [Docker 的 WSL 2 后端说明](https://docs.docker.com/desktop/features/wsl/)。

## 如何读状态

首页标题为「当前启动模式」时，图标对应当前启动项。修改后如果需要重启，标题会变成「下次启动模式」，提示新设置将在下次启动时应用。

![三角洲模式，Hyper-V 启动方式设为关闭](docs/screenshot-game.png)

| 主界面提示 | 说明 |
| --- | --- |
| 已设置 | 当前启动项明确为 `Off` 或 `Auto` |
| 待重启 | 本次开机后已用切换器改动启动项。模式和图标已更新，重启后生效 |
| 系统默认 | 当前启动项没有显式指定该参数。可以按需选择模式 |
| 模式未知 | 无法读取或识别当前启动项，暂停写入。以管理员身份打开或重新读取 |

![刚保存三角洲模式，等待重启](docs/pending.png)

例如，`hypervisorlaunchtype` 为 `Off` 时，即使「系统检测」中 Hypervisor 显示已加载，首页仍显示三角洲模式。运行状态不会触发切换失败提示或额外的重启请求。若在重启前改回原来的显式配置，待重启提醒会消失。

**取消倒计时只取消重启，已保存的启动设置仍然保留。** 倒计时期间点击「取消重启」、按 Esc 或退出程序均可取消。计时由应用负责，归零后会再次核对启动项，才请求 Windows 正常重启。程序不会预定系统级延时关机，也不使用强制结束程序的 `/f`。具体参数行为见 [Windows shutdown 命令说明](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/shutdown)。

[查看 Docker 模式](docs/screenshot-dark.png) · [查看浅色主题](docs/screenshot.png) · [查看切换确认](docs/confirm.png) · [查看重启倒计时](docs/countdown.png)

## 系统检测与操作日志

只有打开「系统检测」或运行 `-Mode status` 才会查询 Hypervisor 运行状态、本次启动参数、VBS、内存完整性、Docker、WSL 2、CPU、Windows 功能和 ACE。即使检测失败，切换模式仍可独立工作。点击「重新检测」跳过功能缓存。

Docker 根据 Docker Desktop 进程判断，WSL 2 根据 `vmmemWSL` 判断。只有通用 `vmmem` 进程时显示「待确认」。这些检测无法保证 Docker 引擎已就绪或游戏兼容。

ACE 检测只读取组件信息、服务、驱动和进程。服务停止时，个别驱动仍可能处于运行状态。较长的驱动列表优先显示运行项，可展开查看全部。需要修复时，先用游戏平台的文件验证或修复功能。

![系统检测，带可展开的驱动列表](docs/screenshot-diag.png)

「复制报告」和「复制日志」只写入本机剪贴板。分享前可检查处理器型号、安装路径和时间等信息。程序不自动上传数据。

| 快捷键 | 功能 |
| --- | --- |
| Ctrl + 1 / 2 / 3 | 模式切换 / 系统检测 / 操作日志 |
| Ctrl + Tab | 下一个页面 |
| F5 | 刷新当前状态，在检测页也会重新查询功能 |
| Esc | 关闭提示或取消本程序的重启倒计时 |

点击右上角的太阳或月亮图标切换深浅主题。程序优先读取 `theme-Delta.txt`，也兼容旧版 `theme.txt`。首次使用且没有偏好记录时默认深色，之后的选择保存到 `theme-Delta.txt`。

## 命令行

在项目根目录打开 PowerShell。下面两条命令只查看状态。

```powershell
.\HyperV-Switch.exe -ReadOnly
.\src\HyperV-Switch.ps1 -Mode status
```

以下命令会请求管理员权限，并直接应用指定的启动配置。选择其中一条执行。加上 `-SkipRebootConfirm` 会跳过重启提示，保留设置并等待手动重启。

```powershell
.\src\HyperV-Switch.ps1 -Mode off
.\src\HyperV-Switch.ps1 -Mode auto
.\src\HyperV-Switch.ps1 -Mode toggle -SkipRebootConfirm
```

`toggle` 将 Off 改成 Auto，将 Auto 或系统默认改成 Off。无法确认启动项时拒绝写入。建议在自动化脚本中明确指定 `auto` 或 `off`。PowerShell 入口调用根目录的 EXE，并保留退出码。0 表示完成，1 表示操作失败，2 表示参数错误，5 表示授权未完成。`status` 的 0 只表示报告生成成功，个别数据仍可能是「未知」。

单文件 CMD 支持 `--verify` 和 `--status`。前者只核对内嵌 EXE 的 SHA-256，后者只读检测。普通双击时，CMD 优先使用同目录、校验值匹配的 EXE，否则使用独立临时文件，退出后清理。EXE 版不需要这个步骤。

## 实现与性能

- C# 和 WPF 主程序在创建窗口时异步读取当前 Windows 的 BCD 启动项。首页启动、刷新和切换时不运行 WMI 硬件检测，也不扫描服务或进程。
- 系统检测页、操作日志页和确认弹窗都在首次打开时创建，后续重复使用。开场动画与启动项读取并行，动画进度不参与模式判断。
- 写入前重读 BCD，拒绝覆盖已变化的设置。写入加互斥锁并核对返回值和回读结果。回读失败时不进入重启流程。
- 重启提醒只参考本次开机后由切换器保存的变更记录。记录不用于判断当前模式，也不用于授权写入。
- 系统检测并行运行，各项独立处理失败。Windows 功能合并成一次 WMI 查询，成功结果仅在同一次开机、6 小时以内复用。手动重新检测会绕过缓存。
- 窗口保留最近 100 条会话日志。主题、最后操作记录、功能缓存和异常日志位于 `%LOCALAPPDATA%\HyperV-Switch`，分别是 `theme-Delta.txt`、`last-state.txt`、`features-v2.txt` 和 `error.log`。

## 从源码构建

在 Windows x64 上使用系统自带的 .NET Framework 4.8 MSBuild 和 Windows PowerShell 5.1。确认本地脚本内容后，从项目根目录运行。

```powershell
.\src\build.ps1 -Test -Render
```

默认输出根目录的 EXE、单文件 CMD 和 `SHA256SUMS.txt`。可用 `-OutDir .\dist` 指定其他目录。重新编译时文件时间戳会影响校验值。使用 `Get-FileHash .\HyperV-Switch.exe` 可核对本地文件。

| 文件 | 用途 |
| --- | --- |
| [src/Boot.cs](src/Boot.cs) | 启动项解析、模式判定、写入核对 |
| [src/WindowsHost.cs](src/WindowsHost.cs) | Windows 命令、权限、超时与查询调度 |
| [src/Diagnostics.cs](src/Diagnostics.cs) | ACE、CPU、Windows 功能和报告 |
| [src/MainView.xaml](src/MainView.xaml) | 窗口布局、启动模式与切换按钮 |
| [src/MainView.Panes.cs](src/MainView.Panes.cs) | 按需加载系统检测页、日志页和确认弹窗 |
| [src/Startup.cs](src/Startup.cs) | 开场动画与播放控制 |
| [src/Delta.cs](src/Delta.cs) | 战术配色、等高线地图和雷达动效 |
| [src/Illustration.cs](src/Illustration.cs) | 分层矢量插画与交互动效 |
| [tests/Tests.cs](tests/Tests.cs) | 模拟读写、并发、倒计时和布局测试 |

`-Test` 使用模拟数据验证切换和重启流程，`-Render` 将界面截图输出到 `tests\output`。两者均不会写入真实 BCD 或执行重启。测试代码只编入独立的测试程序。可另运行 `.\src\bin\Test\HyperV-Switch.Tests.exe profile` 采样动画位移与空闲 CPU 时间。

## 许可

本项目采用 [MIT 许可](LICENSE)。三角洲行动、Docker Desktop 和 ACE 等名称归各自所有者所有，本工具与相关厂商无隶属关系。
