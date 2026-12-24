# GameLens 映译 1.5

Windows x64 游戏屏幕翻译工具。支持自动定位、手动框选、英日文 OCR、菜单逐行翻译和半透明覆盖显示。

## 从源码运行

使用 Windows 10/11 x64 和 .NET Framework 4.8。保留 models、lib、词表和配置文件的目录结构。在项目根目录运行以下命令。

```powershell
.\build.cmd
.\GameLens.exe
```

运行 ` .\build.cmd test ` 执行离线测试。游戏使用窗口化或无边框模式。快捷键与设置见[使用说明](使用说明.txt)。

OCR 在本机运行。启用在线翻译后，需联网翻译的识别文本会发送到第三方服务。依赖来源和许可见 [THIRD_PARTY.txt](THIRD_PARTY.txt) 和 licenses 目录。
