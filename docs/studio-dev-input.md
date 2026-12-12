# Studio 2.3.0 的鼠标精度与键鼠输入

## 如何选用

要点到固定的桌面位置，使用绝对坐标。要保留相对于起点的移动方向，选择相对位移。启用平滑轨迹后，偏移为 0 时沿直线移动，正负偏移分别向移动方向的右侧和左侧弯曲。预览使用当前引擎实际生成的离散位移，按比例缩放。长路径只抽取部分点绘制，计数仍取完整结果。预览不会移动指针。

## 验证结果

当前引擎保留虚拟桌面的原点和两个端点，中间改用目标像素中心的 16 位坐标，减小靠近量化边界时的偏差。先以 64 位整数减去原点，再限制到有效范围。以 `floor(归一化坐标 × 轴长 / 65536)` 作离线回算，在 1、1366、1920、2560、3440、3840、5120、7680、11520、65536 这十种轴长上逐像素核对，共 102,983 个位置。旧公式有 507 个位置相差一个像素，新公式为 0 个。该测试只衡量坐标换算，未测量真实屏幕与应用程序的最终落点。超过 65,536 像素的单轴无法逐点编码。

短弧线也可能被采样时刻跳过。以 10 ms、水平位移 540、弧线偏移 85 为例，旧算法在约 3.33、6.67 和 10 ms 采样，错过 5 ms 的弧顶。新算法对至少 2 ms 的曲线按需多采一个点，覆盖中点，保留原定结束时间。低于 2 ms 的轨迹维持原采样策略。不会为零位移重复发送事件。历史回放引擎继续使用各自的移动逻辑。

## 软件事件与物理设备

1. 当前前台发送路径采用 Windows [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)。键盘包填入虚拟键及映射出的扫描码，字符输入可使用 Unicode。若今后需要固定键位，可另测 [KEYEVENTF_SCANCODE](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-keybdinput) 模式，重点比较不同键盘布局、右侧修饰键及数字小键盘。本版未切换键盘默认模式。
2. [MOUSEINPUT](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-mouseinput) 的相对移动受指针速度与阈值影响。禁止合并移动消息只能影响消息交付，还可能增加目标窗口负载。本版保留默认合并策略，未修改 Windows 鼠标设置。
3. [Raw Input](https://learn.microsoft.com/en-us/windows/win32/inputdev/about-raw-input) 可用于在测试窗口接收设备报告。项目现有的 `src/tools/HardwareEventProbe` 可测量键盘事件间隔。软件合成事件与设备报告应分别验证。Windows 的 [VHF](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/virtual-hid-framework--vhf-) 需要内核模式的 HID 源驱动。需要真正的硬件输入时，适合用用户控制的 [USB HID](https://www.usb.org/hid) 测试设备与独立接收端做对照。这次未安装虚拟设备、驱动或固件，也未做外接设备实测。

## 本地复测

在 Windows 仓库根目录运行 `dotnet run --project tests/MacroHid.Core.Tests -c Release`，其中 `MousePrecisionTests` 覆盖负原点、越界、弧顶、位移总量和时限。运行 `MacroStudio.exe --ui-snapshot <独立输出目录> zh-CN` 可生成两种主题的监听列表与轨迹预览。使用新的空目录，检查目录中没有 `error.txt`。

若要实际验证热键注册，在独立 PowerShell 会话中将环境变量 `MACROHID_LISTENING_UI_AUDIT` 设为 `1`，再运行同一个测试项目。该测试临时使用 F21、F22 等按键和独立的等待宏，验证暂停、恢复、同键冲突与筛选，随后检查动作模板的插入与撤销。动作模板仅在编辑器内操作，测试不会播放这些动作。
