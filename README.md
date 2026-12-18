# KeyPulse

**今天敲了多少次键盘？哪一小时的鼠标点击最密集？**  
KeyPulse 把当天的键鼠次数和最近 60 分钟的趋势放在一张 240 × 136 的桌面卡片上。每周五下午五点，点开提醒就能看到这一周的活动分布。

A compact Windows 11 widget that counts clicks and key presses locally. View a rolling 60-minute chart and offline weekly heatmaps. The UI and reports are in Simplified Chinese.

**[下载 Windows 11 x64 版](https://github.com/865868966-coder/KeyPulse/releases/download/v1.2.0/KeyPulse-v1.2.0-win-x64.zip)**　·　[版本说明](https://github.com/865868966-coder/KeyPulse/releases)　·　[构建与测试](BUILD.md)　·　[MIT](LICENSE)

<p align="center">
  <img src="light200.png" width="320" alt="浅色模式，鼠标与键盘今日次数和曲线">
  <img src="dark200.png" width="320" alt="深色模式，右上角依次为主题、菜单、隐藏">
</p>

<p align="center"><sub>浅色和深色主题的实际渲染效果，图中数字来自模拟数据。</sub></p>

## 开始使用

1. 下载上面的 ZIP，解压到准备长期保留的目录。双击 **KeyPulse.exe**，无需管理员权限。当前版本未签名。
2. 首次启动会自动开始统计，并为当前 Windows 用户启用登录启动。右键卡片取消「登录时启动」即可关闭。
3. 拖动卡片改变位置。默认不置顶，工作窗口可以盖住卡片。点 **−** 隐藏后仍会计数，点击托盘图标或再次打开程序即可恢复。
4. 点 **···** 可暂停、查看每日历史和本周预览，或打开归档文件夹。需要示例周报时，打开压缩包中的 **使用说明.html**。

> 从旧版升级时，先从托盘菜单退出旧版，再替换程序。旧版的偏好会保留，想让卡片退到工作窗口后方时，请取消「始终置顶」。

## 怎样升级

**v1.0 / v1.1 用户需要手动升级这一次。** 右键托盘图标，选择「退出 KeyPulse」。将新版 ZIP 解压到原目录，替换同名文件，再打开 KeyPulse.exe。保留原来的数据目录即可延续历史。

从 **v1.2.0** 开始，卡片和托盘右键菜单都提供「检查更新」。程序默认每隔约 24 小时查询一次本仓库的 GitHub 正式版，发现更新时菜单旁会出现红点。查看说明后点击「更新并重启」，程序才会下载安装包。取消「每天自动检查更新」即可改为仅手动检查。

更新程序核对 GitHub 返回的 SHA-256、文件大小、程序名称、架构和版本，在原位置替换 KeyPulse.exe。程序目录需要可写。更新不改动历史数据库、周报和个人设置。若新版在启动检查期间未能就绪，程序会尝试恢复上一版。更新成功后会保留旧版程序作为备份。手册见对应版本的 ZIP。

## 统计规则

| 操作 | 计数 |
| --- | --- |
| 鼠标左、右、中键和两个侧键 | 每次按下计一次，双击计两次 |
| 移动、滚轮滚动 | 不计 |
| 长按一个键 | 按下计一次，自动连发不重复累计 |
| Ctrl + Shift + S | 三次 |

计数在本地午夜归零，历史记录包含周末。部分触控手势、远程会话及特殊按键可能无法由 Windows Raw Input 上报。

## 周报怎么看

周一至周五的鼠标和键盘次数用并排柱状图比较。热力图按工作日和整点划分，悬停可看总数和采集时长。高峰时段按每天相同钟点的次数相加，并列时取最早的一段。

- **周五 17:00** 生成快照，周六零点后更新同一份报告，补齐周五晚间记录。错过时间会在恢复运行后补报。
- **斜纹** 表示没有采集记录。关机、锁屏、暂停、休眠和退出期间无法补计。
- **工作日日均** 只按有记录的天数计算。两周采集时长差异过大或数据不足时隐藏环比。

## 本地数据与卸载

统计和周报可离线运行。检查版本和下载时会连接 GitHub，GitHub 可见请求的 IP 地址和客户端版本。请求中不包含统计、报告或用户文件。为识别长按，按键标识仅在内存中临时保留，松开时移除。SQLite 中按分钟保存鼠标次数、按键次数和采集时长，不保存输入文字、鼠标位置、截图或应用名称。离线报告仍能反映活动时间，分享前请检查内容。

数据保存在 `%LOCALAPPDATA%\KeyPulse`。退出后可复制整个目录备份。卸载时取消「登录时启动」，从菜单退出，删除解压后的程序目录即可。统计历史会保留，按需单独删除。

## Development

On Windows 11 x64, run `.\build.ps1 -Test` in PowerShell to compile with the system .NET Framework compiler and run isolated tests. See [BUILD.md](BUILD.md) for details. No NuGet packages are required.

