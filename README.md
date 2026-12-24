# HyperV-Switch 2.0

在三角洲行动和 Docker Desktop / WSL 2 之间切换 Windows 的 Hypervisor 启动设置。**上方看本次启动，下方选下次启动。** 两处状态不一致时，窗口会给出下一步提示。

[下载 Windows EXE](https://github.com/SAOFrsm/HyperV-Switch/releases/download/v2.0.0/HyperV-Switch.exe) · [单文件 CMD](https://github.com/SAOFrsm/HyperV-Switch/releases/download/v2.0.0/HyperV-Switch-Single.cmd) · [文件校验值](SHA256SUMS.txt) · [查看动画演示](docs/preview.gif)

适用于 Windows 10 / 11 x64，需 .NET Framework 4.8。推荐直接双击 [HyperV-Switch.exe](HyperV-Switch.exe)。EXE 可单独复制，启动时不依赖 PowerShell，也无需另装 .NET SDK。

![深色主题下的 Docker 模式](docs/screenshot-dark.png)

> 截图和动画都使用测试数据，实际状态以你电脑上的检测结果为准。

## 切换模式

1. 双击 `HyperV-Switch.exe`。按 [Windows 的 BCD 权限要求](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--enum)，完整读取启动项需要管理员权限。取消授权会进入只读界面，也可以先用 `-ReadOnly` 打开。
2. 在「下次启动」中选择目标模式，查看影响并点击「确认切换」。已有对勾的设置不会重复写入。
3. 程序核对写入结果后，选择「稍后重启」或「30 秒后重启」。重启前先保存工作、停止容器和虚拟机。
4. 重新启动 Windows 后，再打开切换器，查看「本次启动」以及「系统检测」。

| 选项 | 写入的 hypervisorlaunchtype | 重启后 |
| --- | --- | --- |
| 三角洲模式 | Off | 请求 Windows 不加载 Hypervisor。适用于需要该配置的游戏环境 |
| Docker 模式 | Auto | 允许自动加载 Hypervisor，用于已有的 WSL 2、Docker Desktop 和 Hyper-V 环境 |

**这个开关只改当前 Windows 启动项。** 它不改变 BIOS / UEFI 的 VT-x 或 AMD-V，不安装或卸载系统组件，不修改 ACE、游戏、容器或数据卷。游戏要求和系统配置可能随版本变化，请以启动器提示为准。

关闭 Hypervisor 可能使 WSL 2、Hyper-V 虚拟机及依赖它们的 Docker 容器无法运行，也可能影响内存完整性等安全功能。启用设备加密或 BitLocker 时，请先确认能取得恢复密钥。操作前应备份重要数据。可参考 [Microsoft 的 BCDEdit 设置说明](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--set)、[内存完整性与虚拟化安全](https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity) 和 [Docker 的 WSL 2 后端说明](https://docs.docker.com/desktop/features/wsl/)。

## 如何读状态

- 「本次启动」按 Windows 报告的 Hypervisor 实际加载情况显示。Docker 模式并不保证 Docker 引擎正在运行，游戏模式也不保证游戏一定兼容。
- 「启动项 (BCD)」来自 `hypervisorlaunchtype`。未显式设置时显示「系统默认」。读取失败或取值无法识别时显示「未知」并暂停切换。
- Docker Desktop 根据桌面进程判断。WSL 2 根据 `vmmemWSL` 判断。只有通用 `vmmem` 进程时显示「待确认」。
- 如果已经设为 Auto，重启后依然未加载 Hypervisor，请检查固件虚拟化和 Windows 虚拟机平台。应用不会自行修改这些设置。
- 如果临时改变主意，重启前可以重新选择与本次启动一致的模式，保存后相应的待重启提示会消失。

![当前 Docker 模式，下次启动三角洲模式](docs/pending.png)

**取消倒计时只取消重启，已保存的启动设置仍然保留。** 倒计时期间点击「取消重启」、按 Esc 或退出程序均可取消。计时由应用负责，归零后会再次核对启动项，才请求 Windows 正常重启。程序不会预定系统级延时关机，也不使用强制结束程序的 `/f`。具体参数行为见 [Windows shutdown 命令说明](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/shutdown)。

[查看浅色主题](docs/screenshot.png) · [查看重启倒计时](docs/countdown.png)

## 系统检测与操作日志

「系统检测」按需并行读取 CPU、Windows 功能和 ACE。每部分独立显示结果，点击「重新检测」跳过功能缓存。Hypervisor 已加载时，部分 CPU 能力在 Windows 中可能无法单独判断，界面会保留这一不确定性。

ACE 检测只读取组件信息、服务、驱动和进程。服务停止时，个别驱动仍可能处于运行状态。较长的驱动列表优先显示运行项，可展开查看全部。需要修复时，先用游戏平台的文件验证或修复功能。

![系统检测，带可展开的驱动列表](docs/screenshot-diag.png)

「复制报告」和「复制日志」只写入本机剪贴板。分享前可检查处理器型号、安装路径和时间等信息。程序不自动上传数据。

| 快捷键 | 功能 |
| --- | --- |
| Ctrl + 1 / 2 / 3 | 模式切换 / 系统检测 / 操作日志 |
| Ctrl + Tab | 下一个页面 |
| F5 | 刷新当前状态，在检测页也会重新查询功能 |
| Esc | 关闭提示或取消本程序的重启倒计时 |

右上角的太阳或月亮图标切换主题。首次打开沿用 1.4 的主题记录，没有记录时跟随 Windows。动效遵循系统动画偏好，短动画结束或窗口最小化时停止。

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

- 主程序改用 C# 和 WPF，界面资源随程序编译。启动时并行创建窗口和读取状态，正常路径只查询一次启动项。切换主题不执行系统检测。
- 写入前会重读 BCD，拒绝覆盖已变化的设置。程序对写入加互斥锁，检查命令结果和回读值，核对失败时不进入重启流程。
- CPU 能力和 ACE 状态按需读取。Windows 功能合并成一次 WMI 查询，成功结果仅在同一次开机、6 小时以内复用，手动刷新会绕过缓存。
- 窗口保留最近 100 条会话日志。主题、最后操作记录、功能缓存和异常日志位于 `%LOCALAPPDATA%\HyperV-Switch`，分别是 `theme.txt`、`last-state.txt`、`features-v2.txt` 和 `error.log`。

在同一台 Windows 电脑上，以普通用户权限各预热一次，交替运行 5 轮完整的只读状态命令，计时包含进程启动与输出收集。旧版为 Windows PowerShell 5.1 运行 1.4.0 的 `-Mode status`，新版为 2.0 的 EXE 直接运行 `-Mode status`。两者都读取了 CPU、ACE 和 Docker 信息，未获得管理员 BCD 数据。

| 缓存后耗时 | 5 轮样本（毫秒） | 中位数 |
| --- | --- | --- |
| 1.4.0 | 683、668、744、656、655 | 668 毫秒 |
| 2.0.0 | 72、78、77、112、70 | 77 毫秒 |

本次测量的中位耗时减少约 88%。结果仅适用于上述只读检测。首次读取 Windows 功能、管理员授权、窗口启动和系统重启另计。工具不对游戏帧率或 Docker 工作负载作性能承诺。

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
| [src/MainView.xaml](src/MainView.xaml) | 窗口布局、模式与确认界面 |
| [src/Illustration.cs](src/Illustration.cs) | 分层矢量插画与交互动效 |
| [tests/Tests.cs](tests/Tests.cs) | 模拟读写、并发、倒计时和布局测试 |

`-Test` 使用模拟数据验证切换和重启流程，`-Render` 将界面截图输出到 `tests\output`。两者均不会写入真实 BCD 或执行重启。测试代码只编入独立的测试程序。可另运行 `.\src\bin\Test\HyperV-Switch.Tests.exe profile` 采样动画位移与空闲 CPU 时间。

## 许可

本项目采用 [MIT 许可](LICENSE)。三角洲行动、Docker Desktop 和 ACE 等名称归各自所有者所有，本工具与相关厂商无隶属关系。
