# Bing Keyboard · V 模式扩展（Flutter UI）

以 **Bing Keyboard 输入法** 为主体，保留 Bing 的界面、候选与整体输入体验不变；在此之上增加一个轻量的后台常驻扩展 `VModeHost.exe`（键盘钩子/IME 检测/功能逻辑）+ Flutter Windows UI `VModeUi.exe`（全部界面），在 **Bing 输入法中文模式** 下按 `v` 呼出一个类微信输入法 V 模式的浮动面板，提供计算、换算、剪贴板、常用语、语音、符号、AI 问答、隔空传送、设置等能力。

> 本扩展是独立外挂模块，不修改、不替换、不破解 Bing Keyboard 或微信输入法的任何文件与注册表项；退出扩展后 Bing 输入法完全不受影响。

---

## 一、快速开始

```powershell
# 在项目目录（本文件所在目录）下执行
.\build.ps1        # 编译 dist\VModeHost.exe，并把已构建好的 Flutter UI 产物一并收集到 dist\
.\install.ps1      # 按当前用户安装到 %LOCALAPPDATA%\BingKeyboardVMode 并启动（无需管理员权限）
.\uninstall.ps1    # 卸载（加 -KeepData 可保留配置与剪贴板历史）
```

> UI 使用 Flutter Windows 桌面端（`ui/`）。如果你修改了 UI，需要先构建 Flutter（仓库路径含中文时建议先 `subst V: ...` 映射到 ASCII 路径）：
> ```powershell
> $env:Path = "C:\Tools\flutter\bin;$env:Path"
> Set-Location V:\ui
> flutter build windows --release
> ```
> 然后回到仓库根目录执行 `.\build.ps1`，把 `VModeUi.exe` / `flutter_windows.dll` / `desktop_webview_window_plugin.dll` / `data\` 收集到 `dist\`。

安装脚本会：

1. 把 `dist\VModeHost.exe`、`VModeUi.exe`、Flutter 运行库和 `data\` 复制到 `%LOCALAPPDATA%\BingKeyboardVMode\`；
2. 写入开机自启 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 值 `BingKeyboardVMode` = `"<安装路径>\VModeHost.exe" --tray`；
3. 在开始菜单创建 `Bing V 模式设置` 快捷方式（等价于 `VModeHost.exe --settings`）；
4. 启动后台常驻进程并打印安装结果。
**验证环境**：Windows 11（build 26300），Bing Keyboard 1.0.0.20590（x64）。

---

## 二、使用方式

### 呼出 V 面板

1. 让 Bing Keyboard 成为当前输入法（`Win+空格` 切换），并处于 **中文模式**（任务栏输入指示为 `中`，鼠标悬停显示 `简体中文(中国大陆) / 中文输入法`）。
2. 在任意可输入文本的窗口按 `v`，V 面板出现在光标附近（不抢焦点，可继续打字）。
3. 直接继续输入或选择即可。
4. 只有在“没有正在拼写拼音”时，开头的 `v` 才会呼出 V 面板；如果已经在拼写拼音，`v` 会照常交给 Bing 当 `ü` 使用（例如 `lvse` 打“绿色”、`nv` 打“女”），不会弹出面板。

与微信输入法实测行为一致：

| 按键 | 行为 |
| --- | --- |
| `v` | 打开 V 菜单（1 计算、2 剪贴板、3 常用语、4 语音输入、5 表情符号、6 AI 助手、7 隔空传送、8 设置） |
| `v1` | 直接进入 **计算 / 换算** 面板 |
| `v2` | 直接进入 **剪贴板** 列表 |
| `v3` | 直接进入 **常用语** 列表 |
| `v5` | 直接进入 **符号** 面板 |
| `v` + 字母/数字/运算符（如 `v12+3*4`、`v100usd to cny`、`v11m`） | 直接进入计算面板并带上初始表达式 |
| 面板内 `↑↓←→` | 移动选择 |
| `Enter` | 上屏当前选中的结果并关闭面板 |
| `Esc` / `Backspace`（输入为空时）| 返回上一级 / 关闭 |
| `Tab` / `Shift+Tab`（符号页）| 切换符号分类 |
| `1`-`9`（符号页）| 快速输入该页第 1-9 个符号 |
| 鼠标单击 | 选中并上屏（菜单页）/ 发送（常用语）/ 输入（符号） |
| `Ctrl/Alt/Win` 组合键、点击面板外、切换前台窗口 | 自动关闭面板并放行按键 |

**不拦截的情况**：Bing 英文模式下按 `v` 直接上屏字母 `v`；其他输入法（微信输入法、微软拼音等）激活时完全不响应；在桌面/任务栏/开始菜单搜索框/任务管理器/本扩展自身窗口中不响应。

> 实现细节：扩展只吞掉 Bing 中文模式下被面板消费的按键；上屏时通过剪贴板 + `Ctrl+V` 粘贴（避免中文输入法把注入的 ASCII 字符当作拼音组合），约 2 秒后自动恢复原剪贴板内容（仅当剪贴板仍是本次上屏的内容时）。

### 1. 计算 / 换算（`v1` 或 `v`+表达式）

面板顶部为表达式输入框，下方为实时候选列表；`Enter` 上屏选中项。

**四则与函数**

- 运算符：`+ - * / ^ % !`（`%` 既可作取模 `10%3`，也可作百分比 `100+20%`、`20% of 150`）、括号、隐式乘法 `2(3+4)`、`2pi`
- 函数（三角函数使用角度）：`sin cos tan asin acos atan sqrt cbrt abs ln log log2 log10 exp floor ceil round sign pow max min hypot fact`
- 常量：`pi e tau phi`
- 进制前缀：`0x` 十六进制、`0b` 二进制、`0o` 八进制；`255 to hex/bin/oct/dec` 进制转换
- 金额：结果附带人民币大写（如 `壹拾肆元整`）与中文读法（如 `一十四`）

**单位 / 货币换算**（`to` / `in` / `as` / `→` / `->` / `转` / `换算成` / `换成` / `等于` 均可连接）

- 货币：`100usd to cny`、`100美元换人民币`、`50eur in 人民币`（本地参考汇率，可在设置中修改）
- 长度/面积/体积/质量/速度/时间/数据/压强/能量/功率/角度等：`1m to cm`、`1kg to 斤`、`1gb to mb`、`60km/h to m/s`、`1acre to 平方米`
- 温度：`100c to f`、`32f to c`、`0c to k`
- 只输入数量（如 `1m`、`100usd`、`10kg`）时给出默认目标单位与常用换算候选

**日期时间**

- 日期差：`2026-12-31-2026-12-18` → `13 天`（附按周/按小时/含首尾候选）
- 日期加减：`2026-12-18 + 100` → `2027-03-28`
- `today` / `now` 查看今天日期、当前时间

### 2. 剪贴板（`v2`）

- 自动记录最近复制的文本（去重，最多 50 条，持久化到 `clipboard.json`，重启后保留）。
- 启动时以及每次打开剪贴板页时，自动导入 **Windows 系统剪贴板历史（`Win+V`）** 中已保存的全部文本记录（含已固定项），按原时间倒序合并去重；数据位于 `%LOCALAPPDATA%\Microsoft\Windows\Clipboard`，使用当前用户凭据解密（DPAPI-NG），不联网、不上传。
- `↑↓` 选择，`Enter` 上屏；`Delete` 删除选中项（仅删除 V 模式列表中的记录，不影响系统剪贴板历史）。
- 通过 `Ctrl+C` 等复制后自动更新。

### 3. 常用语（`v3`）

- 预置若干常用回复，可在设置中按行编辑。
- 面板显示序号、首行内容与字数；`Enter` / 单击上屏。

### 4. 语音输入

向系统发送 `Win+H` 调起 Windows 语音输入（Windows 11 自带）。需要系统已启用语音输入并授予麦克风权限。

### 5. 表情符号（`v5`）

打开 Windows 系统原生的表情/符号面板（`Win + .`），使用系统自带的符号、Emoji、颜文字等列表。

### 6. AI 问答（`v6`）

在 V 菜单选择 **6 AI助手** 会打开扩展自带的 AI 问答窗口（Flutter UI，由 `VModeHost.exe` 启动并通过本地 TCP 通信，深色界面），刚开始有三个入口按钮：

| 入口 | 说明 |
| --- | --- |
| **OpenRouter** | 使用 OpenRouter 的 API Key（在 `https://openrouter.ai/settings/keys` 创建）。接口固定为 `https://openrouter.ai/api/v1/chat/completions`，默认模型 `openai/gpt-4o-mini`，可改成 OpenRouter 上的其他模型 ID（如 `anthropic/claude-sonnet-4`、`google/gemini-2.5-flash`）。 |
| **自定义网址** | 任意兼容 OpenAI Chat Completions 的接口。填写接口地址（如 `https://api.openai.com/v1`，程序会自动补上 `/chat/completions`；也可直接填完整地址）、API Key 与模型名。Key 可留空，用于本地 Ollama 等无需鉴权的服务。 |
| **豆包网页版** | 无需 Key，在 AI 问答窗口内直接嵌入打开豆包网页版（WebView2，相当于内置 iframe），可在窗口内直接登录、提问；顶部有“刷新”“返回”按钮。 |

