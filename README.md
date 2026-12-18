# KeepAwake

KeepAwake 是一个轻量的 Windows 托盘工具：它通过 Windows 官方 `SetThreadExecutionState` API 向系统申请保持唤醒，适合把笔记本合盖当作主机、外接显示器使用的场景。**不修改电源计划，不安装驱动或系统服务，不常驻控制台窗口。**

![KeepAwake 设置界面](assets/preview.png)

> 开发者：RainyNight · 许可证：[MIT](LICENSE)

## 功能

- **使用所选电源计划**：不申请保持唤醒，完全交还 Windows 管理。
- **无限期保持唤醒**：持续请求系统保持唤醒，直到手动暂停或切换模式。
- **定时保持唤醒**：按小时和分钟设置持续时间，到期自动恢复；可输入 `00:00`–`99:59`，最短 1 分钟。
- **保持到指定时间**：选择本地日期和时间，到点自动恢复。
- **保持屏幕常亮**：独立可选项。仅在已有保持系统唤醒请求时额外请求显示器不因空闲关闭；锁屏时自动撤掉显示请求，解锁后恢复。
- **操作立即生效**：点击模式、开关或提交有效的定时输入后立即应用并自动保存，没有额外的“应用更改”步骤。
- **系统托盘常驻**：关闭设置窗口不会退出；左键打开设置，右键快速暂停/恢复、打开设置、切换当前用户登录自启或彻底退出。
- **纯本地运行**：不联网、不自动更新、无遥测。

> KeepAwake 只能申请阻止空闲睡眠或熄屏，不能修复屏幕、线材或显卡驱动问题，也不能保证消除锁屏/唤醒黑屏。它不会阻止手动睡眠、合盖睡眠或关机。

## 使用

1. 运行 `KeepAwake.exe`。它是无控制台窗口的 Windows 桌面程序，启动后常驻通知区域；Windows 11 可能先把它收在任务栏右下角的 `^` 里。
2. 左键单击托盘图标，或右键选择“打开设置…”。
3. 更改会在下一次有效操作时立即生效。无效输入（例如时长为零或到期时间早于现在）会红字提示，不会覆盖上一次有效设置。
4. 要完全退出并释放唤醒请求，请使用托盘右键菜单的“退出 KeepAwake（恢复电源计划）”。

设置和活动日志保存在 `%LOCALAPPDATA%\KeepAwake\`。自动启动使用当前用户注册表项 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\KeepAwake`，不需要管理员权限。

## 环境与构建

运行需要 Windows 10/11；仓库中的 `build.ps1` 使用系统自带的 .NET Framework 4.x `csc.exe`，无需 Visual Studio、NuGet 或第三方库。

```powershell
git clone https://github.com/reverieofnight/KeepAwake.git
cd KeepAwake
```

```powershell
# 只编译：输出 dist\KeepAwake.compile.exe
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -CompileOnly

# 编译并安装到当前用户：%LOCALAPPDATA%\Programs\KeepAwake\KeepAwake.exe
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

默认安装模式遇到正在运行的已安装实例时会停止并提示先从托盘退出。便携使用时，把 `dist\KeepAwake.compile.exe` 复制到任意可写文件夹并重命名为 `KeepAwake.exe` 即可。若从含非 ASCII / 中文字符的路径启动异常，请将可执行文件移动到纯英文路径。

当前发布程序未做数字签名，Windows SmartScreen 可能显示未知发布者提示。

## 自动化测试

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

脚本在临时目录使用 `csc.exe` 编译并运行三组回归；界面和托盘菜单测试需要可用的 Windows 桌面会话，并会在运行期间显示真实 WinForms 控件。

| 测试套件 | 断言数 | 覆盖范围 |
| --- | ---: | --- |
| `ControllerTests` | 97 | 默认值、屏幕请求、锁屏状态机、暂停/恢复、定时与到期、持久化、退出清理、输入校验、日志 |
| `UiTests` | 59 | 即时生效、无 Apply/Cancel 流程、自绘输入、禁用/错误状态、紧凑布局、渲染导出、配置重载 |
| `MenuTests` | 12 | 托盘菜单透明度/圆角样式、启用/禁用/勾选/悬停绘制、命中区域、分隔线与右键 |

控制器测试调用真实电源请求 API，但隔离了配置和日志并模拟锁屏状态；未把单元测试冒充真实物理锁屏/重启登录测试。界面渲染导出可用于检查各状态下的静态布局，不能代替实机体验。

## 项目结构

```text
src/
  AwakeSettings.cs      模式模型、校验、INI 持久化
  AwakeController.cs    电源请求状态机、定时/到期、锁屏轮询
  Core.cs               Win32 调用、锁屏探测、活动日志
  DrawnControls.cs      自绘数字与日期/时间输入
  SettingsForm.cs       设置窗口、即时应用、状态与倒计时
  TrayMenuForm.cs       不透明的自绘托盘菜单
  Program.cs            入口、单实例、托盘图标、自启与版本资源
  app.manifest          DPI 感知清单
assets/                 应用图标、设置页与托盘菜单预览
tools/                  控制器、界面与菜单回归测试源码
build.ps1               编译/安装脚本
test.ps1                运行全部自动化测试
```

内部命名空间沿用 `KeepAwakeTray`，用于兼容早期版本的配置目录迁移；产品名、窗口标题和发布文件均为 **KeepAwake**。

## 2.4 系列说明

- 2.4.2：以 MIT 许可证正式开源，清理项目结构并补充统一测试脚本；程序版本资源中的开发者仍为 RainyNight，设置页面左下角只显示版本号。
- 2.4.1：从设置页面移除开发者展示，保留程序版本资源中的开发者署名。
- 2.4.0：补充 RainyNight 开发者署名。
- 2.3：设置窗口客户区收紧到 `880 × 804`，保留直接交互和紧凑布局。
- 2.2：产品更名为 KeepAwake，托盘菜单改为不透明自绘窗体。
- 2.0/2.1：引入即时生效、紧凑卡片式设置界面与无透明阴影的托盘菜单。

## 灵感来源与致谢

KeepAwake 的立意来源于微软开源项目 [Microsoft PowerToys](https://github.com/microsoft/PowerToys) 中的 [Awake](https://learn.microsoft.com/windows/powertoys/awake) 模块。本项目受其启发，是另一个独立项目，与 Microsoft 或 PowerToys 项目不存在隶属、合作或背书关系。

PowerToys 以 [MIT License](https://github.com/microsoft/PowerToys/blob/main/LICENSE) 发布，Copyright (c) Microsoft Corporation。PowerToys、Awake 等名称及相关权利归其各自权利人所有。为尊重上游工作并预防性满足署名要求，本项目一并附带其许可声明，详见[第三方许可声明](THIRD-PARTY-NOTICES.md)。

## 贡献

欢迎提交 Issue 和 Pull Request。提交代码前请运行 `test.ps1`，并尽量附上问题复现步骤、Windows 版本以及相关活动日志片段（请先移除日志中不希望公开的本地路径）。参与本项目即表示你的贡献按 MIT 许可证授权。

## 许可证

本项目采用 [MIT License](LICENSE) 开源，Copyright © 2026 RainyNight。
