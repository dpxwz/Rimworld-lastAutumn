# 最后的秋天 · RimWorld 1.7

启用 Cutscene Framework 和本 Mod 后，在新游戏的「剧本编辑器 → 添加部件」里选择「启用最后的秋天」。这个部件可以添加到任意玩家阵营的剧本。开局会在初始地图中央尝试放置能量塔基座。若中央的地形或其他开局物件占用所需位置，则使用离中央最近的可施工位置。

选中能量塔，点击升级，殖民者便会按原版建造流程运料和施工。可以从塔上重新选中升级蓝图或框架以查看进度或取消。施工完成会在原位置切换塔的外观、产出配置和当前章节。塔的占地为 7 × 7，当前保护核心塔免受伤害及拆除，材料和工时均为占位数值。

五章各有一段占位过场。开局进入第 1 章，以及施工完工或用 DEV 按钮升级时，镜头会移向能量塔并显示章节标题。过场可以按 Esc 跳过。

在「最后的秋天」研究页完成「基础供暖设施」后，可在「建筑 → 温度」建造基础暖气片和供暖管道。完成「进阶供暖设施」和「蒸汽枢纽」可分别解锁高级暖气片和蒸汽枢纽。可从能量塔或蒸汽枢纽沿四邻格铺管，再接到暖气片的占地或边缘。两种管道可以混接，地下管道完工后透明，施工时仍有蓝图。挂壁暖气片的安装侧需要贴墙。

建造供暖设施或使用「建筑 → 温度 → 拆除供暖管道」时，地图会显示地面和地下管线，黄色标记表示设备接点。也可以在选中已建成的供暖设施后手动开关「供暖管网」。选中管道或热源可查看所属管网的管道数、用热设备数和总供热量。

暖气片用热量替代电力，沿用原版加热器的室内升温、目标温度和高温效率规则。同一管网内的热源产出相加，供热不足时，热量按需求比例分配给正在请求热量的设备。塔的热量产出随阶段变化，其占位数值在 `1.7/Defs/Chapters.xml`，供暖建筑的占位数值在 `1.7/Defs/HeatingBuildings.xml`。

在「最后的秋天」研究页依次完成「基础采煤」「高效采煤」「自动化采煤」，可以在「建筑 → 生产」建造对应的煤矿钻井。三种钻井都可以在没有矿脉的位置采煤。在「工作」面板的「煤矿钻井」列分配殖民者操作人力钻井和高效钻井，钻井使用采矿技能。高效钻井在热量充足时达到三倍钻速，断热后恢复人力钻速，闲置时不耗热。自动化蒸汽钻井在有热量时自行采煤，断热时暂停。钻井与暖气片共用管网供热量。研究、建造和耗热占位值位于 `1.7/Defs/CoalMining.xml`。

## 构建

```powershell
dotnet build Source/LastAutumn/LastAutumn.csproj -c Release
```

在项目根目录使用 .NET 9 SDK 构建。默认使用本机的 RimWorld 1.7 Waylith 安装、Steam 创意工坊安装的 Harmony，以及相邻 `Cutscene-framework` 项目编译出的 DLL。可用 MSBuild 属性 `RimWorldDir`、`HarmonyDll` 和 `CutsceneFrameworkDll` 覆盖路径。构建输出位于 `1.7/Assemblies/LastAutumn.dll`。安装时将 `About`、`LoadFolders.xml`、`1.7` 和 `Textures` 一起放进同一个 Mod 目录。

## 扩展章节

章节记录位于 `1.7/Defs/Chapters.xml`，升级项目及施工数值位于 `1.7/Defs/EnergyTower.xml`。增加章节时，新建 `ChapterDef` 和对应的 `upgradeProject`，将上一章的 `nextChapter` 指向新章。塔的升级命令会自动跟随这个链接。

- `entryCutscene` 引用 Cutscene Framework 的 `CutsceneDef`。占位过场位于 `1.7/Defs/ChapterCutscenes.xml`。过场会在地图可用且现有过场结束后依序播放。上下文提供镜头目标 `energyTower` 和文本变量 `{chapterTitle}`。
- `fixedIncidents`、`randomIncidents` 和 `timedIncidents` 各自支持 `<add>` 和 `<remove>`，接收 `IncidentDef` 列表。入章时累计更新三个池，供未来的事件调度器读取 `LastAutumnCampaign` 上对应的池属性。
- `onExit` 和 `onEnter` 可包含 `ChapterEffect` 的实现。退章回调可以读取旧章状态，入章回调可以读取新章与已更新的事件池。读档会恢复章节和事件池，已执行的回调不会重跑。
- `outputs` 可配置该阶段的 `EnergyTowerOutputDef` 列表，产出系统可通过 `Building_EnergyTower.Outputs` 读取当前阶段配置。
