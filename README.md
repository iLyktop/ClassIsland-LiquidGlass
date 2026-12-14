# 液态玻璃 (Liquid Glass) for ClassIsland 2.x

> 仿 iOS 液态玻璃效果的 ClassIsland 2.x 插件：实时折射灵动岛下方的桌面与窗口元素，下拉灵动岛拥有 Q 弹物理果冻效果，并支持背景亮度自适应文字颜色。

## 一键下载

👉 **[前往 Releases 下载最新版插件（.cipx）](https://github.com/iLyktop/ClassIsland-LiquidGlass/releases/latest)**

> 适用环境：Windows + ClassIsland 2.x

## 安装步骤

1. 点击上方链接进入 **Releases** 页面，下载最新的 `ClassIsland.LiquidGlassPlugin.cipx`。
2. 打开 **ClassIsland**，进入 **应用设置 → 插件**，点击右上角 **从本地安装** 并选择刚才下载的 `.cipx` 文件（或直接双击 `.cipx` 文件导入）。
3. 按提示 **重启 ClassIsland** 完成插件加载。

## 开启液态玻璃主题

1. 重启后打开 **应用设置 → 主题**。
2. 在主题列表中找到 **「Liquid Glass 液态玻璃」**，点击启用即可生效。
3. 如需微调玻璃透明度、折射强度、自适应字色或刷新帧率，可前往 **应用设置 → 液态玻璃** 进行个性化设置。

## 主要特性

- **实时液态玻璃折射**：基于 DXGI 硬件桌面复制实时折射灵动岛下方的窗口与 PPT 内容，支持一体岛与分体主界面。
- **Q 弹果冻交互**：鼠标下拉、悬停或点击灵动岛时触发物理弹簧形变与水波纹反馈。
- **背景亮度自适应文字**：自动识别岛下背景明暗，在纯白与深色界面间平滑切换深黑 / 亮白文字（覆盖课表、天气、倒计时与上课准备提醒浮层）。
- **完整兼容编辑主界面**：进入「编辑主界面」时自动退让玻璃层与文字覆盖，流畅调整课表与各类组件。

## 致谢与相关项目

- **[ClassIsland](https://github.com/ClassIsland/ClassIsland)**：一款适用于班级多媒体屏幕的课表信息显示软件，本插件基于 ClassIsland 2.x 开发。
- **[qmsdh/Liquid-Glass](https://github.com/qmsdh/Liquid-Glass)**：WebGL 液态玻璃效果项目，本插件的液态玻璃效果移植自该项目。

## 开发者与共创者

- **[@iLyktop](https://github.com/iLyktop)**（仓库管理者 / 核心开发）：插件整体架构、实时折射与核心功能实现
- **[@qmsdh](https://github.com/qmsdh)**（核心开发）：WebGL 液态玻璃底层效果原型设计
- **一个不愿意透露姓名的开发者**（共创开发者）：下拉灵动岛 Q 弹物理阻尼动效设计与交互实现


