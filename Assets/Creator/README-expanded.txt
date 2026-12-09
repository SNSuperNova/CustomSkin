CustomSkin 64×80 扩展工程 / Expanded project

每帧 64×80。头部与腿部各 1×20 格（64×1600），身体 9×4 格（576×320）。
原 40×56 格位于扩展格内 (12,12)，站立地面线为 Y=64。保持右朝向和透明背景。
角色帧顺序和部件索引沿用标准模板。导入横向序列帧时，每帧必须为 64×80。
辅助线、参考图和 guides 不会被导出。扩展皮肤需支持该格式的新版 CustomSkin。
在画板用剑图标校准握点。挥砍类武器共用「身体动作」握点，其余通过原版持物层绘制的武器共用「武器手臂」握点。偏移按帧保存并随皮肤导出。

Each frame is 64×80. Head and legs have 1×20 cells (64×1600); body has 9×4 (576×320).
The original 40×56 cell starts at (12,12); the standing ground line is at Y=64.
Keep the original frame order, draw facing right, and use a transparent background.
Import horizontal sequences with a 64×80 cell per frame. Guides and references are not exported.
Expanded skins require a compatible version of CustomSkin.
Use the sword button to calibrate grips. Swing weapons share Body Actions offsets; other weapons drawn by the vanilla held-item layer share Weapon Arms offsets. Offsets are saved per frame and exported with the skin.