- 豆包页面通过 Microsoft Edge WebView2 控件内嵌在窗口下半部分，登录状态与 Cookie 保存在 `%LOCALAPPDATA%\BingKeyboardVMode\WebView2\`。Windows 11 一般已自带 WebView2 Runtime；若确实缺少运行时或页面加载失败，窗口内会显示原因并提供“用默认浏览器打开豆包”的链接作为兜底。
- AI 问答窗口是工具窗口，**不会在任务栏或 Alt+Tab 中显示图标**；窗口关闭后再次按 `v6` 重新打开，窗口已打开时再按 `v6` 会把它切到前台。
- 选择前两项后进入填写页，填好 Key（以及网址/模型）点击“开始对话”；设置会立即保存到本机 `config.json` 的 `Ai` 字段，下次打开自动回填。接口地址、Key、模型输入框已关闭输入法组字，避免中文输入法把网址或 Key 变成拼音/汉字。
- 对话页：输入问题后 `Enter` 发送，`Shift+Enter` 换行，也可点击“发送”；回答显示在滚动区域，支持多轮上下文（保留最近 16 条消息）；“新对话”清空上下文，“切换”返回三个入口。
- 使用 Bing 中文输入法打字时，`Enter` 会先让输入法把拼音上屏，再按一次 `Enter` 才会发送（与常见聊天输入框一致）。
- 请求在后台线程执行（超时 90 秒），失败时在对话区以“错误”显示原因（如 Key 无效、额度不足、无法连接、模型不存在），不会卡住界面。
- API Key 仅保存在本机 `config.json` 中（明文），不会写入日志；请勿把该文件分享给他人。

### 7. 隔空传送

- 电脑端在 V 面板中查看网址（形如 `http://<局域网IP>:19527/`）与当前剪贴板内容，按 `Enter` 或点击地址框复制网址。
- 手机连接同一 Wi-Fi 后用浏览器打开该网址即可看到电脑当前剪贴板文本；`/text` 返回纯文本，方便脚本取用。
- 首次启动监听时 Windows 防火墙可能弹出提示，请允许“专用网络”。
- 传输内容为明文 HTTP，仅限可信局域网使用。

