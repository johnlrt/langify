# Langify

基于 **C# / .NET 8（WPF + Win32 P/Invoke）** 编写的 **Punto Switcher 4.5.0.583** 自动键盘布局切换器功能的纯开源（clean-room）实现。
本项目依据通过 **REA**（`github.com/morluto/rea`）对安装程序及二进制模块进行静态分析的结果设计而成。

---

## 功能特性（完整复刻 Punto Switcher 功能）

- **自动布局切换（`QWERTY ↔ ЙЦУКЕН`）：**
  - 输入单词缓冲
  - 即时触发规则（如 `ццц → www`、`реез → http`、`юучу → .exe`）
  - 前缀、子串包含及精确匹配规则
  - 语音组合（phonotactic）n-gram 分析器
  - 完整支持规则与例外表：
    - `Data/rules.dat`
    - `Data/triggers.dat`
    - 可选加载 CP1251 `XOR 0xAA` 格式的自定义 `ps.dat`
  - 自定义规则（`user.dic`），优先级高于内置规则
  - 连续撤销 `N` 次后交互式提示添加规则
  - 撤销上一次自动切换
  - 手动转换上一个输入的单词（`Break`）

- **文本与大小写修正：**
  - 修正前两个字母大写（`ПРивет → Привет`、`HEllo → Hello`）
  - 修正误按 `Caps Lock` 导致的反转大小写（`пРИВЕТ → Привет`、`hELLO → Hello`）并自动关闭 Caps Lock
  - 禁用 `Caps Lock` 键
  - 使用 `Scroll Lock` 代替 `Caps Lock` 模式
  - 双击 `空格` 自动输入逗号
  - 忽略缩写词（`HTTP`、`СССР`）
  - 忽略密码输入（启发式检测 + 焦点控件 `ES_PASSWORD` 检查）

- **选中文本与剪贴板转换：**
  - 转换选中文本（`Shift+Break`）及剪贴板文本的键盘布局
  - 转换选中文本（`Alt+Break`）及剪贴板文本的音译，支持自定义音译表：
    - `translit-en.dat`
    - `translit-ru.dat`
  - 切换选中文本大小写（`小写 → 大写 → 首字母大写`）
  - 将数字转换为俄语文本（最高支持至 vigintillion，并支持卢布与戈比）
  - 无格式粘贴文本
  - 剪贴板历史记录（`clipboard_history.dat`）

- **自动替换（`replace.dat`）：**
  - 通过 `空格`、`Enter` 或 `Tab` 触发缩写替换，即使在错误布局下输入也能生效
  - 支持光标位置标记 `[курсор]`
  - 带有可调透明度的快速自动替换列表弹窗
  - 系统托盘菜单快速访问

- **单键切换布局与灵活模式：**
  - 支持多种切换键：
    - 右 / 左 `Ctrl`
    - 右 / 左 `Shift`
    - `Caps Lock`
    - `Alt+Space`
    - `Ctrl+Space`
    - `Win+Space`
    - 任意 `Ctrl` / `Shift`
    - 为俄语（RU）和英语（EN）分别设置独立按键
  - 支持“仅俄语 / 仅英语”模式
  - 支持“统一布局”模式
  - 支持自定义布局别名（`RusLayoutAlias`、`EngLayoutAlias`）

- **托盘指示器与浮动指示器：**
  - 通知区域图标支持国旗或文本代码（`RU` / `EN`）
  - 暂停自动切换时图标变暗提示
  - 浮动指示器可跟随输入光标（插入点）或固定在屏幕指定位置

- **日记本（`diary.dat`）：**
  - 记录输入的文本（可设置最小词数阈值）及剪贴板内容
  - 设置密码后使用 **AES-256-GCM + PBKDF2-SHA256** 加密存储
  - 日记查看器支持：
    - 按日期或时间段筛选
    - 关键词搜索
    - 按时间段删除记录
    - 自动清理超过 `N` 天的旧记录
    - 导出为 **RTF / HTML / TXT** 格式

- **排除程序与兼容性（`defaultconf.json`）：**
  - 按 `.exe` 进程名、文件夹路径或窗口标题设置排除规则：
    - `prog_ex.dat`
    - `folders.dat`
    - `titles.dat`
  - 针对各类应用的兼容性策略：
    - 即时通讯软件（Telegram、WhatsApp、Discord — 通过剪贴板粘贴）
    - 游戏（自动 unhook）
    - 办公软件与 IDE

- **音效提示：**
  - 16 个可自定义事件
  - 内置合成 PCM `.wav` 音效文件（`Sounds/`）

- **问题规避与便携模式：**
  - 在按下 `Backspace`、方向键、`Delete` 或手动切换布局后禁止自动切换
  - 便携模式：将数据存储在应用程序目录中（`userdata.local`）
  - 配置文件：`preferences.xml`

---

## 架构设计

- `src/Langify.Core`
  - 跨模块核心库
  - 包含业务逻辑、规则解析器、音译引擎、日记加密、文本转换器、XML 配置管理以及 WAV 音频生成器
- `src/Langify.App`
  - 基于 WPF + WinForms `NotifyIcon` 的 Windows 客户端
  - 集成全局低级钩子（`WH_KEYBOARD_LL`、`WH_MOUSE_LL`）、`SendInput`、`WM_CLIPBOARDUPDATE`
  - 提供指示器及所有设置/日记窗口
- `tests/Langify.Core.Tests`
  - xUnit 单元测试套件（共 84 个测试）

---

## 构建与运行

系统要求：Windows 平台上的 **.NET 8 SDK**（`net8.0-windows`）。

```powershell
dotnet restore Langify.sln
dotnet build Langify.sln -c Release
dotnet test Langify.sln -c Release --no-build
```

运行应用程序：

```powershell
.\src\Langify.App\bin\Release\net8.0-windows\Langify.exe
```

初始化检查（冒烟测试 / smoke-test）：

```powershell
.\src\Langify.App\bin\Release\net8.0-windows\Langify.exe --smoke-test
```

---

## 使用 REA 进行逆向分析

在分析原始安装程序 `PuntoSwitcherSetup.exe`（版本 `4.5.0.583`）的过程中，使用了 **REA** 工具集（`morluto/rea`，`rea-agents@7.1.0`）：

- 对以下模块执行了 `inspect-artifact`、`inspect-pe-imports --detail complete`、`inspect-pe-load-config`、`inspect-native-exports`、`inspect-pe-resources` 与 `inspect-binary-hardening`：
  - `punto.exe`
  - `pshook.dll`
  - `pshook64.dll`
  - `ps64ldr.exe`
  - `diary.dll`
  - `diary.exe`
  - `layouts.exe`
  - `showdlg.exe`
- 分析了 Win32 API 导入表、钩子 DLL 导出函数、`preferences.xml` 配置结构、规则文件格式（`ps.dat` XOR `0xAA`、`triggers.dat`、`transliten.dat`、`translitru.dat`、`defaultconf.json`）以及所有设置对话框。
- `Langify` 的全部代码库、资源文件与规则均从零开始独立编写（clean-room），未复制任何专有二进制文件或媒体文件。
