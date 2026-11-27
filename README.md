# UACPass

把「每次开机都要点一遍 UAC」这件事去掉的 Windows 小工具。

单文件 138 KB，零第三方依赖，绿色免安装。写完配置就可以关掉——开机时由 Windows 自己把程序拉起来。

![主界面](design/shots/app-v5.png)

---

## 它能做什么

- **开机自启 + 管理员权限 + 不弹 UAC**：登录后自动以管理员身份拉起指定程序
- **点一下就静默提权**：不需要开着 UACPass 常驻
- **每项独立控制**：开机自启开关、最小化开关、管理员/普通权限、启动延迟、优先启动、已在运行则跳过
- **拖拽添加**：exe、快捷方式直接拖进窗口；也能从「正在运行的程序」里勾选
- **拖拽排序**：按住行首点阵上下拖
- **无配置文件**：数据只存在系统任务里，删掉程序目录不影响开机启动

---

## 原理

Windows 弹 UAC 只有一条路径：交互式启动带「需要管理员」清单的 exe → `CreateProcess` 返回
`ERROR_ELEVATION_REQUIRED` → shell 问 AppInfo 服务 → `consent.exe` 画框。

绕开它的办法是**换一个启动者**。任务计划程序用你的提权令牌直接 `CreateProcessAsUser`，
这条路不经过 AppInfo，所以不弹框，进程仍在你的桌面会话里。

```
UACPass.exe（普通权限，用完即关）
   └─ 点「应用配置」→ 弹一次 UAC → 为每个启动项写一条计划任务
                ↓
任务计划程序（Windows 自带，常驻）
   └─ \UACPass\App_<id>
        触发器：用户登录时（可设延迟）
        运行级别：HighestAvailable（管理员）/ LeastPrivilege（普通）
        动作：启动目标程序
                ↓
登录 → Windows 自己把每个程序拉起来 → 不弹 UAC，UACPass 不需要在场
```

**唯一需要授权的一次**：写计划任务必须有管理员权限。程序用 `--apply` 参数以 `runas`
启动自身完成这一次写入，之后不再需要任何授权。

### 为什么界面是普通权限

Windows 的 UIPI 不允许低完整性窗口向高完整性窗口拖放。如果 UACPass 以管理员运行，
从资源管理器拖文件进来会永远是禁止符。所以界面用 `asInvoker`，拖放正常，
真正需要提权的动作交给计划任务。

---

## 三十秒上手

1. 双击 `UACPass.exe`（界面不弹 UAC）
2. 拖入 exe / 快捷方式，或者点「从运行中的程序添加」
3. 点右下角 **「应用配置」** → 过 UAC → 关闭程序

之后每次登录，这些程序由 Windows 直接以管理员身份启动，全程无提示。

![进程选择器](design/shots/app-picker.png)

---

## 每项能调什么

行内两个开关：

| 开关 | 作用 |
|---|---|
| **开机自启** | 登录时是否自动启动 |
| **最小化** | 启动时是否最小化、不弹到前台 |

右键「⋯」菜单：

| 项 | 说明 |
|---|---|
| 优先启动（0 延迟 + 高优先级） | 任务的 `<Delay>` 归零、`<Priority>` 从 7 提到 4，比同批程序更早抢到资源 |
| 已在运行则跳过 | 该程序已经在跑就不再开第二份（按进程名判断） |
| 管理员 / 普通权限 | 对应任务的 `HighestAvailable` / `LeastPrivilege` |
| 启动延迟 | 0–600 秒，写进任务触发器的 `<Delay>` |
| 上移 / 下移 / 重命名 / 编辑参数 / 打开所在文件夹 / 移除 | — |

> **关于「隐藏到托盘」**：托盘图标是程序自己画的，Windows 没有把任意程序塞进托盘的通用手段。
> 支持托盘的程序（微信、Steam 等）最小化后会自己收进去；不支持的（Chrome、记事本）会挂在任务栏。

---

## 数据存在哪

