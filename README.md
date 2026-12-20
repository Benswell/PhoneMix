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

## 怎么确认手机声音已到电脑

播放一段音乐，打开 PhoneMix 主窗口，看设备名上方的状态。**绿色「正在接收音频」** 表示最近几秒在所选通道检测到了声音。耳机里听不到时，先看下方「手机输出」是否指向耳机。

| 窗口状态 | 接下来怎么做 |
| --- | --- |
| 已连接 · 等待播放 | 蓝牙媒体连接已打开。选中电脑并播放几秒。若已经能听到声音，滑块仍灰色，可点「选择通道」。 |
| 已连接 · 通道就绪 | 已识别音量通道，暂未读到声音。暂停、静音片段或设备未提供电平读数都可能出现此状态。 |
| 正在接收音频 | 电脑已检测到所选通道的音频信号。程序只读取峰值，不录音。 |
| 正在确认连接 | Windows 报告连接异常。先等几秒，程序会复查原连接。若变为「未连接」，再点一次「连接音频」。 |

切换耳机后仍然无声时，先在「声音设置」选择耳机，再点右上角「重连」。它会断开并尝试重新连接同一台手机一次。切换到托盘后，已识别的通道会暂停电平检测，打开窗口即可恢复。

## 可选的手机电量刷新

在主窗口底部打开「定时刷新手机电量」。**默认关闭**，关闭时不会发起蓝牙电量请求。打开后，只在音频连接期间尝试读取当前手机的低功耗蓝牙电量服务。首次等待约 5 秒，每次结束后再等 10 分钟。最小化后定时器仍生效，断开音频、关闭开关或退出程序会停止刷新。

| 显示示例 | 含义 |
| --- | --- |
| 手机 72% · 14:35 | 手机直接返回的读数和本次读取时间。 |
| 系统记录 65% · 有变化 | Windows 的记录在这次请求前后发生变化，手机未直接返回有效值。 |
| 系统记录 65% · 未确认 | 只读到 Windows 保存的数值，可能滞后。 |
| 暂未获取 | 暂无可用电量记录，或手机没有开放可识别的电量服务。 |

连续 3 次既没读到手机电量，也没观察到系统记录变化时，会暂停尝试。关闭再开启开关，或下次连接音频时恢复。请求电量可能让手机的蓝牙状态短暂变化。若影响播放，请关闭开关。Windows 设置页的更新时间由系统和设备决定，程序无法强制刷新它。

## 游戏中使用

- **手机音量**　滑块和静音按钮控制选中的手机通道。若无法识别，播放音乐并点「选择通道」，优先选择同时带有手机名与 `A2DP SNK` 或 `A2DP Sink` 的项。
- **全局静音**　连接后按 `Ctrl + Shift + F9` 静音或恢复。若被占用，程序会尝试 `Ctrl + Alt + F10`。以主窗口显示的组合为准。快捷键不控制游戏麦克风。
- **收起窗口**　最小化后在系统托盘继续运行。单击图标恢复，右键可连接、断开或静音。右上角 × 会退出。
- **启动重连**　打开「启动时自动连接上次的手机」后，下次启动只尝试上次成功连接的设备。按住 Shift 启动可跳过。如需仅尝试一次，在程序退出后运行 `PhoneMix.exe --connect-last`，不会改变开关设置。

## 常见问题

| 现象 | 建议 |
| --- | --- |
| 已配对但列表为空 | 确认电脑蓝牙开启，手机支持 A2DP 媒体输出。退出其他接收软件，刷新列表，必要时在两端移除旧配对后重配。单有蓝牙通话或 BLE 能力不够。 |
| 已连接却没有声音 | 确认手机媒体输出是电脑，检查手机和 Windows 混音器的音量、静音状态。「手机输出」显示当前播放会话的设备。「默认输出」仅表示 Windows 当前的默认设备。 |
| 手机的蓝牙状态反复变化 | 检查音乐是否也跟着中断。先等「正在确认连接」结束，避免在两端反复点击。若持续中断，检查其他接收软件、手机的播放目的地及电脑蓝牙驱动。 |
| Windows 蓝牙页面的手机电量不变 | 可以打开「定时刷新手机电量」并留意读数来源。[蓝牙电量服务](https://learn.microsoft.com/en-us/windows-hardware/design/accessory-guidelines/bluetooth-accessory-guidelines/bluetooth-accessory-guidelines-battery-profiles-services)可能暂不可用。请以手机为准，无需为此反复断开音频。 |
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
