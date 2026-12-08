# Gemini 壁纸伴侣 (`Gemini_plug`)

专为 **Google 官方 Gemini Windows 桌面端 (`Gemini.exe`)** 打造的轻量级静态壁纸伴侣工具，**零修改官方安装文件、不破坏签名、不受客户端自动更新影响**。

## 核心特性

由于官方 Gemini 桌面端基于 Electron 打包并锁定了安全熔断开关（禁用调试端口与 `app.asar` 完整性校验），本工具提供两种非侵入式窗口合成模式：

1. **光影护字模式（`SmartKey`，默认推荐）**：
   - 让 `Gemini.exe` 保持 **100% 原生不透明**；
   - 采用符合 DWM 规范的 **硬件预乘 Alpha 合成（`A = max(R, G, B)`）**，在 Windows 11 动态 DirectComposition 与静态合成路径下亮度完全一致，**零 `PrintWindow` 截屏冲突、滚动文字永不黑闪、144Hz 丝滑拖拽缩放**；
   - 通过 **护字对比度保护**（高光滚降上限与对比度曲线压低过亮区域 Alpha）确保白色文字与图标始终拥有高不透明度与锐利清晰度，并支持自动识别**侧边栏与输入栏独立透明度**。
2. **传统全窗微透明模式（`Translucent`）**：
   - 在 Gemini 主窗口正下方挂载托底壁纸跟随窗，并将 Gemini 整体设为半透明（适合浅色主题或极低占用场景）。
   - 暂停、还原或退出时，自动将 Gemini 恢复为 100% 原生状态。
3. **内置壁纸与低内存占用**：
   - 初次启动自动加载 `wallpapers/` 目录下的 3 张内置壁纸（`default-aurora.png`、`test01.png`、`test02.png`）到最近壁纸栏；支持悬停 `×` 或右键菜单移除/清空最近记录（不删除原文件），并支持按文件修改时间自动刷新重载（替换更新 `test01.png` 等文件即可生效）。
   - 采用流式 WIC 直接下采样解码，并在空闲或隐藏设置窗口时自动释放临时缓存并裁剪工作集内存。

## 快速使用

1. 双击运行 [start.bat](start.bat)（或直接运行 [dist/GeminiWallpaper.exe](dist/GeminiWallpaper.exe)）。
2. 初次启动会自动加载 `wallpapers/` 下的默认壁纸并打开设置面板。
3. 点击 **选择壁纸...** 或直接把本地静态图片（支持 `PNG / JPG / JPEG / WebP / BMP`）拖入预览框即可生效。
4. 关闭设置窗口后会最小化到系统托盘后台运行；右键托盘图标可快速换图、开关壁纸或退出并还原。

## 打开 Gemini 时自动启动（无感伴随）

- 运行一次 [enable-gemini-autolaunch.ps1](enable-gemini-autolaunch.ps1) 后：
  - 通过开始菜单/桌面 **Gemini** 快捷方式打开 Gemini 时，会自动静默启动壁纸伴侣并拉起官方 Gemini（不弹出设置窗口）；
  - 同时启用静默开机自启（`--silent`），通过 `Alt + Space` 快捷键呼出 Gemini 时同样直接生效。
- 如需恢复原始快捷方式与关闭自启，运行 [disable-gemini-autolaunch.ps1](disable-gemini-autolaunch.ps1) 即可无损还原。

## 推荐参数

- **光影护字模式 · 壁纸显色强度**：`85% ~ 95%`（文字与图标始终保持 100% 清晰）
- **护字对比度保护**：默认 `22%`（柔和压低壁纸过亮高光，确保浅色壁纸下文字依然清晰）
- **侧边栏 / 输入栏不透明度**：默认 `85%`（`100%` 为纯实色，`0%` 为全透出壁纸，文字依然 100% 清晰）
- **传统微透明模式 · 窗口不透明度**：`84% ~ 92%`
- **壁纸暗角压暗**：`15% ~ 30%`（配合深色模式文字对比度更舒服）
- **全局快捷键**：`Ctrl + Alt + G` 一键开启 / 暂停壁纸效果

## 从源码编译与自检

无需额外安装 Visual Studio 或 .NET SDK，直接调用 Windows 自带 .NET Framework 4.8 编译器即可：

```powershell
powershell -ExecutionPolicy Bypass -File "build.ps1"
```

编译产物位于 `dist\GeminiWallpaper.exe`。运行全套自动化自检：

```powershell
$p = Start-Process -FilePath "dist\GeminiWallpaper.exe" -ArgumentList "--self-test", "--self-test-log", "dist\selftest.log" -Wait -PassThru
Get-Content "dist\selftest.log"
```
