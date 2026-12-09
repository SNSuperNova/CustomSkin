# CustomSkin 自定义皮肤

CustomSkin 是一个面向 tModLoader 的泰拉瑞亚人物皮肤模组。你可以导入别人分享的 `.cskin`，也可以直接在游戏内制作自己的像素皮肤。皮肤替换角色的头部、躯干、前后手臂和腿部，沿用原版人物动画。

[下载最新版](https://github.com/SNSuperNova/CustomSkin/releases/latest) · [问题反馈](https://github.com/SNSuperNova/CustomSkin/issues) · [English](#english)

## 安装与使用

1. 从 [GitHub Releases](https://github.com/SNSuperNova/CustomSkin/releases) 下载 `.tmod` 附件，而不是源码压缩包。
2. 在 tModLoader 的模组管理页面打开模组文件夹，将文件放入 `Mods`。如果已有旧版，只保留一份 CustomSkin，然后启用并重载模组。
3. 进入世界后按 **K** 或在聊天栏输入 `/cskin` 打开「皮肤库」。可以导入 `.cskin`，也可以为当前角色选择已导入的皮肤。快捷键可在游戏设置中修改。

联机时，对方也需要安装并启用 CustomSkin。若其他玩家的皮肤未显示，可输入 `/cskinreload` 手动重新获取。

## 创作皮肤

- 在「创作工程」中新建项目，选用 **40×56 标准画布**或 **64×80 扩展画布**。扩展画布提供更多空间绘制长发、披风等细节；旧工程可以创建扩展副本，原稿保留。
- 游戏内画板支持按动画和部位绘制、静态 PNG 描图、横向序列帧导入，以及扩展工程的武器锚点校准。
- 导入序列帧前先选动画组和部位。PNG 高度等于单帧高度，宽度等于帧数 × 单帧宽度。例如 4 帧在标准画布是 **160×56**，在扩展画布是 **256×80**。
- 完成后可在「创作工程」中使用皮肤，或导出 `.cskin` 分享包。参考图和辅助线不会随分享包导出。

手绘贴图可参考[标准模板](Assets/Creator/README.txt)和[扩展模板](Assets/Creator/README-expanded.txt)。本模组面向原版比例的人形角色；完全替换人物绘制或变身机制的其他模组可能不兼容。

## 反馈

请在 [GitHub Issues](https://github.com/SNSuperNova/CustomSkin/issues) 附上 tModLoader 与 CustomSkin 版本、复现步骤和相关截图或日志。作者：疾风（Hayate）。QQ 讨论群：**1071097083**；邮箱：<853025871@qq.com>。

## English

CustomSkin is a tModLoader mod for creating, sharing, and wearing custom Terraria player skins. It replaces humanoid appearance layers while retaining Terraria's native animations.

Download the `.tmod` from the [latest release](https://github.com/SNSuperNova/CustomSkin/releases/latest), place it in the tModLoader `Mods` folder, and enable it. In a world, press **K** or type `/cskin` to open the Skin Library and import a `.cskin` file. If multiplayer skins are missing, try `/cskinreload`.

Use **Skin Projects** to draw a skin in-game with **40×56** standard or **64×80** expanded frames. The editor supports PNG references, horizontal sprite strips for the selected animation group and body part, and weapon anchor calibration for expanded projects. Export a finished skin as a `.cskin` package to share it. See the [expanded template](Assets/Creator/README-expanded.txt) for texture layout details.

Report issues on [GitHub](https://github.com/SNSuperNova/CustomSkin/issues) with your game and mod versions, reproduction steps, and relevant logs or screenshots.
