# Gemini 壁纸伴侣 (`Gemini_plug`) — 工作交接文档

本文档记录 `d:\gemini_plug\Gemini_plug` 项目的背景、技术架构、已解决的核心问题、文件结构与构建测试命令，方便在新对话中无缝继续开发。

---

## 1. 项目目标与底层约束

- **目标应用**：Google 官方 Windows Gemini 桌面端（实测安装路径：`C:\Users\48969\AppData\Local\Google\Gemini\app-1.21.1\Gemini.exe`，基于 **Electron 45.3.3**）。
- **为什么不能直接注入 CSS / 改 `app.asar`**：
  - 实测 `Gemini.exe` 的 Electron Fuses 标志位为 `010011001`：
    - `EnableNodeCliInspectArguments = 0`（禁用 `--remote-debugging-port`，无法用 CDP 注入）；
    - `EnableEmbeddedAsarIntegrityValidation = 1` + `OnlyLoadAppFromAsar = 1`（强完整性校验，改 `app.asar` 会拒绝启动且自动更新会覆盖）。
- **核心原则**：**零修改 `Gemini.exe` 与 `app.asar`**，采用纯 Win32 / DWM 外部窗口合成方案实现静态壁纸美化。

---

## 2. 编译与运行环境约束（非常重要）

- **编译器**：使用系统自带 `.NET Framework 4.8` 64 位 C# 编译器：
  `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
- **C# 5 语法限制**：
  - 禁止使用 C# 6+ 语法：`$"..."` 字符串插值、`?.` / `?[]` 空条件运算符、`=>` 表达式体成员（Lambda `=>` 可用）、`out var`、`using var`、`nameof(...)`、目标类型 `new()`、模式匹配 `is Type x`。
  - 编译参数必须包含 `/unsafe`（`SmartOverlayForm.cs` 指针操作）与 `/codepage:65001`（保证 UTF-8 中文 UI 不乱码）。
- **高分屏 DPI**：启用了 `PerMonitorV2`（[app.manifest](app.manifest) + `NativeMethods.EnablePerMonitorDpiV2()`）。所有 UI 坐标和自绘控件尺寸均需通过 `UiTheme.GetScale(g)` / `UiTheme.GetControlScale(c)` 按当前 DPI 缩放。

---

## 3. 核心架构与双渲染模式

### 模式 A：光影护字模式（`SmartKey`，默认推荐）
- **原理**：保持 `Gemini.exe` **100% 原生不透明**（不添加 `WS_EX_LAYERED`），在其正上方（`GW_HWNDPREV`）叠加一层全鼠标穿透（`WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`）的图层 [SmartOverlayForm.cs](src/SmartOverlayForm.cs)。
- **DWM 规范预乘 Alpha 合成（`A = max(R, G, B)`）**：
  - 通过 `UpdateLayeredWindow(..., ULW_ALPHA)` 上传符合规范的预乘位图（`0 <= R, G, B <= A <= 255`，`100%` 实色遮罩区为 `0,0,0,0`），消除 Windows 11 动态 DirectComposition/MPO 与静态 sRGB 合成路径切换导致的整窗亮度跳变。
  - 通过 `ComputeToneMapParams` 与 `ToneMapChannel` 对壁纸高光峰值进行柔和滚降（`maxChannel = max(105, 215 - ContrastGuardPercent * 2)`、`knee = min(maxChannel, 96)`、`baseScale` 随护字强度平滑下压），保证下方白色文字与图标拥有高不透明度与锐利对比度，同时保持 144Hz 零延迟滚动保护。
- **侧边栏 & 输入栏独立透明度与弹出层过滤**：
  - `GeminiTracker.IsEligibleWindow` 过滤拥有 `GW_OWNER` 的附属弹窗、`WS_EX_TOOLWINDOW` 工具窗及无标准应用边框的浮窗，杜绝多层叠加。
  - 通过 `250ms` 轻量无侵入前台桌面 `BitBlt`（仅在 `GetForegroundWindow() == targetHwnd` 且非拖拽时执行，按标准 `SrcOver` 逆运算 `RecoverGeminiPixel` 反推 Gemini 原像素）自动检测：
    - 左侧边栏边界 `sidebarX`（`#1F1F1F`，24 点纵向采样 + `16px` 悬停断层容错 + 连续帧去抖）
    - 圆角输入栏区域 `inputRect`（`#1E1F21`，9 探针纵向法定人数 + 7 行中位横向扫描 + 遮挡感知对称补全/防收缩滞后 + 连续帧去抖）
  - 按 `SidebarOpacityPercent` 与 `InputBoxOpacityPercent`（`0..100%`，`100%` 为纯实色）分别缩放对应区域的叠加亮度。

