# 📶 HFUTCampusNet

<p align="center">
  <img src="https://img.shields.io/badge/Version-v3.2.0-brightgreen.svg?style=flat-square" alt="Version">
  <img src="https://img.shields.io/badge/Platform-macOS%2012%2B%20(Liquid%20Glass)%20%7C%20Windows-blue.svg?style=flat-square" alt="Platform">
  <img src="https://img.shields.io/badge/Language-Swift%20%7C%20SwiftUI%20%7C%20AppKit-orange.svg?style=flat-square" alt="Language">
  <img src="https://img.shields.io/badge/License-MIT-green.svg?style=flat-square" alt="License">
  <img src="https://img.shields.io/badge/HFUT-合肥工业大学三校区-red.svg?style=flat-square" alt="HFUT">
</p>

> 💡 **提示**：校园网与宿舍电费模块目前在**宣城校区**完整验证有效，合肥校区（屯溪路 / 翡翠湖）可自测；教务周课表、成绩排考、培养方案与空教室查询支持**宣城、翡翠湖、屯溪路三校区**。

专为合肥工业大学（HFUT）学子打造的原生 **macOS 3.0 液态玻璃 (Liquid Glass) 控制台** 与 **极简状态栏效率伴侣**。集 **Dr.COM 校园网无感自动重连**、**单日/月度流量限额与在线终端强制下线**、**宿舍电费监控与续航预测**、**校园一卡通账单分析与导出**、**EHALL 综合画像**、**教务课表 / 成绩排名 / 排考校历 / 培养方案**、**三校区空教室与三栏智能自习推荐**、**图书馆借阅与馆藏检索**、**全服务连接诊断** 与 **分步新手引导** 于一体。

---

## 📸 界面预览（v3.2.0）

### 1. 主控制台总览与极简状态栏
全新原生 SwiftUI `NavigationSplitView` + Liquid Glass 主控制台，**近期排考提醒**与**今日课表安排**置顶呈现，Hero 区域实时显示 **CAS 统一认证有效性** 与校园网状态，支持根据在线状态自动切换**「一键登录校园网」/「登出校园网」**；网速休眠时自动隐藏 `0B/s` 数值。

全部配置、刷新频率、外观模式、自服务授权与关于信息已迁入主控制台，顶部状态栏菜单精简为清爽直达布局，并新增**校园网本月免费流量与 AI4S 今日 Token 双配额监测卡片**。

| 主控制台总览 | 极简状态栏菜单 |
| :---: | :---: |
| <img src="docs/screenshots/console-dashboard.jpg" width="600" alt="主控制台总览"> | <img src="docs/screenshots/menubar-main.jpg" width="240" alt="极简状态栏菜单"> |

### 2. 用量统计：校园网 · 宿舍电费 · 校园一卡通
顶部工具栏按子标签动态切换专属操作（连接诊断、登录/登出网关、导出 CSV / 对账单、刷新），内置单日 30 GB / 月度 200 GB 限额进度、近 10 日趋势图、在线终端强制下线以及一卡通餐段分布分析：

| 校园网流量与限额 | 宿舍电费与日均消耗 |
| :---: | :---: |
| <img src="docs/screenshots/stats-network.jpg" width="440" alt="校园网流量统计"> | <img src="docs/screenshots/stats-electricity.jpg" width="440" alt="宿舍电费统计"> |

<p align="center">
  <img src="docs/screenshots/stats-campus-card.jpg" width="760" alt="校园一卡通消费分析">
</p>

### 3. 课程表与综合画像
- **连续时间轴周课表**：支持周次切换、一键回到本周、当前时间红线指示与 `.ics` 日历导出；
- **EHALL 综合画像**：独立完成 EHALL OAuth 授权，纵向呈现餐饮消费、学业成就与综合素养，支持导出 JSON 数据。

| 连续时间轴周课表 | EHALL 综合画像 |
| :---: | :---: |
| <img src="docs/screenshots/course-schedule.jpg" width="440" alt="课程表"> | <img src="docs/screenshots/student-portrait.jpg" width="440" alt="综合画像"> |

