# Windows 10/11 Installation Guide

[简体中文](#简体中文) | [English](#english)

This guide applies to the **x64 preview installer** produced by this repository's GitHub Actions workflow. The current preview is a desktop shell and diagnostics build; it is **not yet a production soft router**. See [Windows preview scope](../windows/README.md#important-preview-only-not-a-working-soft-router-yet).

## 简体中文

### 1. 下载后先辨认文件类型

- `.zip`：压缩包，需要先解压。
- `.exe`：Windows 安装程序，**不要用 Bandizip 或 WinRAR 解压**；应由 Windows 直接运行。
- GitHub Actions 中的 `SuSu-Router-Windows-x64-preview` 是安装程序构建产物；下载并解压 GitHub 提供的 artifact ZIP 后，里面才是 `SuSu-Router-Setup.exe`。

如果 Bandizip 提示“未知文件格式”，先检查你打开的是不是 `.exe`。这条提示通常只表示压缩软件不把该安装程序当作压缩包，不等于安装程序损坏。

### 2. 检查文件名和路径

重复下载时，浏览器可能给文件名添加编号或额外后缀。先在资源管理器中启用 **查看 → 文件扩展名**，确认完整名称。

在 PowerShell 中检查目录内容（示例目录为 `D:\wr`）：

```powershell
Get-ChildItem -LiteralPath 'D:\wr' | Format-Table Name, FullName, Length
```

如果确认文件实际名称是 `SuSu-Router-Setup.exe.1`，而你希望改回标准名称，可执行：

```powershell
Rename-Item -LiteralPath 'D:\wr\SuSu-Router-Setup.exe.1' -NewName 'SuSu-Router-Setup.exe'
```

请根据实际目录和文件名修改命令；不要仅凭猜测重命名。

### 3. 以管理员身份启动

安装器需要管理员权限。可在文件资源管理器中右键 EXE，选择“以管理员身份运行”。

如果右键菜单没有该选项，可打开 PowerShell 并执行（示例路径）：

```powershell
Start-Process -FilePath 'D:\wr\SuSu-Router-Setup.exe' -Verb RunAs
```

Windows 用户账户控制（UAC）弹窗出现时，先核对程序名称和文件来源，再选择“是”。如果当前账户不是管理员账户，需要管理员凭据；命令不能绕过 Windows 权限控制。

### 4. WebView2 安装阶段

安装器会安装 Microsoft Edge WebView2 Evergreen Runtime，这是桌面界面使用的运行组件。

- 进度条达到 100% 不一定代表整个安装流程已结束。
- 如果状态文字仍显示正在安装 WebView2，请等待安装器完成后续步骤。
- 不要仅因进度条暂时不动就强制结束安装进程。
- 若长时间（例如 10 分钟以上）没有变化，记录窗口状态，并检查任务管理器中安装器、WebView2 安装程序或 Windows Installer 是否仍在运行；保存日志后再反馈。

### 5. 安装日志与故障反馈

本安装脚本启用了 Inno Setup 安装日志（`SetupLogging=yes`）。可在 PowerShell 中列出最近的安装日志：

```powershell
Get-ChildItem -Path $env:TEMP -Filter 'Setup Log*.txt' |
  Sort-Object LastWriteTime -Descending |
  Select-Object -First 5 FullName, LastWriteTime, Length
```

反馈问题时请提供：
- Windows 10/11 版本和系统位数；
- 安装包文件名、文件大小及来源（GitHub Actions artifact 或 Release）；
- 卡住的安装阶段和持续时间；
- 相关安装日志及错误截图。

分享日志前请检查是否包含个人路径或其他环境信息。

### 6. 安装完成后的验证

安装向导显示完成后，确认开始菜单/桌面快捷方式存在，并尝试启动 SuSu Router。当前预览版本仍缺少完整的数据平面能力（例如转发、NAT、DHCP/DNS 服务及恢复机制），**不要将其当作可投入生产使用的软路由**。具体边界见 [Windows README](../windows/README.md)。

## English

### 1. Identify the downloaded file

- `.zip` is an archive and must be extracted first.
- `.exe` is a Windows installer. **Do not open the EXE with Bandizip or WinRAR as if it were an archive.** Run it from Windows.
- The GitHub Actions artifact named `SuSu-Router-Windows-x64-preview` is itself downloaded as an artifact ZIP; extract that ZIP to obtain `SuSu-Router-Setup.exe`.

A “unknown archive format” message from Bandizip usually means the selected file is an EXE rather than an archive. It does not, by itself, prove that the installer is corrupt.

### 2. Verify the filename and path

Repeated downloads may receive an extra suffix. Enable **View → File name extensions** in File Explorer and verify the full filename.

For example, inspect `D:\wr` with PowerShell:

```powershell
Get-ChildItem -LiteralPath 'D:\wr' | Format-Table Name, FullName, Length
```

Only if the actual filename is `SuSu-Router-Setup.exe.1`, rename it with:

```powershell
Rename-Item -LiteralPath 'D:\wr\SuSu-Router-Setup.exe.1' -NewName 'SuSu-Router-Setup.exe'
```

Adjust the path and filename to match the actual file.

### 3. Run with administrator privileges

The installer requires administrator privileges. Use **Run as administrator** in File Explorer, or run this example from PowerShell:

```powershell
Start-Process -FilePath 'D:\wr\SuSu-Router-Setup.exe' -Verb RunAs
```

Review the Windows User Account Control prompt before approving it. If the current account is not an administrator, valid administrator credentials are required; this command does not bypass Windows access controls.

### 4. WebView2 installation

The installer installs the Microsoft Edge WebView2 Evergreen Runtime required by the desktop UI.

A progress bar at 100% does not necessarily mean the complete setup has finished. Wait while the status still indicates WebView2 installation. Do not force-close setup solely because the progress bar appears stationary. If there is no progress for an extended period (for example, more than 10 minutes), record the state and collect the installer log before reporting the issue.

### 5. Logs and support information

Inno Setup logging is enabled with `SetupLogging=yes`. Recent logs can be listed with:

```powershell
Get-ChildItem -Path $env:TEMP -Filter 'Setup Log*.txt' |
  Sort-Object LastWriteTime -Descending |
  Select-Object -First 5 FullName, LastWriteTime, Length
```

When reporting a problem, include the Windows version/architecture, installer filename and size, download source, the stage and duration, the relevant log, and a screenshot. Review logs for personal paths or environment details before sharing.

### 6. Verify installation

After the wizard reports completion, verify the Start menu or desktop shortcut and launch the app. This preview does not yet implement the complete routing dataplane and recovery behavior; do not use it as a production router.
