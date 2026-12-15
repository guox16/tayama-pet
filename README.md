# Tayama Pet · 田山桌宠

一个用 C# 和 WPF 编写的 Windows 桌面宠物。田山会轻轻呼吸、随机眨眼，两侧发梢和短马尾也会跟着摆动。

![田山待机动画](design/tayama-idle.gif)

## 构建与运行

在装有 .NET Framework 4.8 的 64 位 Windows 上，用 PowerShell 在项目根目录运行以下命令。

```powershell
.\build-idle.ps1
.\Tayama.exe
```

角色图片已嵌入程序，构建后可以单独运行 `Tayama.exe`。启动后，桌宠会出现在主屏幕右下角。

- 按住鼠标左键拖动角色。
- 右键菜单可以暂停、继续动效或退出。
- 窗口获得焦点时按 Esc 退出。

## 开发

`Idle.cs` 负责透明窗口、呼吸、眨眼和发梢运动。立绘和闭眼素材分别为 `design/tayama-v2.png` 和 `design/blink.png`，角色设定见 [profile-v2.json](design/profile-v2.json)。

在项目根目录运行自测或重新导出 4 秒循环预览。预览使用固定的眨眼时间，桌宠运行时每隔约 3 到 6 秒随机眨眼。

```powershell
Start-Process .\Tayama.exe -ArgumentList '--test' -Wait -PassThru
Start-Process .\Tayama.exe -ArgumentList '--preview' -Wait
```

自测成功时进程退出码为 0。导出预览会更新 `design/tayama-idle.gif`，并生成两张用于检查的静态帧。

角色取材于地主的漫画《在超市后门吸烟的二人》，造型参考[动画官方角色设定](https://yanisuu.com/character/)。本项目为非官方同人作品。