### 内存与缓存优化
- **流式 WIC 直接下采样解码**：`ImageProcessor.LoadStaticImage(path, maxDimension)` 使用 `FileStream`（`FileShare.ReadWrite | FileShare.Delete`）+ `TransformedBitmap` 直接写入 `BitmapData.Scan0`，消除 LOH 整文件/整像素数组峰值。
- **叠加层 3 字节缓存与空闲释放**：`SmartOverlayForm` 使用 3 字节/像素 `_wallpaperBgr`（节省 25% 壁纸缓存）；Gemini 非前台/隐藏时释放 `_probeDib`；无活跃窗口或暂停时释放 `_sourceBitmap`，隐藏设置窗时释放预览图，并调用 `NativeMethods.TrimProcessMemory()` 压缩 LOH 与裁剪工作集。
- **文件时间戳缓存失效**：`GeminiTracker`、`SettingsForm` 与 `RecentThumbStrip` 均校验 `File.GetLastWriteTimeUtc`，覆盖更新 `wallpapers\test01.png` 等文件后自动重载刷新。

### 模式 B：传统全窗微透明模式（`Translucent`）
- 在 `Gemini.exe` 正下方（`GW_HWNDNEXT`）挂载托底壁纸窗 [BackingWallpaperForm.cs](src/BackingWallpaperForm.cs)，并对 `Gemini.exe` 设置 `WS_EX_LAYERED` + `SetLayeredWindowAttributes`（默认 `88%`），适合浅色主题或极低占用场景。
- 退出、暂停或切回 `SmartKey` 时自动还原 `Gemini.exe` 原始 `WS_EX_LAYERED` 状态。

### 拖拽与缩放零黑屏优化
- **纯平移拖动**：在 `WINEVENT_OUTOFCONTEXT` 回调中直接调用 `MovePositionFast`（`SetWindowPos(..., SWP_NOSIZE)`），`0` 次位图重绘、`0` 次 `UpdateLayeredWindow`。
- **实时缩放**：`SmartOverlayForm.RenderFastResize`（`unsafe` 并行整数缩放，约 `1.5ms`）+ `BackingWallpaperForm.ResizeFast` + `8ms` 拖动定时器 + `16ms` 尾帧补全定时器 + `160ms` 停手高清重绘（源图加载时预缩放到 `2560px` 以内）。
- **Z-order Topmost 隔离**：`NativeMethods.ResolveOverlayInsertAfter` 检测到前驱窗口为 `WS_EX_TOPMOST`（如桌宠/FPS 浮窗）而 Gemini 非置顶时，自动改用 `HWND_TOP`，避免叠加层落到 Gemini 后方造成短暂黑屏；并在 `CAPTURESTART`/`CAPTUREEND`/`OBJECT_REORDER` 及松手 `45ms` 后校对 Z-order。

---

## 4. 目录与核心文件清单

