# UninstallSmith 软件卸载助手

[![Latest release](https://img.shields.io/github/v/release/kimyt46/UninstallSmith)](https://github.com/kimyt46/UninstallSmith/releases/latest)

一个独立的 Windows 软件卸载 / 残留清理 / 安装监控工具，功能参考了 Geek Uninstaller 的公开行为，
但**没有使用其代码、图标、翻译或任何资源**，全部为重新实现。

> 本项目为个人独立开源项目，与任何同名商业软件无关。

## 下载

从 [Releases](https://github.com/kimyt46/UninstallSmith/releases/latest) 下载最新版本：

- **自包含版（推荐）**：无需安装 .NET 运行时，体积较大
- **框架依赖版**：体积较小，需要 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)

下载后可使用 `SHA256SUMS.txt` 校验文件哈希。

## 功能

### 程序发现
- 扫描 `HKCU` / `HKLM` 的 32 位与 64 位卸载键
- 枚举 UWP / Microsoft Store 应用（Windows.Management.Deployment）
- 区分显示类型：Win32 / MSI / UWP
- 默认隐藏系统组件、更新补丁和微软内置 UWP；可在工具栏切换显示
- 显示名称、版本、发布者、安装日期、占用大小、安装位置和程序图标
- 搜索过滤、点击列头排序、悬停查看完整信息

### 卸载
- 普通卸载 / 静默卸载（自动把 `msiexec /I{ProductCode}` 转成 `/X`）
- UWP 应用通过系统 PackageManager 卸载
- 列表支持多选；多选时“强制删除”执行批量删除安装记录

### 强制删除 / 残留清理
- 删除注册表卸载项（HKLM 需要管理员权限，可一键提权重启）
- 扫描并选择删除：
  - 安装目录、Program Files、ProgramData、LocalAppData、Roaming 等
  - UWP 数据目录（`%LocalAppData%\Packages\<PackageFamilyName>`）
  - 桌面 / 开始菜单中匹配的快捷方式
  - `Software\<名称>` 和 `Software\<发布者>\<名称>` 注册表键
- 安全校验：拒绝盘符根目录、Windows、Program Files、Common Files、WindowsApps、
  ProgramData\Microsoft、用户目录等受保护目录本身，以及任何**包含**受保护目录的上层目录；
  注册表键只允许删除 `Software` 下的目标项，并拒绝 `Microsoft`、`Windows` 等知名根键
- UWP 卸载失败时会跳过数据目录清理，避免破坏仍安装的应用

### 安装监控（快照）
- 保存当前已安装程序快照为 JSON
- 对比快照，列出新增 / 移除 / 版本变化的程序（图形界面与命令行均支持）
- UWP 使用 FamilyName 作为稳定标识，版本升级会识别为“版本变化”而不是新增+移除

### 其他
- 导出当前列表为 UTF-8 CSV（含类型列）
- 右键菜单：打开安装位置、打开注册表位置、复制名称
- 状态栏显示当前用户是否为管理员
- 高 DPI（PerMonitorV2）与中文界面

## 系统要求

- Windows 10 版本 2004（内部版本 19041）或更高，或 Windows 11
- 运行发布版需要 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- 从源码构建需要 .NET 10 SDK（Windows SDK 投影会由 SDK/NuGet 自动还原）

## 命令行

```text
UninstallSmith.exe --list [--out list.csv]
UninstallSmith.exe --snapshot snapshot.json
UninstallSmith.exe --compare snapshot.json
```

- `--list`：扫描并输出程序列表
- `--out`：同时导出 CSV
- `--snapshot`：保存安装快照
- `--compare`：与已有快照对比，输出新增/移除/版本变化

## 构建

```powershell
dotnet build .\UninstallSmith.csproj -c Release
```

发布单文件（依赖已安装的 .NET 运行时）：

```powershell
dotnet publish .\UninstallSmith.csproj -c Release -r win-x64 --self-contained false ^
  -p:PublishSingleFile=true -o .\publish
```

产物：`publish\UninstallSmith.exe`。

## 隐私

- 程序完全在本地运行，不联网、不上报遥测、不收集任何数据
- 扫描结果、快照和 CSV 只在用户指定的本地路径生成
- 仓库中不包含任何用户机器的已安装软件列表或快照文件

## 已知限制

- 部分受保护的系统 UWP 包无法卸载（系统会拒绝，程序会显示错误信息）
- UWP 应用不显示占用大小和安装日期（系统未提供稳定接口）
- 残留扫描基于名称启发式，不能保证覆盖所有残留；请仔细确认勾选项
- 批量强制删除只删除安装记录，不删除文件/目录
- 未实现 MSI 组件缓存 / CBS 组件的深度清理
- 中文界面；多语言资源未实现

## 安全说明

- 强制删除不可撤销。请确认勾选的目录和注册表键确实属于目标程序。
- 删除 HKLM 项或系统目录需要管理员权限，程序会先提示并以 `runas` 重启自身。
- 本工具与 Geek Uninstaller 作者无任何关联。

## 许可证

[MIT](LICENSE)