### 4. 教务学业：成绩 GPA · 考试校历 · 培养方案
统一收拢成绩单与**历年专业排名自适应卡片**（当前学年高亮）、学期校历进度与结课考试周预测（支持 `.ics` 导出）、可折叠的培养方案毕业学分树以及课程教材评教状态：

| 成绩与历年专业排名 | 考试校历与结课预测 |
| :---: | :---: |
| <img src="docs/screenshots/academic-grades.jpg" width="440" alt="成绩与历年专业排名"> | <img src="docs/screenshots/academic-exams.jpg" width="440" alt="考试校历"> |

<p align="center">
  <img src="docs/screenshots/academic-program.jpg" width="760" alt="培养方案完成进度">
</p>

### 5. 空教室查询与三栏智能自习推荐
支持 **宣城、翡翠湖、屯溪路三校区** 全教学楼查询，宣城校区「常用楼」默认聚焦**敬亭学堂**与**新安学堂**（其余实验楼/场馆收纳至「其他楼栋」菜单）；顶部提供三栏智能推荐：
- **当前自习室与冲突附近换座**：设定当前自习教室后，有课/占用前优先推荐同楼层隔壁空教室一键切换；
- **今日全天无课推荐**：推荐 `08:00 - 22:00` 全天无排课教室，一坐一整天无需搬动；
- **明日全天无课搬书推荐**：提前判断当前自习室次日是否继续全空，支持一键预约/取消明日留座教室。

<p align="center">
  <img src="docs/screenshots/empty-classroom.jpg" width="840" alt="空教室查询与三栏智能推荐">
</p>

### 6. 图书馆借阅与馆藏检索
「我的借阅」与「馆藏检索」分栏呈现，支持按三校区筛选纸质馆藏、查看索书号与在馆状态，以及一键收藏、加入书架和预约：

<p align="center">
  <img src="docs/screenshots/library-search.jpg" width="840" alt="图书馆馆藏检索">
</p>

### 7. AI4S 科研模型平台
统一接入合工大 AI4S 科研模型平台，支持 **API Key 管理**（按推理 / 管理 / MCP 分类筛选、一键复制、接入工具、监控与编辑）、**模型广场**、**近 30 天用量与日配额监测**（支持一键跳转提交调额申请）以及**试验场**：

<p align="center">
  <img src="docs/screenshots/ai4s-models.jpg" width="840" alt="AI4S 科研模型平台">
</p>

### 8. macOS 原生系统通知与弹窗提醒
关键状态变化通过 macOS 通知中心静默触达，重要变动支持原生弹窗直达详情：

| 系统通知中心推送 | 新考试安排原生弹窗 |
| :---: | :---: |
| <img src="docs/screenshots/notifications.jpg" width="380" alt="macOS 系统通知推送"> | <img src="docs/screenshots/exam-alert.jpg" width="340" alt="新考试安排原生弹窗"> |

---

## 🌟 v3.0.0 核心特性

- ✨ **原生 Liquid Glass 主控制台**：
  - 采用 macOS 原生 `NavigationSplitView` 与液态玻璃组件（兼容 macOS 12–27，旧系统自动回退为 `ultraThinMaterial`）；
  - 右上角工具栏按当前模块与子标签动态定制（连接诊断、云同步、刷新、导出、官网直达、状态刷新、新手引导等），移除低频桌面悬浮窗按钮。
- 🧭 **苹果风分步新手引导**：
  - 首次启动且未配置账号时自动弹出 6 步向导（欢迎 → 校园网网关 → CAS 统一认证 → 宿舍电费与校区 → 个性化偏好 → 完成摘要），支持测试登录与查询电费；也可在偏好设置中随时重新打开。
- 🩺 **全服务连接诊断与实时登录校验（`⇧⌘D`）**：
  - 覆盖全部 9 项校园服务（校园网网关、自服务、CAS、汇信一卡通/电费、EAMS 教务、教务移动接口、一表通、EHALL、图书馆）；
  - 向 CAS 发起真实服务票据校验，精准区分「有效 / 已失效 / 未登录 / 不可达」，提供延迟测速、HTTP 状态码、单行重试、一键快捷修复与脱敏诊断报告复制。