```text
d:\gemini_plug\Gemini_plug
├── app.manifest                   # PerMonitorV2 DPI 清单
├── build.ps1                      # csc.exe x64 编译脚本 -> dist\GeminiWallpaper.exe
├── start.bat                      # 双击启动 dist\GeminiWallpaper.exe
├── config.json                    # 便携配置文件（自动生成）
├── enable-gemini-autolaunch.ps1   # 绑定开始菜单快捷方式 & 静默开机自启
├── disable-gemini-autolaunch.ps1  # 无损还原原始快捷方式与注册表自启
├── README.md                      # 用户使用说明
├── HANDOFF.md                     # 本交接文档
├── backup\StartMenu_Gemini.lnk    # 原始开始菜单 Gemini 快捷方式备份
├── wallpapers\                    # 内置壁纸（初次启动自动写入 default-aurora.png / test01.png / test02.png）
│   ├── default-aurora.png         # 首次运行自动生成的默认 1920x1080 极光壁纸
│   ├── test01.png                 # 内置壁纸 1（当前 config.json 默认指向此新版图片）
│   └── test02.png                 # 内置壁纸 2
├── dist\GeminiWallpaper.exe       # 编译产物
└── src\
    ├── Program.cs                 # 入口、单实例互斥、--silent / --launch-gemini / --exit / --self-test
    ├── NativeMethods.cs           # Win32 / DWM / GDI32 P/Invoke 与 ResolveOverlayInsertAfter
    ├── AppConfig.cs               # 配置序列化与 HKCU Run 自启管理
    ├── ImageProcessor.cs          # WIC/GDI+ 静态图加载（不锁文件）、4 种填充、3-pass 模糊、暗角
    ├── SmartOverlayForm.cs        # 光影护字叠加层（DWM 加法、区域探测、RenderFastResize）
    ├── BackingWallpaperForm.cs    # 传统模式托底壁纸窗
    ├── GeminiTracker.cs           # WinEventHook 窗口跟踪、快速拖拽/缩放、安全还原
    ├── ModernControls.cs          # Obsidian 深色自绘控件（含 RecentThumbStrip 缩略图条、DarkMenuRenderer）
    ├── SettingsForm.cs            # Obsidian Gemini Studio 设置面板（实时迷你预览、3x2 滑块、DPI 自适应）
    └── TrayApplicationContext.cs  # 系统托盘图标、深色右键菜单、Ctrl+Alt+G 全局热键
```

---

## 5. 当前系统联动状态

- 开始菜单快捷方式 `C:\Users\48969\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Gemini.lnk` 已配置为启动 `dist\GeminiWallpaper.exe --launch-gemini`（保留官方 Gemini 图标，原快捷方式已备份至 `backup\StartMenu_Gemini.lnk`）。
- 注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\GeminiWallpaperCompanion` 已设置为 `"D:\gemini_plug\Gemini_plug\dist\GeminiWallpaper.exe" --silent`，支持 `Alt + Space` 呼出 Gemini 时自动生效。
- 如需编译覆盖正在运行的 `GeminiWallpaper.exe`，可先执行 `dist\GeminiWallpaper.exe --exit` 优雅退出并还原 Gemini，再运行 `build.ps1`。

---

## 6. 构建与自动化自检命令

```powershell
# 1. 若后台正在运行，先优雅退出
& "d:\gemini_plug\Gemini_plug\dist\GeminiWallpaper.exe" --exit

# 2. 编译
powershell -ExecutionPolicy Bypass -File "d:\gemini_plug\Gemini_plug\build.ps1"

# 3. 运行全套 25 项自动化自检（退出码 0 且全部 [PASS]）
$p = Start-Process -FilePath "d:\gemini_plug\Gemini_plug\dist\GeminiWallpaper.exe" -ArgumentList "--self-test", "--self-test-log", "d:\gemini_plug\Gemini_plug\dist\selftest.log" -Wait -PassThru
Get-Content "d:\gemini_plug\Gemini_plug\dist\selftest.log"
Remove-Item "d:\gemini_plug\Gemini_plug\dist\selftest.log" -ErrorAction SilentlyContinue
```