| 内容 | 位置 |
|---|---|
| 启动项 | 系统任务计划程序 `\UACPass\App_<id>`，**没有配置文件** |
| 日志 | `文档\UACPass\logs\uacpass-YYYYMMDD.log` |

程序每次启动时扫描 `\UACPass\App_*` 任务反推出列表。所以：

- 删掉 `文档\UACPass` 整个目录，列表照样在
- 换台机器，任务不在，列表就是空
- 任务被外部改过，界面会如实反映，并显示「待应用」

---

## 完全卸载

1. 打开 UACPass → 设置 → 「清除所有任务」
2. 删掉 `UACPass.exe`
3. （可选）删掉 `文档\UACPass` 日志目录

没有注册表项、没有系统服务、没有 shell 扩展。

---

## 常见问题

**双击后没反应 / 看不到界面**
确认只保留一个 `UACPass.exe`，把旧版本（`UACPass.new.exe`、带 GUID 前缀的残留）删掉。

**点 X 后进程还留在后台**
旧版本的问题，现已修复：窗口关闭即退出进程。

**改了开关但开机没生效**
改完要点一次「应用配置」。顶部胶囊会显示「待应用（已同步 x / 需要 y）」。

**从资源管理器拖文件进来是禁止符**
确认跑的是最新版，且 `UACPass.exe` 是普通权限运行（任务管理器里不应带「管理员」标记）。
日志里应有 `拖放通道已放行`。

**某一项启动失败**
看 `文档\UACPass\logs\` 里的日志；也可以在 `taskschd.msc` 里右键任务 → 运行，看「上次运行结果」。

**任务里为什么显示 `UACPass.exe --spawn ...`**
最小化启动或「已在运行则跳过」需要一层中间进程来控制窗口状态和判重，`--spawn` 就是它，
启动完目标就立刻退出，不会常驻。

---

## 构建

需要两样东西（都不需要装 Visual Studio 或 .NET SDK）：

- Roslyn 编译器 `csc.exe`
- .NET Framework 4.8 引用程序集

```bash
bash build/build.sh                      # 正式版 -> dist/UACPass.exe
bash build/build.sh dev                  # 调试版（asInvoker，不提权，只看界面）
bash build/build.sh release UACPass.new.exe   # 另存，用于热替换
```

脚本默认从 `D:\AI Tools\roslyn` 取工具链，可以改 `build.sh` 顶部的路径。

产物是纯单文件：没有 `.config`、没有 `.pdb`、没有 DLL。

### 目录结构

```
UACPass/
├─ src/
│  ├─ Program.cs              入口：界面 / --apply / --spawn
│  ├─ Core/                   配置载荷、日志、计划任务、图标、快捷方式
│  ├─ Interop/                Win32 / Shell / UIPI 相关 P/Invoke
│  └─ UI/                     Fluent 主题、主窗口、行控件、进程选择器
├─ build/
│  ├─ app.manifest            界面用（asInvoker）
│  ├─ app.dev.manifest        调试用
│  ├─ build.sh                构建脚本
│  └─ make_icon.py            生成 app.ico
├─ design/
│  ├─ index.html              5 套界面方案对比
│  ├─ mockups/                5 套 HTML 原型
│  └─ shots/                  截图
└─ dist/UACPass.exe           成品
```

---

## 已知限制

- 任务指向 `UACPass.exe` 的绝对路径（最小化/判重模式）。移动 exe 后需要重新打开一次程序并重新应用
- 「优先启动」只能做到延迟归零 + 任务优先级提高，无法早于用户会话建立
- exe 没有数字签名，首次运行可能被 SmartScreen 提示
- 只在 Windows 11（26300）实测过，Windows 10 理论可用（依赖 .NET Framework 4.8）

---

## 界面方案

最初做了 5 套风格（Fluent 11 / Nebula Dark / Paper / Soft UI / Console），最终选了 A。
全部原型都保留在 [`design/index.html`](design/index.html)。

---

## License

[MIT](LICENSE)