### 8. 设置

- 扩展**不显示托盘图标**（通知区域里没有图标），后台静默常驻。
- 打开设置：V 面板按 `8`，或开始菜单“Bing V 模式设置”，或运行 `VModeHost.exe --settings`（会唤起已运行实例的设置窗口）。
- 退出扩展：设置窗口左下角的“退出扩展”链接。
- 设置项：启用 V 模式、开机自动启动、人民币大写/中文读法开关、完整算式与辅助候选开关、自定义汇率（`USD=7.20` 每行一条，表示 1 美元 = 7.20 人民币）、常用语（每行一条）。
- 数据目录 `%LOCALAPPDATA%\BingKeyboardVMode\`：`config.json`（配置）、`clipboard.json`（剪贴板历史）、`host.log`（仅 `--debug` 时写入）。

### 9. 命令执行（在计算页）

在 **1 计算** 页面中，输入框下方有两个选项：**PowerShell** / **CMD**。

- 默认是普通计算/换算模式。
- 点击 **PowerShell** 或 **CMD** 后，输入命令按 `Enter` 执行，输出会显示在面板列表中（含退出码）。
- 再次点击已选中的选项可切回普通计算模式。
- 命令在本机当前用户环境执行，请谨慎运行。

---

## 三、命令行参数

| 参数 | 说明 |
| --- | --- |
| `--tray` | 安装脚本与开机自启使用的后台常驻启动方式（不显示托盘图标） |
| `--settings` | 启动后打开设置窗口；若已有实例在运行则唤起其设置窗口 |
| `--debug` | 把调试日志写入 `%LOCALAPPDATA%\BingKeyboardVMode\host.log` |
| `--accept-injected` | **仅用于自动化测试**：接受测试工具注入的按键（仍忽略本程序自身注入的按键） |

程序为单实例（互斥体 `Local\BingKeyboardVModeHostMutex`）。

---

## 四、目录结构

```
build.ps1          编译脚本（csc.exe /codepage:65001 /platform:x64）
install.ps1        按用户安装并启动
uninstall.ps1      卸载
README.md          本说明
src\
  VModeHost.cs     入口、低级键盘钩子、提交文本、语音/AI/命令窗口唤起、设置唤起
  PanelForm.cs     V 面板（无焦点自绘窗体）与键鼠交互、光标定位
  AiForm.cs        AI 问答窗口（三个入口、Key/网址填写、对话界面、WebView2 内嵌豆包）
  AiClient.cs      OpenAI 兼容 Chat Completions HTTP 客户端（OpenRouter / 自定义网址）
  CmdForm.cs       内嵌命令执行窗口（PowerShell / CMD）
  Engine.cs        表达式解析求值、单位/货币/温度换算、日期、人民币大写
  Features.cs      剪贴板历史（含 Windows 剪贴板历史导入）、符号库、隔空传送 HTTP 服务
  SettingsForm.cs  设置窗口与开机自启管理
  Config.cs        配置模型、路径、JSON 读写、日志
  ImeWatcher.cs    UIAutomation 轮询任务栏输入指示，识别 Bing/中文模式
