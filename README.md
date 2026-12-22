# HyperV-Switch

**一键切换 Windows 的 hypervisor 开关 —— 在「三角洲行动」和「Docker Desktop / WSL2」之间来回切。**

[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-lightgrey)

## 为什么需要它

Windows 的 BCD 里有一个 `hypervisorlaunchtype` 设置，但两个需求正好打架：

| 用途 | 要求 |
| --- | --- |
| 🎮 三角洲行动（ACE 反作弊） | `hypervisorlaunchtype` 必须是 **off** |
| 🐳 Docker Desktop（WSL2 后端）/ WSL2 | 必须是 **auto** |

手动改要开管理员终端敲 `bcdedit`、改完还要重启。这个工具把它做成一个带状态显示的开关。

## 下载

| 文件 | 大小 | 说明 |
| --- | --- | --- |
| **[HyperV-Switch.exe](https://github.com/SAOFrsm/HyperV-Switch/releases/latest/download/HyperV-Switch.exe)** | 97.0 KB | 推荐，双击就用（会弹 UAC） |
| **[HyperV-Switch-Single.cmd](https://github.com/SAOFrsm/HyperV-Switch/releases/latest/download/HyperV-Switch-Single.cmd)** | 68.4 KB | 单文件脚本版，效果相同 |

也可以直接在本页点 [HyperV-Switch.exe](HyperV-Switch.exe) 后按 **Download raw file** 下载。

## 使用

1. 双击 `HyperV-Switch.exe` → UAC 点「是」
2. 看顶部状态
3. 点对应按钮：
   - **关闭虚拟化 → 三角洲模式**
   - **开启虚拟化 → Docker 模式**
4. 弹窗问是否重启 → 选「是」（30 秒后自动重启，`shutdown /a` 可取消）

切换后**必须重启**才生效。

![screenshot](docs/screenshot.png)

### v1.4.0：浅色 / 深色主题切换

- 「刷新状态」旁边多了一个 **「深色主题」复选框**，勾选立即切深色，取消回浅色
- 选择会记住（`%LOCALAPPDATA%\HyperV-Switch\theme.txt`）；**首次（没有记录时）跟随 Windows 的浅色 / 深色设置**
- 深色配色：底色 `#1e1f22`、面板 `#2c2e32`、文字 `#e8eaed`、橙 `#f0a04b`、绿 `#7bc47f`；还有深色标题栏和深色滚动条
- 自绘 tab、按钮、状态提示都会跟着当前主题换色

![深色主题](docs/screenshot-dark.png)

### v1.3.0：主题回退 + 性能优化

- **回退 v1.2.x 的莱茵主题**（暖炭黑 / 莱茵橙 / 切角 / 自绘 tab 等），恢复 v1.1.0 原来的浅色界面
- **懒加载**：ACE / CPU 检测改为**切到「ACE / CPU 检测」标签时才跑**（之前启动时就同步检测，会被 WMI 卡住约 8 秒）
- **检测提速**：
  - `Win32_SystemDriver` → 注册表枚举 + `sc.exe query`（~380 ms → ~120 ms，还能列出全部 ACE-* 驱动）
  - `Win32_Service` 查启动方式 → 注册表 `Start` 值（~355 ms → ~9 ms）
  - 3 次 `Win32_OptionalFeature` → 1 次 OR 查询（~6 s → ~2 s）
  - CPU 静态信息 + Windows 功能状态缓存到 `%LOCALAPPDATA%\HyperV-Switch\cpu-virt-cache.json`；点「刷新检测」强制重查
  - 结果按会话缓存：重复切到检测标签不再重查
- 实测：**启动 ~8 s → ~0.7 s**；首次检测 ~8 s → ~2.4 s，之后 ~0.4 s（走缓存）
- 保留 v1.2.1 的全局异常日志：`%LOCALAPPDATA%\HyperV-Switch\error.log`

### v1.1.0 新增：ACE / CPU 检测

窗口顶部多了一个 **「ACE / CPU 检测」** 标签页：

- **ACE 反作弊状态**：安装目录、版本、服务状态、驱动（ACE-BOOT / ACE-GAME / ACE-ADVT / ACE-SSC-DRV64）、ACE / SGuard 进程、组件最近更新时间
- **CPU 虚拟化状态**：硬件虚拟化（VT-x / AMD-V）、SLAT、VM Monitor Mode Extensions、Hypervisor 是否加载、相关 Windows 功能状态、BCD 的 hypervisorlaunchtype，并给出结论（例如「BCD 已设为关闭，但还没重启」）
- 按钮：**刷新检测** / **更新 ACE 指引** / **打开 ACE 目录**

![ACE / CPU 检测页](docs/screenshot-diag.png)

> 注：hypervisor 运行期间 Windows 会把 `VirtualizationFirmwareEnabled` 等 WMI 字段报成 False（属正常现象），所以检测在 hypervisor 已加载时直接判定「硬件虚拟化已启用」，不采信这几个字段。
>
> ACE 没有可独立调用的更新器（自带的 `SGuardUpdate64.exe` 单独运行会直接退出）。「更新 ACE 指引」按钮给出的做法是：
> 退出游戏 → 用管理员运行 `C:\Program Files\AntiCheatExpert\Uninstaller.exe` 卸载 ACE（或删除该目录）→ 重启 → 重新打开游戏，启动时自动装回最新版。

## 界面说明了什么

```
当前：虚拟化已开启（Docker 模式）
BCD: hypervisorlaunchtype = auto
实际: hypervisor 正在运行   |   Docker Desktop 运行中
```

| 行 | 含义 |
| --- | --- |
| 当前 | 状态一句话 |
| BCD | BCD 里存的值，**重启后会生效的设定** |
| 实际 | 本次开机实际有没有加载 hypervisor |

如果 BCD 改了但还没重启（设定与实际不一致），提示会变成橙色「← 需重启生效」。

## 工作原理

核心就两行命令：

```bat
bcdedit /set hypervisorlaunchtype off     :: 三角洲模式
bcdedit /set hypervisorlaunchtype auto    :: Docker 模式
```

- `HyperV-Switch.exe` 是 .NET Framework 的 WinExe，内嵌了完整的 PowerShell 脚本
- 启动时把脚本解到 `%LOCALAPPDATA%\HyperV-Switch\HyperV-Switch.ps1`，再隐藏窗口调用 `powershell.exe`
- 读状态：`bcdedit /enum {current}` + `Win32_ComputerSystem.HypervisorPresent`
- 应用清单声明 `requireAdministrator`，所以启动即提权
- `HyperV-Switch-Single.cmd` 用 Base64 把同一份脚本内嵌在自身尾部

## 注意事项

1. **改完必须重启**。`hypervisorlaunchtype` 是启动项，没有热切换。
2. 虚拟化关闭时 Docker Desktop 会启动失败（提示 *Virtualization support not detected*），属正常现象；切回来重启即可。
3. 关机前建议先优雅停止容器，避免数据库硬断电：
   ```powershell
   docker compose -f C:\dify-1.9.2\docker\docker-compose.yaml stop
   ```
4. 个别杀毒软件对「内嵌 Base64 脚本」可能报可疑，源码全在 `src/` 可自行审计；也可以直接用 `src\HyperV-Switch.ps1` 的命令行模式。
5. 仅支持 Windows 10/11（x64），需要 .NET Framework 4.8（Win10 1903+ 自带）。

## 命令行用法

主脚本支持命令行模式（需要管理员的模式会自动提权）：

```powershell
powershell -ExecutionPolicy Bypass -File src\HyperV-Switch.ps1 -Mode status   # 查看状态（无需管理员）
powershell -ExecutionPolicy Bypass -File src\HyperV-Switch.ps1 -Mode off      # 三角洲模式
powershell -ExecutionPolicy Bypass -File src\HyperV-Switch.ps1 -Mode auto     # Docker 模式
powershell -ExecutionPolicy Bypass -File src\HyperV-Switch.ps1 -Mode toggle   # 反向切换
```

也可以加 `-SkipRebootConfirm` 跳过重启确认。

`-Mode status` 还会打印 ACE 反作弊与 CPU 虚拟化的检测信息。

## 从源码构建

```text
src/
├── HyperV-Switch.ps1   核心逻辑 + WinForms 界面
├── launcher.cs         exe 的 C# 启动器（把 ps1 作为资源内嵌）
├── app.manifest        要求管理员权限的清单
└── build.ps1           一键重编译（用系统自带的 csc.exe）
```

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

输出 `HyperV-Switch.exe` 与 `HyperV-Switch-Single.cmd`，不需要装 Visual Studio。

## SHA-256（v1.4.0）

```
1355892DCC049D3C2AD7E69A7D458B8785198C46020A606DED12DCB685E6C88A  HyperV-Switch.exe
5D712853764E770C6B0A046880C239B27730C3B05CE2332951E4590372333BBE  HyperV-Switch-Single.cmd
19F47F033C88212EA96A4E032ED3A9D4FBC14CD3F96C131466AC20BFD15D2EB0  src/HyperV-Switch.ps1
```

> 以上是 v1.4.0 Release 附件的哈希。自行运行 `src/build.ps1` 重新编译出来的 exe 会因 PE 时间戳不同而哈希不同，属于正常现象；内嵌的脚本载荷应与 `src/HyperV-Switch.ps1` 一致。

## 常见问题

**Q：提示「需重启生效」，不重启行吗？**
A：不行。`hypervisorlaunchtype` 是启动配置（BCD），只有重启后 hypervisor 才真正关闭 / 开启。这是这类工具的共同限制。

**Q：为什么要点「以管理员身份运行」？**
A：`bcdedit` 修改系统启动配置需要管理员权限。exe 的清单里声明了 `requireAdministrator`，双击会弹 UAC；直接跑 `src\HyperV-Switch.ps1` 时脚本也会自动请求提权。

**Q：切完 Docker 起不来了？**
A：如果当前是「三角洲模式」（`hypervisorlaunchtype = off`），hypervisor 已被关闭，Docker Desktop（WSL2 后端）会报 *Virtualization support not detected* —— 这是预期的。点「开启虚拟化 → Docker 模式」，重启回来即可。

**Q：ACE 反作弊显示「未运行」、好几个驱动「已停止」，是坏了吗？**
A：正常。ACE 只在启动游戏时工作；平时服务和大部分驱动处于停止状态（ACE-BOOT / ACE-GAME 可能仍在跑，属于常驻）。要看实时状态点「刷新检测」。

**Q：ACE 怎么更新？**
A：ACE 没有可独立运行的更新器。用「更新 ACE 指引」按钮给的官方做法：退出游戏 → 管理员运行 `C:\Program Files\AntiCheatExpert\Uninstaller.exe` 卸载（或删掉整个文件夹）→ 重启 → 重新打开游戏，启动时会自动下载最新版；WeGame / Steam 的「修复游戏」也能触发重装。

**Q：检测显示「硬件虚拟化未启用」，可我 BIOS 里明明开了 VT？**
A：hypervisor 运行时 Windows 会把 `VirtualizationFirmwareEnabled` / SLAT 等 WMI 字段报成 False（已知行为）。工具在 hypervisor 已加载时直接判定为「已启用」；只在 hypervisor 未加载时才采信这几个字段。

**Q：第一次点「ACE / CPU 检测」要 2 秒多？**
A：Windows 的 `Win32_OptionalFeature` 查询本身就要 ~2 秒，属于系统开销。结果会缓存到 `%LOCALAPPDATA%\HyperV-Switch\cpu-virt-cache.json`，之后再开只要 ~0.4 秒；点「刷新检测」会强制重查。

**Q：深色 / 浅色主题怎么换？**
A：点「刷新状态」旁边的「深色主题」复选框，立即生效并记住（`theme.txt`）；第一次没有记录时跟随 Windows 的深浅色设置。

**Q：会不会影响我的 Hyper-V / 虚拟机？**
A：切到「三角洲模式」并重启后，Hyper-V、WSL2、Docker 都用不了；切回「Docker 模式」重启即恢复。Dify 的数据存放在挂载卷（`C:\dify-1.9.2\docker\volumes\`）里，切换本身不会动它。建议切换前先 `docker compose stop` 优雅停机。

**Q：杀毒软件报毒？**
A：exe 内嵌了一段 PowerShell 脚本，个别杀软会按启发式误报。源码都在 `src/` 里可以审计，也可以用 `src\build.ps1` 自己重新编译。

**Q：支持哪些 Windows？**
A：Windows 10 / 11（x64），需要 .NET Framework 4.8（Win10 1903+ 自带）。需要管理员权限（改 BCD 必须）。

## 安全与免责声明

- 本工具**仅修改 `hypervisorlaunchtype` 一项系统启动配置**（BCD），不触碰其他系统设置；另外只会在 `%LOCALAPPDATA%\HyperV-Switch\` 下写自己的小文件（状态记录、主题偏好、检测缓存、错误日志）。
- 修改启动配置有一定风险：请在操作前确认自己知道如何恢复（`bcdedit /enum {current}` 可查看当前值），并**备份重要数据**。
- 切换后请按提示**重启**；关闭虚拟化期间 Docker Desktop、WSL2、Hyper-V 虚拟机都不可用。动数据前先优雅停止容器（`docker compose stop`）。
- 本程序以**管理员权限**运行。请只从本仓库的 [Releases](https://github.com/SAOFrsm/HyperV-Switch/releases) 下载，并核对上面的 SHA-256。
- 使用本工具造成的一切后果由使用者自行承担，作者不承担任何责任。`三角洲行动`、`Docker Desktop`、`ACE` 等名称归各自厂商所有，本工具与它们没有关联。

## License

[MIT](LICENSE)
