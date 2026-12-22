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
| **[HyperV-Switch.exe](https://github.com/SAOFrsm/HyperV-Switch/releases/latest/download/HyperV-Switch.exe)** | 69.5 KB | 推荐，双击就用（会弹 UAC） |
| **[HyperV-Switch-Single.cmd](https://github.com/SAOFrsm/HyperV-Switch/releases/latest/download/HyperV-Switch-Single.cmd)** | 30.5 KB | 单文件脚本版，效果相同 |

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

## SHA-256（v1.0.0）

```
EE8ADDA1D74868F660FD9166DE9C200A505E5D2A53AAC18E86EF10D050358F9F  HyperV-Switch.exe
8F2671990E09F18DAB21307CC4E8706BAD2FF09F571F05B5008475FDF11CECF6  HyperV-Switch-Single.cmd
E50CEE082FC3F72777842BF01FD16CB39772E5B594B31539099B68F7C8D2B400  src/HyperV-Switch.ps1
```

> 以上是 v1.0.0 Release 附件的哈希。自行运行 `src/build.ps1` 重新编译出来的 exe 会因 PE 时间戳不同而哈希不同，属于正常现象；内嵌的脚本载荷应与 `src/HyperV-Switch.ps1` 一致。

## License

[MIT](LICENSE)