lib\webview2\      WebView2 SDK（Microsoft.Web.WebView2.Core/WinForms、WebView2Loader x64）
dist\VModeHost.exe 编译产物（同目录附带 WebView2 的 3 个 DLL）
```

---

## 五、技术原理

- **主体保留**：Bing Keyboard 输入法本体与界面不做任何改动，按键与候选仍由 Bing 处理。
- **触发检测**：后台线程用 UIAutomation 读取任务栏 `SystemTray.NormalButton`，输入法按钮第二行为 `中文输入法` 即判定为 Bing；按 `v` 时再通过 `ImmGetDefaultIMEWnd` + `WM_IME_CONTROL / IMC_GETCONVERSIONMODE` 实时读取当前窗口的 `IME_CMODE_NATIVE` 位判断中文/英文模式，无任务栏刷新延迟。
- **键盘钩子**：`WH_KEYBOARD_LL` 低级钩子。仅当 Bing 为当前输入法、窗口处于中文模式且不在排除列表中时拦截 `v`；面板打开期间由面板消费按键；忽略 `LLKHF_INJECTED` 注入事件，避免干扰自动化工具与自身回放。
- **面板**：`WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` 的无焦点 WinForms 窗体（`ShowWithoutActivation`），自绘深色圆角卡片界面，GDI+ 双缓冲绘制；通过 `GetGUIThreadInfo` + `GetCaretPos` 获取插入符位置，失败时回退 UIA TextPattern 光标矩形，再回退鼠标位置，自动上下/左右避让屏幕边缘。
- **上屏**：写入剪贴板后 `SendInput(Ctrl+V)`，随后恢复原剪贴板（仅当剪贴板仍为本次写入的内容时），兼容 Bing 中文模式下的粘贴。
- **AI 问答**：`AiForm` 为深色 WinForms 工具窗口（`ShowInTaskbar=false` + `WS_EX_TOOLWINDOW`，不出现在任务栏/Alt+Tab），`AiClient` 向 OpenAI 兼容的 `/chat/completions` 发送 `Authorization: Bearer <Key>` 请求并用 `JavaScriptSerializer` 解析 `choices[0].message.content`；打开时通过 `AttachThreadInput` + `SetWindowPos` 临时置顶确保窗口来到前台。豆包入口用 `Microsoft.Web.WebView2.WinForms.WebView2` 控件内嵌加载 `https://www.doubao.com/`（用户数据目录 `…\BingKeyboardVMode\WebView2`），新窗口请求改为在当前控件内导航。

---

## 六、已知限制

1. **管理员窗口**：以管理员身份运行的窗口（如任务管理器、提权终端）不会把按键送给非提权钩子，因此其中无法触发 V 面板；如需在这些窗口使用，请以管理员身份运行 `VModeHost.exe`（此时普通窗口仍可用）。
2. **语音输入** 调起的是 Windows 自带的 `Win+H`，不是微信输入法自带的离线语音引擎。
3. **AI 问答** 的内置对话界面支持 OpenRouter 与任意 OpenAI Chat Completions 兼容接口，不支持 Anthropic/Google 原生协议，也不做逐字流式输出（一次返回完整回答）；豆包入口通过 WebView2 内嵌网页版，依赖系统已安装 Microsoft Edge WebView2 Runtime（缺失时提供改用默认浏览器的链接），登录/验证码等流程受豆包网页本身限制。API Key 以明文保存在本机 `config.json`。
4. **隔空传送** 是基于局域网 HTTP 的文本共享实现（查看电脑剪贴板文本），与微信输入法的手机 App 互传生态不同；无加密，仅限可信局域网。
5. **汇率** 为内置参考值（如 USD=7.20），不联网实时更新，可在设置中自行修改。
6. **函数/换算** 覆盖常用数学、单位、货币、日期场景，不等同于微信输入法完整的计算知识库。
7. 上屏依赖目标窗口支持 `Ctrl+V` 粘贴文本（绝大多数编辑框、浏览器、聊天窗口均支持）。
8. 本扩展针对 Bing Keyboard 1.0.0.20590（x64）与 Windows 11 中文环境开发与测试。
