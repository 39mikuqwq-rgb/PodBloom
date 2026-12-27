<div align="center">

# PodBloom

**打开 AirPods 充电盒，在 Windows 上看电量、点一下连接。**

Windows 11 x64　·　AirPods Pro 3 实机验证　·　中文界面　·　单文件运行

[下载 Windows 版](https://github.com/39mikuqwq-rgb/PodBloom/releases/latest/download/PodBloom.exe)　 · 　[所有版本](https://github.com/39mikuqwq-rgb/PodBloom/releases)　 · 　[使用说明](#快速开始)

<img src="docs/hover.gif" width="530" alt="在深色弹窗中查看左右耳与充电盒电量，鼠标拖动蓝色按钮后回弹">

</div>

PodBloom 平时只在系统托盘里运行。充电盒靠近电脑开盖时，桌面右下角会出现一张卡片。点一下「连接」即可请求 Windows 连接已配对的耳机。连接成功后按钮收起，合盖时卡片自动消失。

## 快速开始

1. 在 Windows **设置 → 蓝牙和设备** 中配对 AirPods。耳机名称中请保留 `AirPods`。
2. 下载 `PodBloom.exe`，放到固定文件夹并双击。程序启动时不会显示主窗口，可在任务栏的隐藏图标中找到它。
3. 把耳机放回充电盒，合盖几秒，再靠近电脑打开盒盖。
4. 想让它随电脑启动，在托盘菜单勾选 **登录时启动**。在 **外观** 中选择跟随系统、浅色或深色。

<table>
<tr><td align="center"><img src="docs/light.png" alt="浅色，等待连接" width="400"><br>浅色 · 等待连接</td><td align="center"><img src="docs/dark.png" alt="深色，已连接" width="400"><br>深色 · 已连接</td></tr>
</table>

截图和动画中的设备名称、电量均为演示数据。

## 看懂这张卡片

- **电量**　左耳、右耳、充电盒分别显示。闪电表示充电中。蓝牙广播提供的电量按 10% 分档，数据缺失或超过 30 秒未更新时显示横线。
- **连接**　轻点按钮发起连接。按住拖动可体验玻璃形变，松开后回弹。拖动超过阈值时不会触发连接。
- **关闭**　收到关盖广播后自动收起。也可以点右上角的 ×。关闭卡片不会断开耳机。

## 兼容性与排查

已在 Windows 11 x64 和 AirPods Pro 3 上验证。电脑需要支持低功耗蓝牙扫描和经典蓝牙音频。其他型号、固件和蓝牙适配器的表现可能不同。

| 遇到的问题 | 建议 |
| --- | --- |
| 开盖没有弹窗 | 检查托盘图标和系统蓝牙。首次配对后等约 30 秒，至少放一只耳机在盒中，靠近电脑重新开盖。 |
| 显示连接失败 | 保持盒盖打开，戴上耳机，检查其他设备是否正在使用耳机。可从托盘打开 Windows 蓝牙设置。 |
| 已连接但没有声音 | 在 Windows 音量面板中确认输出设备为 AirPods。 |
| 电量与手机有差异 | 卡片显示附近同型号耳机的广播估算值。若附近有多副同型号耳机，可能误触发或读取到另一副的电量。 |

本版不提供跨设备自动切换、手机音频中转或心率读取。程序没有云端服务，蓝牙广播在本机处理。主题偏好与可选的登录启动项保存在当前用户的注册表中。

**卸载**　先取消「登录时启动」，在托盘菜单中选择「退出」，然后删除程序文件。若移动了程序，请在新位置重新勾选登录启动项。

## 从源码构建

在 Windows 11 x64 的 PowerShell 中，从仓库根目录运行以下命令。脚本使用系统自带的 .NET Framework 4.x 编译器、WPF 和 Windows Runtime 元数据。

```powershell
.\build.ps1
.\build.ps1 -Test
```

可执行文件位于 `dist\PodBloom.exe`。测试使用模拟广播和虚拟设备，检查开合盖、重复广播、电量、窗口状态、按钮拖动与回弹。测试需要交互式 Windows 桌面，不会主动连接真实耳机。

## 项目说明

PodBloom 是独立开发的 Windows 工具，与 Apple 无隶属关系。AirPods 是 Apple 的商标，产品图来自 [Apple 官网](https://www.apple.com.cn/shop/buy-airpods/airpods-pro-3)，相关权利归原权利人所有。

实现参考了 [LibrePods 的蓝牙广播解析](https://github.com/librepods-org/librepods/blob/main/linux/ble/blemanager.cpp)、[Windows 蓝牙音频连接示例](https://github.com/chrispoulter/bluetooth-audio-switch)、[Apple 的 Liquid Glass 设计介绍](https://developer.apple.com/videos/play/wwdc2025/219/) 和 [Kube 的折射效果说明](https://kube.io/blog/liquid-glass-css-svg/)。