- 📤 **统一数据导出（`⇧⌘E`）**：
  - 支持导出校园网流量记录 (CSV)、宿舍用电记录 (CSV)、一卡通账单（兼容微信对账单 CSV / JSON）、课程表与考试安排 (`.ics` 日历文件，含 `Asia/Shanghai` 时区)、成绩单 (CSV) 与综合画像 (JSON)。
- 📶 **校园网无感自动重连与在线终端管理**：
  - 基于 `NWPathMonitor` 与睡眠唤醒监听，自动完成 `172.18.3.3` 认证；
  - 用量统计中支持查看在线终端明细并一键**强制下线**（带二次确认）；总览与工具栏随登录态自动切换「一键登录校园网」/「登出校园网」。
- 🏫 **三校区空教室与智能自习伴侣**：
  - 精简时间条标签（去除了 `课程：` / `考试：` 前缀，直接用蓝/红/橙色区分），支持全天无课/余下无课/当前空闲/占用过滤、放学食堂人流估算与完整教室学期课表窗口。
- 📚 **教务学业一站式面板**：
  - 同步全学期课表、成绩单与历年专业排名卡片、排考倒计时与结课考试周预测、培养方案毕业学分进度树、教材与评教状态。
- ⚡ **宿舍电费、一卡通与 EHALL 画像**：
  - 慧新易校实时电费/度数与近 7 日均耗续航测算；一卡通分批同步合并历史流水与餐段分析；独立 EHALL OAuth 消费/学业/综合素养画像。
- 🍃 **极简状态栏与超低功耗**：
  - 状态栏菜单精简为 8 行直达布局，全部配置集中于主控制台；内置智能省电模式，电池供电时自动降频并休眠网速采样。

---

## 🚀 下载与安装

### 方式一：直接下载开箱即用（推荐）

前往 [Releases 页面](../../releases) 下载对应平台的压缩包：

- **macOS**：下载 `HFUTCampusNet-macOS.zip`，解压后将 `HFUTCampusNet.app` 拖入 **「访达 → 应用程序 (Applications)」**，双击打开。
- **Windows x64**：下载 `HFUTCampusNet-Windows-x64.zip`，解压后运行 `HFUTCampusNet.exe`。轻量版 `HFUTCampusNet-Lightweight.exe` 需要预先安装 .NET 8 Desktop Runtime。

> 💡 **首次打开提示“未知开发者”或“无法验证”？**
> 因开源软件未购买苹果商业公证证书，首次打开只需操作一次：
> - **方式 1**：在 macOS **「系统设置」→「隐私与安全性」**，滑到下方点击 **「仍要打开」**。
> - **方式 2**：按住键盘 `Control` 键，右键点击应用选择 **「打开」**。
>
> **设置开机自启动**：在 macOS **「系统设置」→「通用」→「登录项」** 中添加 `HFUTCampusNet`。

---

### 方式二：从源码本地构建

本项目无任何第三方依赖，安装 Xcode Command Line Tools 后即可编译：

```bash
# 1. 克隆代码仓库
git clone https://github.com/Junpgle/HFUTCampusNet.git
cd HFUTCampusNet

# 2. 编译发布包（通用架构 arm64 + x86_64）
bash build.sh

# 或仅编译 Apple Silicon 预览包（更快）
BUILD_ARCH=arm64 bash build.sh

# 3. 运行应用程序（可加 --args --show-onboarding 直接预览新手引导）
open HFUTCampusNet.app
```

---

## 🛠️ 便携命令行工具 (CLI)

仓库附带独立轻量的 Python CLI 脚本 `cli/monitor.py`，支持终端查询或作为 **SwiftBar / xbar** 插件使用：

```bash
# 查看当前 172.18.3.3 在线认证状态（学号、IP、已用流量、余额、在线时长）
python3 cli/monitor.py --status

# 一键认证登录校园网
python3 cli/monitor.py --login

# 一键注销当前设备
python3 cli/monitor.py --logout

# 设置校园网账号与密码
python3 cli/monitor.py --set-portal <学号> <密码>

# 持续测速监控
python3 cli/monitor.py --speed
```

---

## 校外访问与 WebVPN

