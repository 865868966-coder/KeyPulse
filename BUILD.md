# KeyPulse · 构建与测试

Windows 11 x64 个人键鼠计数卡片。依赖系统提供的 .NET Framework 4.8、WPF 和 winsqlite3.dll。使用 Framework64 自带的 C# 5 编译器，源码为 UTF-8，不依赖 NuGet。

## 本地构建

解压到可写目录后，在该目录运行 PowerShell。使用 Windows PowerShell 5.1 或 PowerShell 7。

```powershell
.\build.ps1
.\build.ps1 -Test
.\package.ps1
```

第一条输出 bin\KeyPulse.exe。第二条编译并运行测试。第三条会重新构建、运行测试，然后把程序、含演示数据的中文使用说明和源代码压缩包写到 release。两个脚本均可传入 -Destination 指定输出目录。程序不需要管理员权限。

## 实现说明

- Input.cs 使用仅接收消息的窗口与 Raw Input。结构偏移适配 x64。鼠标只看按下标志。键盘按设备临时维护尚未释放的键，释放、设备断开、暂停或锁屏时清除相应状态。业务回调只接收两个增量。
- Core.cs 按本地时间的分钟存储总数及采集时长。每次批量写入用事务实现。大于两秒的心跳间隔视作未观测。时间按本地墙钟归档，手动改时或切换时区可能让相同分钟合并。
- Reports.cs 与 style.css 生成独立 HTML 和 SVG 报告。周五快照和最终汇总共用文件名。周一日期作为周索引，提醒日期和下次待生成的周一保存在 Settings.xml。
- Card.cs 与 App.cs 实现窗口、设置菜单、系统托盘和提醒。只允许当前会话运行一个实例。登录启动项位于 HKCU\Software\Microsoft\Windows\CurrentVersion\Run，值名为 KeyPulse。
- Tests.cs 在 obj 下新建独立测试目录，临时验证输入设备注册。测试进程忽略真实输入的计数结果，不修改登录启动项。测试数据、示例周报、缩放渲染图均保存在此目录。检查结束后可删除 obj。

## 版本更新与发布

- 修改 App.cs 的 AssemblyVersion 和 app.manifest 的版本号，并同步调整 README 下载目标和使用说明。运行 `.\package.ps1` 构建并测试。版本号取自主程序，ZIP 名必须为 `KeyPulse-vX.Y.Z-win-x64.zip`。
- 使用三段式正式标签 `vX.Y.Z` 发布 GitHub Release，附上打包生成的 ZIP。程序读取 GitHub 最新正式版 API，不接受预发布、其他来源、缺失或不匹配的 SHA-256。信任来源为本仓库的 GitHub Release 元数据，校验和不等同于发布者代码签名。
- 自动检查只读取元数据。用户点击更新后才下载。替换前先保存并释放统计库和单实例句柄。新进程须在 30 秒内发出就绪事件，若启动失败则尝试恢复原文件。此机制不处理断电、磁盘故障或新版运行一段时间后出现的异常。
- 测试会在 obj 的独立目录中启动测试进程，检查真实可执行文件改名、交接及回滚。可选的 `.\obj\Check.exe --online` 从官方仓库获取并核对最新 ZIP，不运行下载内容。

## 实机复核

退出已运行的旧版后再运行发布程序。在其他应用中长按普通按键一次、按 Ctrl+C 一次，确认键盘合计增加三次。尝试两次单击、双击、滚动和侧键，核对鼠标计数。收进托盘，切换窗口并继续输入，再从托盘恢复。注意鼠标操作托盘本身也会计数。切换主题并拖动，重启后检查位置。锁定、休眠、解锁，确认离线时段未补算。重新登录 Windows 确认启动项生效。

归档数据位于 %LOCALAPPDATA%\KeyPulse。退出后再备份或移动。程序为本地构建的未签名版本。

