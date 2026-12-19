# PhoneMix

一副耳机，同时听电脑游戏和手机里的音乐、视频。耳机接在电脑上，PhoneMix 让 Windows 充当蓝牙音箱。手机端无需安装应用。

**[下载 Windows x64 单文件程序](https://github.com/Benswell/PhoneMix/releases/latest/download/PhoneMix.exe)**　·　[版本与校验文件](https://github.com/Benswell/PhoneMix/releases/latest)　·　[项目总结与测试范围](./项目总结.md)

![PhoneMix 主窗口，使用示例设备名演示手机音量控制](docs/preview.png)

## 第一次使用

1. 电脑需要 Windows 10 2004（19041）或更高版本、可用的经典蓝牙适配器和驱动。将耳机设为 Windows 默认音频输出，游戏也选这副耳机。
2. 双击 `PhoneMix.exe`，点「配对新设备」。在手机上打开蓝牙设置，在 Windows 中添加蓝牙设备，确认两端配对码一致。已配对可跳过这一步。
3. 返回主窗口，点「刷新」，点设备名选择手机，再点「连接音频」。在手机上播放媒体，先用较低音量试听。
4. 若手机仍在外放，请按下表切换播放目的地。Windows 创建手机音频通道可能需要几秒钟。

| 手机 | 在哪里切换 |
| --- | --- |
| iPhone | 打开控制中心，在播放面板里点音频输出图标，选择电脑。参见 [Apple 蓝牙音频指南](https://support.apple.com/zh-cn/guide/iphone/iph01b6ea9a3/ios)。 |
| Android | 在已配对的电脑详情中确认「媒体音频」已打开，再在媒体输出中选择电脑。厂商菜单可能不同。参见 [Google 蓝牙排查指南](https://support.google.com/android/answer/9769184?hl=zh-Hans)。 |
| 其他支持经典蓝牙媒体输出的手机 | 在蓝牙设备详情或音频输出菜单中选择电脑。以 Windows 实际列出的 A2DP 音源为准。 |

## 游戏中使用

- **手机音量**　滑块和静音按钮控制选中的手机通道。若无法识别，播放音乐并点「选择通道」，优先选择同时带有手机名与 `A2DP SNK` 或 `A2DP Sink` 的项。
- **全局静音**　连接后按 `Ctrl + Shift + F9` 静音或恢复。若被占用，程序会尝试 `Ctrl + Alt + F10`。以主窗口显示的组合为准。快捷键不控制游戏麦克风。
- **收起窗口**　最小化后在系统托盘继续运行。单击图标恢复，右键可连接、断开或静音。右上角 × 会退出。
- **启动重连**　打开「启动时自动连接上次的手机」后，下次启动只尝试上次成功连接的设备。按住 Shift 启动可跳过。这项设置不会让程序随系统自启。

## 常见问题

| 现象 | 建议 |
| --- | --- |
| 已配对但列表为空 | 确认电脑蓝牙开启，手机支持 A2DP 媒体输出。退出其他接收软件，刷新列表，必要时在两端移除旧配对后重配。单有蓝牙通话或 BLE 能力不够。 |
| 已连接却没有声音 | 确认手机媒体输出是电脑，检查手机和 Windows 混音器的音量、静音状态。换耳机后先改 Windows 默认输出，再断开并重连。 |
| 音量滑块是灰色 | Windows 可能尚未建立可控通道。保持播放后再试。若只看到「麦克风」，先在混音器里用暂停和播放确认对应项。无法确认时用手机音量键，避免调整其他声音。 |
| 同名手机难以分辨 | 设备列表会显示临时编号。建议在手机设置中改成不同的蓝牙名称后刷新。程序不会只凭相同的名称自动重连。 |
| 耳机音质突然变差 | 经典蓝牙耳机使用麦克风时可能进入 [HFP 免提通话模式](https://learn.microsoft.com/zh-cn/windows-hardware/drivers/bluetooth/bluetooth-classic-audio)。改用电脑内置或 USB 麦克风，在 Windows 10 选择 Stereo 输出。 |
| 声画不同步 | 蓝牙编解码和缓冲会引入延迟。电脑再接蓝牙耳机会增加一段无线传输，有线或 USB 耳机可减少这部分延迟。游戏声音仍由电脑本地播放。 |

## 从源码构建

预编译的 x64 程序自带运行时。自行构建需要 [Windows 版 .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，首次还原依赖需联网。在仓库根目录打开 PowerShell。

```powershell
dotnet restore .\src\PhoneMix.csproj
dotnet run --project .\src\PhoneMix.csproj -c Release
```

关闭运行中的 PhoneMix 后，双击 `build.cmd`，或执行以下命令生成 `publish\PhoneMix.exe`。

```powershell
dotnet publish .\src\PhoneMix.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\publish
```

更多信息见[源码索引、验证方法和兼容性边界](./项目总结.md)。
