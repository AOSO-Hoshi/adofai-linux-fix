# ADOFAI Linux Native Fix & Toolkit (Linux版本注入ADOFAI Mod完全体全套解决方案)

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform: Linux](https://img.shields.io/badge/Platform-Linux%20%7C%20SteamDeck-orange.svg)]()
[![Game: ADOFAI](https://img.shields.io/badge/Game-A%20Dance%20of%20Fire%20and%20Ice-red.svg)]()

> **从底层注入到全套修复的完全体解决方案**  
> 一键解决《冰与火之舞》（A Dance of Fire and Ice, ADOFAI）在 Linux / Steam Deck 原生运行环境下的所有顽疾：着色器崩溃、模组管理器方块字乱码、滑动条无法拖动、以及 Together 联机模组反作弊拦截。

[中文文档](#中文文档) | [English Documentation](#english-documentation)

---

<a name="中文文档"></a>
## 中文说明

### 修复原理

在 Linux 原生环境运行 ADOFAI 时，玩家与模组开发者通常会遭遇以下五大痛点：

| 问题现象 | 底层根因 | 本项目解决方案 |
| :--- | :--- | :--- |
| **启动/进关卡瞬间闪退崩溃** | Unity 引擎调用 `Shader.WarmupAllShaders()` 触发 Linux Mesa/RADV/NVIDIA 显卡驱动段错误。 | Harmony 动态拦截，跳过有缺陷的预热函数。 |
| **UMM 界面中文字体全为方块（豆腐块）** | Unity IMGUI 在 Linux 下默认英文字体缺少中日韩（CJK）字形表。 | 自动识别系统安装的 CJK 字体并写入 UMM 配置。 |
| **UMM 界面文字完全空白** | Steam Linux Runtime 容器内 Unity 只能看到 DejaVu 字体，而该字体的常规样式名为 “Book” 而非 “Regular”，导致加载失败。 | 模组直接从 `/run/host` 加载宿主系统字体，优先使用 CJK 字体，并保留已保存的字体设置。 |
| **窗口大小/缩放滑动条无法拖拽** | Unity IMGUI 原生 `SliderHandler` 存在 `scrollTroughSide != 0` 缺陷：滑块追上光标瞬间即强制清空独占焦点（`hotControl = 0`），导致只能单次点击跳转，无法连续拖动。 | 自研独立 Control ID 双向事件分发体系，实现全行程平滑连续拖动，并提供 `[-]`/`[+]` 步进与常用分辨率/缩放预设。 |
| **Together 模组提示禁止使用并锁死联机** | Together 联机模组在内存解密后，扫描 UMM 模组列表并校验内置白名单，第三方模组会被标记为违规。 | 运行时动态拦截解密后的 `Together.dll`，注入白名单并屏蔽 `CaptureDisallowedMods` 拦截函数。 |

---

### 快速使用

#### 方式一：一键自动修复（推荐）

直接克隆本仓库并执行交互式配置工具：

```bash
git clone https://github.com/AOSO-Hoshi/adofai-linux-fix.git
cd adofai-linux-fix
./install.sh
```

或者使用完全静默安装模式（适用于脚本或自动化部署）：

```bash
./install.sh --auto
```

安装时会把 Unity Doorstop 4.6.0 放到 `~/.local/share/adofai-linux-fix/doorstop/`，并写进 Steam 的游戏启动项。之后游戏更新把原来的 DLL 补丁盖掉，从 Steam 再开一次仍然会注入，不用手动再来一遍。机器上需要已经装过一次 Unity Mod Manager。启动项被清空，或者不经过 Steam 直接运行游戏时，这个钩子不会生效。`doorstop/libdoorstop.so` 是 [Unity Doorstop](https://github.com/NeighTools/UnityDoorstop) 4.6.0，许可证是 LGPL-2.1，全文在 `doorstop/LICENSE`。

只重装这个钩子：

```bash
./install.sh --doorstop
```

#### 方式二：手动安装已编译模组

1. 前往 `dist/` 目录获取 `LinuxCrashFix-v1.0.1.zip`（或从 GitHub Releases 下载）；
2. 打开 Unity Mod Manager（UMM）窗口（默认快捷键 `Ctrl + F10`）；
3. 将压缩包直接拖入 UMM 的 **Mods** 标签页即可完成安装。

> 欢迎PR你们自己的发行版打包  

---

### 工具箱功能 (`adofai_fix.py`)

本套件内置了零第三方依赖的 Python 控制台应用程序：
- **`[1] 一键全自动修复`**：自动完成持久注入、游戏路径检测、模组部署、字体修正与白名单绕过。
- **`[2] 安装/更新模组`**：单独部署 `LinuxCrashFix.dll`。
- **`[3] 修复中文字体`**：列出并选择本机字体库中的合适中文字体写入 `Params.xml`。
- **`[4] 源码一键编译`**：调用本地 Mono 编译器重新生成 DLL。
- **`[5] 环境诊断检测`**：检查 UMM 注入状态、核心文件备份与驱动信息。

---

### 常见问题

#### UMM 标签页、按钮或模组开关点击无反应

如果 Unity Mod Manager 能正常打开，但标签页（Mods、Logs、Settings）或模组开关对鼠标点击没有反应，请检查游戏分辨率：

1. 打开 ADOFAI 的显示设置；
2. 将分辨率设为与显示器当前分辨率一致；
3. 重新打开 UMM，再次测试标签页和模组开关。

**可能原因**：全屏分辨率与显示器分辨率不一致时，鼠标坐标可能与画面错位，导致部分点击落空。

目前仅在一台设备上观察到：通过 Steam 运行 Linux 原生版，在 1280x960 显示器上使用 1024x600 全屏。不一定适用于所有环境。

---

<a name="english-documentation"></a>
## English Documentation

### Overview

Running *A Dance of Fire and Ice* (ADOFAI) natively on Linux or Steam Deck often encounters platform-specific issues caused by Unity's IMGUI loop, shader warmup driver incompatibilities, and strict third-party mod validation.

This toolkit provides an all-in-one fix and injection suite:
1. **Shader Warmup GPU Crash Bypass**: Skips `Shader.WarmupAllShaders()` to prevent crashes on Vulkan / Mesa / RADV / NVIDIA drivers.
2. **Continuous Drag Sliders & DPI Scaling**: Completely rewrites the IMGUI slider control flow using canonical Control ID capture. Smoothly drag sliders with mouse lock, direct text input, fine-tuning buttons, and 1080p/2K/4K presets.
3. **Together (TUF) Multiplayer Whitelist Bypass**: Dynamically intercepts the decrypted `Together.dll` in memory, adds `LinuxCrashFix` to `AllowedMods`, clears `CapturedMods`, and suppresses `CaptureDisallowedMods()`.
4. **UMM Font Fix**: Prefers an installed Chinese/Japanese/Korean font (Noto Sans CJK / WenQuanYi and others) to prevent tofu blocks (`□□□`), and falls back to Liberation Sans. It also fixes blank UMM text in the Steam Linux Runtime container, where Unity only sees DejaVu fonts and cannot load them because they have no "Regular" style: the mod loads the host's fonts from `/run/host` instead.

### Installation

#### Method 1: All-in-One CLI Tool
```bash
git clone https://github.com/AOSO-Hoshi/adofai-linux-fix.git
cd adofai-linux-fix
./install.sh --auto
```

The installer copies Unity Doorstop 4.6.0 to `~/.local/share/adofai-linux-fix/doorstop/` and adds it to the game's Steam launch options. After a game update replaces the old patched DLL, launching from Steam injects Unity Mod Manager again. Unity Mod Manager itself still has to be installed once. Clearing the launch options, or starting the game outside Steam, skips the hook. `doorstop/libdoorstop.so` is [Unity Doorstop](https://github.com/NeighTools/UnityDoorstop) 4.6.0, LGPL-2.1 (`doorstop/LICENSE`).

To refresh only the hook:

```bash
./install.sh --doorstop
```

#### Method 2: Manual Installation via UMM
- Grab `dist/LinuxCrashFix-v1.0.1.zip` and drop it into the **Mods** tab in Unity Mod Manager (`Ctrl+F10`).

### Building from Source

Requires Mono C# compiler (`mcs`):
```bash
./scripts/build.sh
```

### Troubleshooting

#### UMM tabs, buttons or mod toggles don't respond to clicks

If Unity Mod Manager opens but its tabs (Mods, Logs, Settings) or mod toggles ignore mouse clicks, check the game's resolution:

1. Open ADOFAI's display settings.
2. Set the resolution to match your display's current resolution.
3. Open UMM and try the tabs and toggles again.

**Likely cause:** when the fullscreen resolution differs from the display's, the mouse position may not line up with what is drawn, so some clicks miss.

Seen on one system: the native Linux build run through Steam, set to 1024x600 fullscreen on a 1280x960 display. It may not apply to every setup.

---

### Project Structure

```
adofai-linux-fix/
├── src/
│   └── LinuxCrashFix.cs         # C# Harmony patches & IMGUI controls
├── dist/
│   ├── LinuxCrashFix/           # Pre-built mod folder
│   └── LinuxCrashFix-v1.0.1.zip # UMM drag-and-drop archive
├── scripts/
│   └── build.sh                 # Mono compilation script
├── adofai_fix.py                # Zero-dependency Python CLI / TUI toolkit
├── install.sh                   # Fast launcher script
├── LICENSE                      # MIT License
└── README.md                    # Bilingual documentation
```

---

### License

This project is licensed under the [MIT License](LICENSE).
Created with ❤️ for the Linux & Steam Deck rhythm gaming community.
