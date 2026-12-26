# GameLens 映译

**Windows x64 · 英语 / 日语 → 简体中文**　[下载 V1.6 测试版](https://github.com/Rstereo/GameLens/releases/tag/v1.6-beta.1) · [V1.5 稳定版](https://github.com/Rstereo/GameLens/releases/tag/v1.5)

GameLens 识别游戏窗口里的横排字幕和菜单，将中文译文显示在原文位置或下方。可以自动扫描整个窗口，也可以只框选需要翻译的区域。程序不修改游戏文件，不注入代码，也不读取游戏内存。

[快速开始](#快速开始) · [常用按键](#常用按键) · [项目结构](#项目结构) · [测试](#测试) · [完整使用说明](使用说明.txt)

> **隐私提示**　截图在本机处理。默认开启在线翻译，词表和缓存未命中的文字会发送至[第三方翻译服务](https://xiaoapi.cn/detail/37)，其中可能包含聊天内容或玩家名。需要离线使用时，请在开始识别前选择「仅本地词表」，此时只能使用词表和本次运行的缓存。

## V1.6 测试版

- **字幕跟随原文消失**　实时模式在下一次识别时清除消失的字幕。需要保留时，按 Ctrl + Alt + T 固定译文。
- **下方纯字**　在「剧情字幕」中选择「下方纯字」，白色译文紧跟原文，无底板、无边框。多行原文下方空间不足时会缩小字号，必要时移到上方。
- **离线词表**　新增 184 条译文，涵盖视觉小说、成人向作品的菜单、日常对白和常用操作。共 299 条译文，支持 847 个英日文写法。按整行或整句匹配。
- **识别与翻译**　跳过纯色区域，对部分识别失败的文字增强对比度后重试。先显示本地命中的译文，再等待联网结果。

## 快速开始

推荐使用 64 位 Windows 10（2004 及以上版本）或 Windows 11，并安装 .NET Framework 4.8。

**首次使用**　下载 `GameLens-1.6-x64.zip`，完整解压到新文件夹，运行 `GameLens.exe`。若桌面 `fy` 目录已安装原版 V1.5，退出映译后可运行 `GameLens-Update-1.6.exe`。自定义过词表或源码时，建议用完整包并手动合并改动。

**从源码启动**　在项目根目录打开 PowerShell，依次运行以下命令。

```powershell
.\build.cmd
.\GameLens.exe
```

1. 先点击「试译」体验效果。剧情模式下按空格翻到第 5 页查看短句，再到第 6 页检查译文是否消失。
2. 将游戏设为窗口化或无边框模式，确保窗口完整位于一块屏幕上。切回游戏，按 **Ctrl + Alt + A** 自动识别。
3. 如需手动选择区域，按 **Ctrl + Alt + R** 拖框。按 **I** 可设置忽略区，按 **Enter** 确认。

| 游戏场景 | 推荐设置 | 显示效果 |
| --- | --- | --- |
| 主菜单、分支选项 | 菜单模式 | 逐行翻译，相邻按钮独立显示 |
| 需要对照原文的字幕 | 剧情字幕 + 下方纯字 | 同时保留原文和中文 |
| 位置变化的字幕 | 自动识别 + 剧情字幕 | 优先扫描下半屏，逐行显示 |
| 固定对白框、跨行长句 | 手动框选 + 剧情字幕 | 可合并以逗号或顿号结尾的相邻对白 |

## 常用按键

| 全局快捷键 | 操作 |
| --- | --- |
| Ctrl + Alt + A | 自动识别当前游戏窗口 |
| Ctrl + Alt + R | 框选或编辑 1–12 个翻译区域 |
| Ctrl + Alt + M | 切换菜单与剧情模式 |
| Ctrl + Alt + S | 暂停或继续，暂停时隐藏译文 |
| Ctrl + Alt + T | 固定当前译文或恢复实时翻译 |
| Ctrl + Alt + L | 恢复当前游戏已保存的选区 |

## 项目结构

| 路径 | 用途 |
| --- | --- |
| [src/](src/) | C# 源码、应用清单和图标 |
| [tests/Check.cs](tests/Check.cs) | 自测入口，覆盖 OCR、翻译、缓存和显示逻辑 |
| [models/](models/) | ONNX 文本检测模型及英文、多语言识别模型 |
| [lib/](lib/) | ONNX Runtime、.NET 依赖和联网翻译使用的 curl |
| [build.cmd](build.cmd) | 编译主程序或运行自测 |
| [GameLens.exe.config](GameLens.exe.config) | .NET 运行时配置、依赖查找路径和版本绑定 |
| [词表.txt](词表.txt) | 自定义翻译，每行填写 `原文=译文`，保存为 UTF-8 后重启生效 |
| [使用说明.txt](使用说明.txt) | 框选操作、显示设置和窗口捕获兼容性说明 |
| [THIRD_PARTY.txt](THIRD_PARTY.txt) · [licenses/](licenses/) | 第三方组件来源、模型校验值和许可文本 |

### 源码导航

程序捕获游戏窗口后，OCR 找到文字及其位置，过滤无效内容，依次查询词表、缓存和在线服务，最后在对应位置绘制译文。

| 模块 | 源文件 | 主要职责 |
| --- | --- | --- |
| 启动与控制 | [Program.cs](src/Program.cs) · [Panel.cs](src/Panel.cs) | 主面板、快捷键与扫描调度 |
| 窗口与选区 | [WindowCapture.cs](src/WindowCapture.cs) · [Desktop.cs](src/Desktop.cs) | 捕获目标窗口、手动框选和悬浮层管理 |
| 文字识别 | [Ocr.cs](src/Ocr.cs) · [TextFilter.cs](src/TextFilter.cs) | 检测文字、识别内容、过滤按键提示和无效文本 |
| 区域管理 | [AutoRegions.cs](src/AutoRegions.cs) · [RegionProfiles.cs](src/RegionProfiles.cs) | 自动筛选文字区域，保存和恢复各游戏的手动选区 |
| 翻译 | [Translate.cs](src/Translate.cs) | 文本分组、词表匹配、缓存与在线请求 |
| 译文显示 | [CoverRenderer.cs](src/CoverRenderer.cs) · [HeldTranslation.cs](src/HeldTranslation.cs) | 绘制覆盖层，更新、固定或清除译文 |
| 下方纯字 | [PlainSubtitles.cs](src/PlainSubtitles.cs) | 按原文框分组，计算屏幕边缘位置并绘制字幕 |
| 内置试译 | [Example.cs](src/Example.cs) | 提供无需启动游戏即可体验的示例画面 |

## 测试

运行 `.\build.cmd test` 执行离线自测。V1.6 测试包已通过 49 项离线测试，真实游戏兼容性和联网延迟仍待验证。

| 命令 | 检查内容 |
| --- | --- |
| `.\build.cmd test desktop` | 交互式桌面上的悬浮层显示 |
| `.\build.cmd test capture` | Windows Graphics Capture 窗口捕获 |
| `.\build.cmd test online` | 使用固定样文请求第三方翻译服务，需要联网 |

## 常见问题

- **启动时提示缺少依赖**　检查是否完整解压了 `lib/` 和 `models/`，并确认已安装 VC++ 2015–2022 x64 运行库。
- **画面没有更新**　检查是否暂停或固定了译文。独占全屏、最小化或受保护的窗口可能无法捕获，可切回窗口化模式并重新选择游戏。
- **小字漏识别或按钮混在一起**　缩小识别区域，分别框选按钮。竖排文字、艺术字和动态背景仍可能影响识别效果。

