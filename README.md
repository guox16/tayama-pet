# Tayama Pet · 田山桌宠

一个用 C# 和 WPF 编写的 Windows 桌面宠物。田山会轻轻呼吸、随机眨眼，两侧发梢和短马尾也会跟着摆动。

![小龙卷风换装](design/tayama-switch.gif)

## 构建与运行

在装有 .NET Framework 4.8 的 64 位 Windows 上，用 PowerShell 在项目根目录运行以下命令。

```powershell
.\build-idle.ps1
.\Tayama.exe
```

角色图片已嵌入程序，构建后可以单独运行 `Tayama.exe`。启动后，桌宠会出现在主屏幕右下角。

- 按住鼠标左键拖动角色。
- 双击角色或在右键菜单里切换上班的山田和下班的田山。角色会屈膝起跳，在空中转身换装，落地后站稳。全程约 1.96 秒，其中落地后收手约 0.55 秒，暂停时直接换装。
- 右键菜单可以暂停、继续动效或退出。
- 窗口获得焦点时按 Esc 退出。

## 截图和贴图

右键点击桌宠，打开“快捷键设置”，点击对应输入框并按下新组合键。保存后立即生效，配置保存在 `%LOCALAPPDATA%\Tayama\hotkeys.txt`。选择“恢复默认”后点击“保存”即可还原下表中的按键。

| 默认全局快捷键 | 操作 |
| --- | --- |
| F1 | 冻结屏幕，拖动框选。按 Enter 或点击“复制”将选区复制到剪贴板，按 Esc 或右键取消。 |
| F2 | 框选后将选区原地置顶。平时将剪贴板中的图片贴到鼠标附近。 |
| Alt+2 | 关闭本桌宠创建的所有贴图。 |

框选时可查看选区左上角坐标和像素尺寸。拖动选区内部可移动，拖动蓝色圆点可调整大小，双击选区可复制。侧边按钮依次用于全选屏幕、切换遮罩深浅和重新框选。

选区下方的工具栏提供矩形框、画笔、直线和顺序标签。选择绘图工具后在选区内拖动，选择顺序标签后单击即可依次标上 1、2、3。

点击直线右侧的下拉按钮，可选择无箭头、终点箭头、起点箭头或双向箭头，也可以切换实心箭头。按住 Shift 拖动可沿水平、垂直或 45° 斜线绘制。样式只影响之后绘制的线条。

按 Ctrl+Z 或点撤销可撤回上一次标注。再次点击当前工具或按右键退出标注模式。调整选区会保留标注，重新框选会清空标注并从 1 开始编号。复制、贴图和保存 PNG 都会包含选区内的标注。

拖动贴图可移动，双击或在贴图获得焦点时按 Esc 可关闭单张。截图、贴图和关闭所有贴图也可从桌宠右键菜单操作。如果菜单显示快捷键“不可用”，请在设置中换用其他按键，或释放其他程序占用的快捷键后重新保存。

## 开发

`Idle.cs` 负责透明窗口、呼吸、眨眼和发梢运动。待机沿用各自的最后一张收尾帧，呼吸和发梢动作在换装结束前就已开始。原始造型参考为 `design/tayama-v2.png`，闭眼素材为 `design/blink.png`，角色设定见 [profile-v2.json](design/profile-v2.json)。

在项目根目录运行自测或重新导出循环预览。预览使用固定的眨眼时间，桌宠运行时每隔约 3 到 6 秒随机眨眼。

```powershell
Start-Process .\Tayama.exe -ArgumentList '--test' -Wait -PassThru
Start-Process .\Tayama.exe -ArgumentList '--preview' -Wait
Start-Process .\Tayama.exe -ArgumentList '--whirl' -Wait
```

自测会核对双向换装中每帧的人物数量，并逐像素比对同一时刻的换装末帧和待机画面。成功时进程退出码为 0。`--preview` 会更新 `design/tayama-idle.gif`，并生成两张用于检查的静态帧。`--whirl` 导出 192 帧的双向切换预览。换装效果见 `Whirl.cs`，起跳与落地的关键帧来自 `design/jump-tayama.png` 和 `design/jump-yamada.png`，过渡帧来自 `design/step-tayama.png` 和 `design/step-yamada.png`，收尾采用 `design/settle-tayama.png` 和 `design/settle-yamada.png` 中的独立全身帧，每帧只绘制一个人物，工作装立绘见 `design/yamada-work-v1.png`。

角色取材于地主的漫画《在超市后门吸烟的二人》，造型参考[动画官方角色设定](https://yanisuu.com/character/)。本项目为非官方同人作品。