在 **偏好设置 → 校外访问 · WebVPN** 中登录，或先完成应用内统一身份认证（CAS）。课表、成绩、电费、校园卡、空教室、图书馆及学生画像查询优先直连，连接超时、域名解析失败或收到 HTTP 408、502、503、504 时，会尝试复用 CAS 会话，通过学校 WebVPN 重试一次。预约、收藏和提交密码等操作不会自动重发。

macOS 版 AI4S 在校外使用 WebVPN 访问模型、用量、配额和流式对话。校外首次连接可点击「自动换票连接」。如需验证码或目标服务另行授权，请在应用内登录 WebVPN，再通过常用服务打开目标网页，完成后返回刷新。学校是否开放目标资源、能否转发流式响应，取决于网关配置和账号权限。

转换框支持输入完整的 HTTP、HTTPS 地址或工大 WebVPN 链接。应用内登录窗口使用独立会话，系统浏览器登录状态不会自动共享。点击「清除会话」可清理应用内 WebVPN 会话，已有 CAS 登录仍可用于后续自动认证。

### 在本机第三方工具中使用 AI4S（macOS）

在「AI4S 模型」中开启「WebVPN 本地代理」，登录 WebVPN，复制卡片里的 Base URL。也可以在「接入外部工具与 SDK」中选择「WebVPN 本地代理」，复制对应工具的配置。第三方客户端填写自己的 AI4S API Key。请保持应用运行，确认代理已启动后再发送请求。

代理仅监听 `127.0.0.1:18761`，地址包含本机随机路径，请勿公开。代理仅转发到学校 WebVPN 下的 AI4S 推理服务，不向客户端提供 WebVPN Cookie。关闭开关会停止监听并中断当前请求。下次启动时恢复开关状态。

支持模型列表、对话补全、Responses、Messages、向量和重排等接口的 JSON 请求与 SSE 响应，实际可用接口由学校提供。请求体上限 16 MiB，需要 Content-Length。不支持浏览器跨域调用、远程服务器、任意网址代理或客户端分块上传。

## ❓ 常见问题 (FAQ)

1. **为什么提示“未连接校园网络 Wi-Fi”？**
   - 校园网网关登录和本地网络状态检测需要实际连接学校 Wi-Fi 或宿舍有线网。通过 WebVPN 查询校内服务不会改变本机网络状态。
2. **如何排查某个服务连不上或登录失效？**
   - 在主控制台任意界面按 `⇧⌘D` 或点击右上角听诊器图标打开**服务连接诊断**，即可查看每项服务的 HTTP 状态、延迟与一键修复入口。
3. **空教室查询为什么首次刷新需要约 10 秒？**
   - 需汇总所选校区主力教学楼「今天」和「明天」的全部排课、考试与借用数据。同步完成后会本地缓存，后续筛选均为毫秒级响应。
4. **账号密码存储安全吗？**
   - 账号配置保存在本机。使用 WebVPN 时，服务请求及其认证信息经学校 WebVPN 网关转发。

---

## 🤝 参与贡献

欢迎提交 Issue 反馈问题或提出改进想法！如果你改进了功能或优化了界面，欢迎提交 Pull Request。

---

## 🙏 特别鸣谢 (Acknowledgements)

本项目在开发过程中参考并借鉴了工大开源社区及优秀开源项目的思路与实践：

- **[Chiu-xaH/HFUT-Schedule](https://github.com/Chiu-xaH/HFUT-Schedule)**（聚在工大）：为教务系统、统一身份认证 CAS、慧新易校生活服务平台与一卡通等协议流程提供重要参考。
- **[elonzh/hfut](https://github.com/elonzh/hfut)**：为合肥 / 宣城双校区教务系统 (EAMS) 接口封装与会话维持机制提供重要思路。
- **[drcom-generic](https://github.com/drcom-generic/drcom-generic)** & 相关开源项目（如 **[HowardZorn/HFUT-DrCOM](https://github.com/HowardZorn/HFUT-DrCOM)**、**[SocialYjj/hfut-network-auto-login](https://github.com/SocialYjj/hfut-network-auto-login)**）：为合工大 Dr.COM 网关认证（`172.18.3.3`）、掉线检测与自动重连逻辑提供重要参考。

---

## 📄 开源许可证

本项目基于 [MIT License](LICENSE) 协议开源。
