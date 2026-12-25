# Chapter 5 王国敌对线最终 Boss（双巨型列车炮）设计与开发规格书

> **文档版本**：`v0.1`（核心框架与关键规则已锁定，数值常数与细节交互项标注为 `[待拍板 TBD-X]`）
> **文档定位**：本文件为《最后的秋天》Chapter 5 王国敌对线最终 Boss 战（对应 [Chapter5白幕终局设计与开发规格书.md](file:///c:/Projects/Last-autumn/Docs/Chapter5白幕终局设计与开发规格书.md) 中的 `K-E5` / `TBD-8`）的**无歧义工程规格书**，面向可直接交付开发 Agent 落地编码的标准撰写。
> **状态标记说明**：
> - **`[已锁定]`**：已确认的核心架构、玩法契约与现有代码基线，直接作为开发依据。
> - **`[待拍板 TBD-X]`**：可调参数、局部体验细则或平衡项；文档中均给出**默认推荐规格**，未提出异议时按默认规格落地。
> **数值约定**：所有距离、射程、装填时长、爆炸半径、建筑耐久、倒计时与点数系数均定义为清晰的 `internal const` 常量，便于后续统一调参。

---

## 1. 核心玩法综述与现有基线复用 `[已锁定]`

### 1.1 Boss 战核心架构

Chapter 5 王国敌对线（路线 3 `RebelAligned`、路线 4 `BothHostile`、路线 2 `KingdomNonAlly` 拒绝交权后）的最终 Boss 战，将**车队截停作战**、**反炮兵作战**与**硬核炮兵火控小游戏**合为一体：

1. **双巨型列车炮同时进场**：Boss 战触发时，世界地图上围绕 143 工程同时刷新两列王国巨型列车炮：
   - **α 号（先导/轻护卫列车炮）**：守备相对较弱，沿轨道移动并停站；**鼓励玩家截停并完好劫持**，接管其主炮与火控系统。
   - **β 号（皇家旗舰重装列车炮）**：守备极强（重甲、多督军、密集近防炮塔），强攻代价极高；**鼓励玩家使用劫持后的 α 号对其实施远程反炮兵打击**（亦保留直接肉身强攻拆毁双车的硬派解法）。
2. **禁止劫持后轨道机动**：α 号被截停或劫持后永久停驻于当前世界地块，**不做玩家操控列车大地图移动**，将下半场焦点集中在硬核炮兵对射与阵地损管。
3. **无限弹药**：两列列车炮均拥有**无限炮弹库存**（无弹尽停火或枯燥运弹门槛）；交战节奏由装填耗时、炮架回转速度、炮管热负荷与双方反炮兵倒计时共同驱动。
4. **动态索敌与双向反炮兵对射**：
   - Boss 战开始时，α 号与 β 号**同时启动反炮兵倒计时**（复用 K-E1 反炮兵机制）；
   - **索敌规则**：任意一辆列车炮在**遭到另一辆列车炮炮击命中前**，始终以**玩家主基地（143 工程）**为炮击目标；一旦遭到另一辆列车炮炮击命中，立即将反炮兵目标切换为**攻击它的那辆列车炮**。
5. **大地图命中 → 强制载图与真实爆破瘫痪**：
   - 在反炮兵对射过程中，只要一枚炮弹在世界层外弹道解算中被判定为**命中目标列车炮所在地图范围**，无论该地图此刻是否有玩家殖民者在场，**立即载入（或生成）目标列车炮所在局部地图**，真实展示炮弹划破白幕落下、爆炸、破坏掩体与引发殉爆的全过程；
   - 目标列车炮的瘫痪**不做虚假 UI 血条**，必须以其局部地图上的**指挥/火控系统或主炮系统被真实爆炸/攻击摧毁（或降至瘫痪阈值）**作为唯一判定依据。

### 1.2 现有代码与美术资源基线

开发时必须直接复用以下已落地模块与资产，禁止重复造轮子：

| 现有文件 / 资源 | 已有能力 | 本系统接入方式 |
| :--- | :--- | :--- |
| [KingdomRailwayGun.png](file:///c:/Projects/Last-autumn/Textures/Things/Building/LastAutumn/KingdomRailwayGun.png) | 已完成的 `17×5` 原版风格巨型列车炮主体贴图（含双转向架、回转炮架、长身管、供弹吊臂、操炮位与蒸汽压力表） | 直接作为 `LastAutumn_KingdomRailwayGun`（`size (17,5)`）的核心贴图 |
| [RailwayGunCommandTerminal](file:///c:/Projects/Last-autumn/Textures/Things/Building/LastAutumn/RailwayGunCommandTerminal/RailwayGunCommandTerminal_south.png) | 已完成的 `3×2` 四向列车炮指挥火控台贴图（`_south/_north` `384×256`、`_east/_west` `256×384` 及 `256×256` `_MenuIcon`） | 直接作为 `Building_RailwayGunCommandTerminal`（`Graphic_Multi`，`size (3,2)`）的建筑贴图与菜单图标 |
| [KingdomCounterBattery.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/KingdomCounterBattery.cs) | `CounterBatteryTuning` 倒计时节奏、`SelectTargetCellForSite` 目标优先级、`MapComponent_CounterBatteryVisuals` 预告与落弹表现、`SnapshotSiteBeforeMapUnload` 战损跨图快照、`SpawnKingdomWaveFlares` 照明弹 | 复用于双车反炮兵倒计时、主基地选点、落弹预告与无殖民者地图卸载前的真实战损快照 |
| [KingdomConvoyRoute.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/KingdomConvoyRoute.cs) & [KingdomConvoyOverlay.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/KingdomConvoyOverlay.cs) | 世界地图路径规划、线路/搜索圈渲染、`ConvoyAmbushCommand` 远行队埋伏截停按钮 | 扩展供双列车炮轨道展示、声测定位圈与远行队铁道埋伏截停使用 |
| [GenStep_Snowpiercer.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/GenStep_Snowpiercer.cs) | `SnowpiercerTrack.Lay` 横向铁轨铺设、`FixedPrefabUtility.SpawnFixedPrefab`、车厢室内清雪 | 复用铺轨与固定列车 Prefab 生成逻辑 |
| [KingdomCommissarPush.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/KingdomCommissarPush.cs) | `LastAutumn_KingdomEliteCommissar` 与 `LordJob_KingdomCommissarPush` 不溃逃机制 | 接入 β 号重装守备部队（以及高实力 α 号可选编组） |
| [TravelWarmth.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/TravelWarmth.cs) | `TravelWarmth.Equip` 自动定档抗寒与深雪低温症免疫 | 统一为列车炮守军、炮手配发长效防寒 |
| [WhiteoutFlightRestriction.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/WhiteoutFlightRestriction.cs) | 白幕禁飞、空投仓 50% 偏航 | 轨道选址按白幕陆路耗时约束，确保远行队可达 |

---

## 2. 双列车炮生成、拓扑约束与差异化编制 `[已锁定]`

### 2.1 触发时机与结局锁定

- **触发时间**：白幕第 `24` 天（`W24`，与 [Chapter5白幕终局设计与开发规格书.md](file:///c:/Projects/Last-autumn/Docs/Chapter5白幕终局设计与开发规格书.md) §6 对齐），触发时在 143 工程主地图投放一组 K-E4 氛围照明弹（`2 ~ 4` 枚）。
- **胜利与白幕延后结算（`EC-01`）**：
  - 只有当 **α 号与 β 号均已不再构成敌对威胁**（即两车均处于 `Neutralized` 瘫痪，或其中一车处于 `HijackedByPlayer` 玩家控制且另一车处于 `Neutralized` 瘫痪）时，才判定王国最终 Boss 已清除；
  - 若 `W28` 到达时仍有任一敌对列车炮具备作战能力，白幕结局结算自动挂起直至全部清除。

### 2.2 世界地图双轨拓扑约束

为兼顾白幕陆路行军可达性、车队截停体验以及双车互射射程，世界层规划器 `RailwayGunRoutePlanner` 必须同时生成 α 号与 β 号的两条铁道走廊，并满足以下硬约束：

1. **与 143 工程的距离约束**：
   - **α 号轨道**（先导轻护卫线）：优先分布在距 143 工程 **`2 ~ 5` 格**（保证玩家白幕远行队可在首轮或次轮炮击窗口前截停或突袭）；
   - **β 号轨道**（旗舰重装线）：分布在距 143 工程 **`5 ~ 9` 格**，且与 α 号轨道**无重叠地块**（优先分布于 143 工程异侧或夹角 $\ge 60^\circ$ 的扇区）。
2. **双车互射有效射程校验**：
   - 约定世界坐标与炮兵大地图尺度的换算系数：`MetersPerWorldTile = 10000f`（`1` 世界格折算 `10 km`，使用球面实际距离 `ApproxDistanceInTiles * MetersPerWorldTile`）；
   - 巨型列车炮有效射程区间为 **`[25,000 m, 140,000 m]`（2.5 ~ 14 格）**；
   - 规划两条轨道时必须保证：**α 轨道上任意一点到 β 轨道上任意一点的距离均落在 `[30,000 m, 130,000 m]` 之内**，杜绝出现「夺取 α 号后却够不到 β 号」的死局。
3. **双车轨道移动与停站机制（解决大地图移动与实时载图的一致性）**：
   - 每条轨道由 `5 ~ 8` 个连续可通行陆地格组成，其上标注 `2 ~ 3` 处**预设炮击岔道（Firing Siding）**；列车在轨道两端之间往返巡航（或闭环巡航）。
   - 列车存在三种世界状态：
     - **`Moving`（沿轨机动）**：按固定慢速在轨道格间平滑插值前进（保留车队截停窗口，例如每格耗时约 `4 ~ 6` 游戏小时）；行进途中**不能开火**，反炮兵倒计时在进站锚定前暂停于最低预告阈值之上（或边走边装填、进站即开火）。
     - **`Anchored`（岔道锚定炮击）**：停驻于当前岔道，持续完成 `1 ~ 2` 轮反炮兵齐射后，如未受创且未遭截停，则收起驻锄转入 `Moving` 驶向下一岔道。
     - **`LockedInPlace`（永久锚定 / 截停锁位）**：一旦满足以下任一条件，该车永久锁定于当前世界地块、不再移动：
       1. 被玩家远行队**埋伏截停**或**进图交战**；
       2. 被另一辆列车炮的实弹**命中地图范围**（进入炮击受损/损管停驶态，彻底避免实时载图后世界坐标错位）；
       3. 被玩家**成功劫持**或**永久瘫痪**。

### 2.3 α 号与 β 号的差异化编制 `[待拍板 TBD-RG1]`

整场 Boss 战按 §2.2 计算一次基础威胁点数 $P_{\text{boss}}$（`WaveMultiplier = 1.50`，叠乘 144 王国三态实力系数 `0.85 / 1.00 / 1.15`），但 α 与 β 的守备定位呈现明显梯度：

| 对比维度 | α 号（“霜锤号”先导列车炮） | β 号（“冬日审判号”旗舰列车炮） |
| :--- | :--- | :--- |
| **设计定位** | **弱守卫 · 鼓励截停劫持** | **强守卫 · 鼓励用 α 号远程轰毁（亦允许强攻）** |
| **Prefab 规模** | 紧凑型 3 节编组（机车 + `17×5` 列车炮平车 + 指挥/弹药合用车） | 重装型 5 节编组（重甲机车 + 前炮塔护卫车 + `17×5` 旗舰列车炮平车 + 装甲指挥车 + 后炮塔/兵员车） |
| **外围防线** | 埋伏截停时**无工事**；停站突袭时仅有少量沙袋与火盆 | 始终配备双层沙袋、自动重机枪/迫击炮近防阵地、加厚顶盖掩体与野战蒸汽枢纽 |
| **核心建筑耐久（占位符）** | 主炮 `2400 HP` / 指挥火控台 `900 HP` | 主炮 `4500 HP`（高钝/锐抗性，穿甲弹特攻）/ 指挥火控台 `1800 HP` |
| **驻守兵力与督军** | 约占 25% 预算：常规士兵 + 2 名专职炮手，**0 名精英督军**（易击溃、易保全主炮） | 约占 75% 预算：满编皇家精锐与重甲兵 + `3 ~ 5` 名精英督军（`LastAutumn_KingdomEliteCommissar`，不溃逃）+ 4 名专职炮手 |
| **144 三态实力体现** | `Weakened` 减少 2 名护卫；`Empowered` 增加 2 名护卫与 1 座轻机枪 | `Weakened` 减少 1 座外围炮塔与 1 名督军；`Empowered` 额外配备阵地钻地应急援军 |
| **对 143 单轮火力** | 每次齐射 `1` 发重炮（初轮 `6h`，后续 `4h → 3h` 下限 `3h`） | 每次齐射 `2` 发重型攻城炮（初轮 `6h`，后续 `4h → 3h → 2h` 下限 `2h`） |

---

## 3. 车队截停与 α 号劫持规则 `[已锁定]`

### 3.1 接敌方式（车队截停 + 阵地突袭双通道）

1. **世界地图埋伏截停（推荐路径）**：
   - 世界地图默认以不同颜色渲染 α 号与 β 号的**铁道走廊**；在未接近时，两车位置显示为周期更新的**声测/热源搜索圈**（每次开炮立即短暂标出精确地块）；
   - 玩家远行队接近轨道时自动缩小搜索圈，并可在任意轨道格激活复用自 `ConvoyAmbushCommand` 的**「铁道埋伏」**状态；
   - 当列车驶入埋伏格，弹出截停确认框（复用 `KingdomConvoyRaid.ShowContact` 交互）；确认截停后列车进入 `LockedInPlace`，生成**紧急制动版地图（无外围固定工事、守军位于车厢内/车门边）**，最适合保全主炮本体。
2. **停站直接突袭**：
   - 当列车处于 `Anchored`（或已进入 `LockedInPlace`）时，玩家远行队可直接抵达该地块触发战斗，加载带外围野战工事的阵地地图。

### 3.2 核心建筑定义与劫持接管条件

每列列车炮的固定 Prefab 内必包含两处绑定至 `RailwayGunRecord` 的核心建筑：
- **`Building_KingdomRailwayGun`**（占地 `17×5`，使用 [KingdomRailwayGun.png](file:///c:/Projects/Last-autumn/Textures/Things/Building/LastAutumn/KingdomRailwayGun.png)）：承载主炮血量、炮管回转角、后坐力/开火特效与热负荷状态。
- **`Building_RailwayGunCommandTerminal`**（占地 `3×2`，位于指挥车厢内）：承载火控解算终端、通讯声测仪与玩家劫持/打开火控 UI 的交互入口。

**劫持流程（对 α 与 β 对称生效，实际流程中主要作用于 α 号）**：
1. **清场**：地图内所有属于王国的敌对单位全部死亡、倒地、被俘或撤离地图（无在场敌军阻挠）。
2. **设备可用性检查与战地抢修**：
   - 若交火中误将 `Building_KingdomRailwayGun` 或 `Building_RailwayGunCommandTerminal` 打至 `≤ 25%` 耐久（瘫痪状态）但**尚未彻底摧毁**：玩家殖民者可通过右键菜单消耗少量钢铁与零部件执行**「战地抢修」**（修复至 `> 25%` 即重新恢复可用）；
   - 若任一核心建筑被彻底炸毁（`Destroyed`），则该列车永久进入 `Neutralized`（不可再劫持，但不影响玩家通过强攻或另一辆车完成任务）。
3. **接管火控台**：
   - 清场且双核心建筑可用时，殖民者右键 `Building_RailwayGunCommandTerminal` 执行**「接管列车炮火控」**（持续 `600 ticks` = 10 实秒）；
   - 接管完成后：
     - 两座核心建筑及车厢主体门禁切换为 `Faction.OfPlayer`；
     - 该车状态转为 `HijackedByPlayer`，永久解除其对 143 工程的反炮兵倒计时；
     - 解锁 Gizmo 与右键交互：**「进入炮兵火控台（`Dialog_RailwayGunFireControl`）」**。

---

## 4. 索敌规则与双向反炮兵状态机 `[已锁定]`

两列列车炮共用同一套对称的状态机 `RailwayGunCounterBatteryState`，由 `GameComponent_KingdomRailwayGunBoss` 统一驱动：

### 4.1 初始态与倒计时

- Boss 战开启瞬间，α 号与 β 号**同步激活反炮兵倒计时**（复用 K-E1 的 `CounterBatteryTuning` 节奏：`首轮 6h → 4h → 3h → 2h`，具体轮次下限按 §2.3 区分；发射前 `0.5h` 锁定并预告落弹区）。
- 两车初始目标均为 **`TargetKind = HomeColony`**（143 工程能量塔所在主地图），沿用 K-E1 目标优先级（①供暖与采煤 → ②防线 → ③其他设施，不主动点名殖民者与能量塔本体）。

### 4.2 索敌切换契约 `[已锁定]`

| 当前状态 | 触发事件 | 切换结果与精确行为 |
| :--- | :--- | :--- |
| 敌对列车炮瞄准 `HomeColony` | **遭到另一辆列车炮的炮弹判定为「命中」**（炮弹落入本车局部地图并爆炸） | 1. 立即将该车的 `TargetKind` 切换为 **`OpposingRailwayGun`**（锁定攻击它的那辆列车炮所在世界地块/地图）；<br>2. 若本轮已向 143 工程标定落弹区但尚未发射，**立即撤销 143 工程的该车预告**并重新锁向对方列车炮；<br>3. 弹出红色战报提示（如：「敌旗舰列车炮已捕获我方炮口特征，正将火力转向我方列车炮阵地！」） |
| 敌对列车炮瞄准 `OpposingRailwayGun` | **本车反炮兵倒计时到期** | 1. 在玩家劫持的列车炮地图（α 号）上按提前 `0.5h` 预警机制标出落弹区（优先瞄准 α 号主炮、指挥火控台及附近露天单位）；<br>2. 到点后真实生成重型炮弹下落爆炸（允许玩家提前拉殖民者进入装甲车厢避弹、并在间隙灭火抢修） |
| 敌对列车炮瞄准 `OpposingRailwayGun` | **对方列车炮被彻底摧毁/瘫痪，或玩家永久撤离且放弃该地图** | 下一轮倒计时自动将 `TargetKind` **回退至 `HomeColony`**，恢复炮击 143 工程（防状态机空转） |

> **关键细节**：
> - 仅当发射方炮弹**实际命中目标列车炮地图**（进入 §6.2 的实弹载图范围）时才触发索敌切换；脱靶落在数公里外荒野的远距试射弹**不触发**索敌切换（鼓励玩家先通过试射摸清方位与大致射程，一旦打进阵地就立刻进入刺刀见红的双向反炮兵对射！）。
> - 若玩家反其道而行之先劫持 β 号去轰 α 号，同一套状态机完全对称生效。

---

## 5. 硬核炮兵操作小游戏系统（`Dialog_RailwayGunFireControl`） `[已锁定框架]`

本小游戏参照 [破译小游戏CH05与CH07重设计规格书.md](file:///c:/Projects/Last-autumn/Docs/破译小游戏CH05与CH07重设计规格书.md) 的设计理念：**采用真实的火炮外弹道与炮兵校射逻辑，让玩家通过读表、修正气象、估算提前量与夹叉法完成专业炮兵作业；底层三角与弹道积分由代码精确计算，拒绝脱离主题的拼图或机械点击。**

### 5.1 交互前置与时间流契约

- **操作门槛**：α 号处于 `HijackedByPlayer` 状态，主炮与指挥火控台均未瘫痪，且地图上至少有 `1` 名清醒、可操作的玩家殖民者在场。
- **暂停与实时分工**：
  - 打开 `Dialog_RailwayGunFireControl` 查看态势图、查阅射表、调节诸元拨盘时**允许暂停游戏**（`forcePause = false`，玩家可随时按空格暂停从容计算）；
  - 点击「执行转向 / 装填 / 开火」后，需要**游戏时间推进**——地图内的殖民者真实走向火控台/供弹吊臂完成装填与炮架回转，完成后自动击发（或在装填完毕后由玩家手动按下「击发」按钮）。

### 5.2 硬核外弹道物理模型（6 项可测可修变量）

以 α 号地图中心为坐标系原点，目标列车炮 β 的当前世界坐标转换为真实极坐标：**大地距离 $R_{\text{true}}$（米）**与**真方位角 $\theta_{\text{true}}$（度，正北为 $0^\circ$ 顺时针增加）**。

一发炮弹的最终地面落点 $(E_{\text{imp}}, N_{\text{imp}})$ 由以下确定性物理链条决定（仅保留极小自然膛压微散布以贴近真实重炮）：

#### 1. 装药号数（Charge Tier）与仰角（Elevation）
玩家选择装药号 $c \in \{1, 2, 3, 4\}$ 与炮管仰角 $\alpha \in [15.0^\circ, 65.0^\circ]$（步进 `0.1°`）：

| 装药号 $c$ | 基准初速 $V_0$（占位符） | 标准有效射程覆盖（$15^\circ \sim 45^\circ$） | 装填时间倍率 | 单发炮管升温 |
| :---: | :---: | :---: | :---: | :---: |
| **1 号药** | `620 m/s` | `18 km ~ 42 km` | `0.85×` | `+10%` |
| **2 号药** | `820 m/s` | `32 km ~ 72 km` | `1.00×` | `+16%` |
| **3 号药** | `1010 m/s` | `48 km ~ 108 km` | `1.15×` | `+22%` |
| **4 号药** | `1180 m/s` | `66 km ~ 145 km` | `1.30×` | `+30%` |

- **高/低弹道选择**：$45^\circ$ 为标准最大射程角；同一射程通常对应一组**低伸弹道（$\alpha < 45^\circ$）**与一组**高角曲射弹道（$\alpha > 45^\circ$）**：
  - 低伸弹道：飞行时间 $T_{\text{flight}}$ 短、受高空白幕横风偏吹小，但对重装甲顶盖穿深略低；
  - 高角弹道：飞行时间长、横风偏吹显著，但落角陡峭，**穿甲弹（AP）高角命中对 β 号装甲车顶与主炮造成额外 `×1.25` 破甲加成**。
- **标准射表计算公式**（由代码实时生成供界面查阅）：
  - 有效初速：$V_{\text{eff}} = V_0(c) \cdot (1 - \delta_{\text{cold}}) \cdot (1 - \delta_{\text{heat}})$；
  - 含空气阻力简化的标准射程：$R_{\text{base}} = k_{\text{drag}}(c) \cdot \frac{V_{\text{eff}}^2 \sin(2\alpha)}{g}$；
  - 飞行时间（用于提前量与风偏积分）：$T_{\text{flight}} = k_{t} \cdot \frac{2 V_{\text{eff}} \sin(\alpha)}{g}$（现实游戏时间映射为 `10 ~ 28` 秒，既让玩家有明确等待落弹的张力又不拖节奏）。

#### 2. 极寒药温修正（$\delta_{\text{cold}}$）
- 读取当前白幕室外气温 $T_{\text{env}}$（例如 `-90°C`），极寒使发射药燃速下降：
  $$\delta_{\text{cold}} = \operatorname{Clamp}\big((-20 - T_{\text{env}}) \times 0.001,\; 0,\; 0.12\big)$$
- 例：`-100°C` 时初速折损 `8.0%`（射程约缩短 `15.4%`）。火控台温度表直接显示当前药温与查表初速折损百分比，玩家必须据此提高仰角或换高一号装药。

#### 3. 方位角（Azimuth）与膛线自旋漂移（Spin Drift）
- 玩家装定方位角 $\theta_{\text{cmd}} \in [0.0^\circ, 359.9^\circ]$（步进 `0.1°`）。
- **炮架回转物理耗时**：列车炮调整方位需要转动庞大炮架，回转角速度设为常量 `TraverseDegPerGameMinute`（占位符：每 `1°` 需 `15 ticks`，即大角度转 `60°` 需约 15 实秒；校射微调 `0.5° ~ 3°` 几乎瞬间完成）。
- **右旋膛线偏流（Spin Drift）**：向右偏移角 $\Delta \theta_{\text{spin}}(\alpha) = +0.012^\circ \times (\alpha - 15^\circ) \times (T_{\text{flight}} / 40)$（界面射表直接列出各仰角段对应的右偏度数，玩家需向左预留修正量）。

#### 4. 白幕高空风场修正（纵风与横风）
- `GameComponent_KingdomRailwayGunBoss` 维护本场战斗的**真实高空风向量** $(W_{\text{true}}, \theta_{\text{wind}})$，每 `4` 游戏小时平滑微漂一次（幅值变化 `±10%`、风向变化 `±12°`，避免刚校完就剧变）。
- 风向量按射击方位角 $\theta_{\text{cmd}}$ 分解为：
  - **纵风分量** $W_{\parallel} = W_{\text{true}} \cos(\theta_{\text{wind}} - \theta_{\text{cmd}})$ → 改变射程 $\Delta R_{\text{wind}} = c_{\parallel} \cdot W_{\parallel} \cdot T_{\text{flight}}$；
  - **横风分量** $W_{\perp} = W_{\text{true}} \sin(\theta_{\text{wind}} - \theta_{\text{cmd}})$ → 产生侧向偏移 $\Delta L_{\text{wind}} = c_{\perp} \cdot W_{\perp} \cdot T_{\text{flight}}$。
- **核心硬核点（气象仪表不确定带）**：
  - 受白幕风暴干扰，火控台显示的「测量风速 / 测量风向」带有真实系统偏差（例如风速偏差 `±12%`、风向偏差 `±10°`，且该偏差在同一次风场周期内**保持恒定**，不是每发乱跳的随机数！）；
  - 若 143 工程主基地建有运行中的 `LastAutumn_WeatherProbe`（[WeatherDetection.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/WeatherDetection.cs)），或操作员智力/射击技能高，仪表初始误差带自动收窄至 `±5%`；
  - **设计意图**：恒定系统偏差意味着玩家第一发靠读表就能把炮弹打到 β 号周围几百米，但要想精确打穿 β 号核心车厢，必须读取第一发的弹着偏差，通过**夹叉修正法**把隐蔽风偏彻底吃透！

#### 5. 炮管热负荷与自然微散布（CEP）
- 每发炮弹按装药号增加炮管热负荷 `BarrelHeat`（`0% ~ 100%`）；白幕极寒下炮管每秒自然冷却（占位符：每秒冷却 `0.8%`）。
- 热负荷 `≤ 65%` 时几乎无额外散布（基础散布半径 `≤ 30 m`，约 `1.5 ~ 2` 局部地图格）；超过 `65%` 后初速漂移与随机散布显著扩大；达到 `100%` 强制锁定冷却至 `75%` 以下方可再射。

#### 6. 移动目标提前量（当 β 号尚未被锁位时）
- 若 β 号仍处于 `Moving` 状态，态势图标出其铁道轨迹、最近一次声测定位点与推算均速；玩家需按飞行时间 $T_{\text{flight}}$ 预瞄轨道前方点，或等待 β 号进入 `Anchored` 停站炮击窗口打击静止目标；一旦任意一发命中 β 阵地，β 立即转为 `LockedInPlace`，后续无需再算提前量。

### 5.3 无限弹药下的三类战术弹种 `[已锁定框架]`

所有弹种均**无限供应**，装填前在火控台自由切换：

| 弹种 | 装填时间（占位符） | 炮管升温倍率 | 爆炸半径（局部格） | 核心战术定位 |
| :--- | :---: | :---: | :---: | :--- |
| **校射标定弹（Spotting）** | `180 ticks`（极快） | `0.4×` | `1.9`（极低建筑伤害） | 快速试射与夹叉校射；落地声光回波最强，返回**最精准的米级偏差口令**（未砸进 β 阵地不触发 β 索敌） |
| **重型高爆弹（Heavy HE）** | `360 ticks`（标准） | `1.0×` | `6.8`（大范围毁伤 + 纵火） | 容错高、覆面广；专克 β 号外围炮塔、露天炮手、护卫、易爆弹药箱与普通顶盖；即使偏 `4 ~ 5` 格也能靠爆炸与殉爆重创阵地 |
| **重型穿甲攻坚弹（Heavy AP）** | `480 ticks`（较慢） | `1.3×` | `3.2`（集中破甲 + 穿顶） | 要求诸元极准；可击穿重型装甲顶盖，对 `Building_KingdomRailwayGun` 与 `Building_RailwayGunCommandTerminal` 造成高额单体破坏（`2 ~ 3` 发直击即可轰毁瘫痪） |

### 5.4 火控台 UI 分区规格（`Dialog_RailwayGunFireControl`）

窗口尺寸参考 `Dialog_RebelIntercept`（约 `1020 × 680`），分为四大功能区：

1. **左栏 · 态势与弹着测绘图（约 42% 宽）**：
   - 极坐标/网格雷达图，以 α 号为中心绘制方位刻度环与射程同心圆；
   - 显示 β 号铁道走廊、预设岔道节点、最近一次声测定位闪光点（附时间差）；
   - 自动叠加历史弹着点编号（`#1, #2, #3...`）与误差矢量箭头，帮助玩家直观做夹叉逼近；
   - 底部附勾选开关：**`[✓] 炮弹命中目标阵地时自动切换视角观战`**。
2. **中上 · 气象仪表与双车状态条**：
   - 当前白幕测量风速/风向罗盘、当前室外药温与初速折损读数；
   - α 号炮管热负荷条、当前回转角/装填进度条、当前炮组人数与效率加成；
   - β 号实时状态灯：**`目标：143 工程` / `警告：已锁定我方阵地！下次反击倒计时 XX`**。
3. **中下 · 诸元装定控制台**：
   - 装药号单选按钮（`1号 / 2号 / 3号 / 4号`）、弹种单选按钮（`校射 / 高爆 / 穿甲`）；
   - 方位角与仰角双轨精细调节（支持拖动、`-1° / -0.1° / +0.1° / +1°` 按钮以及手动输入数值）；
   - 底部提供**「一键基于上一发偏差微调」辅助读数提示**（仅显示换算参考，最终数值仍由玩家调定），以及大型主按钮：**「装填并击发」**。
4. **右栏 · 标准射表与弹着回报日志**：
   - 上半部：随当前所选装药号动态展示**标准射表**（仰角每 `2°` 一行：标准射程、飞行时间、右旋漂移角、每 `0.1°` 射程变化率），并提供一个简易「射程/风偏参考换算游标」；
   - 下半部：按时间倒序滚动**炮兵弹着声测日志**（例：`#1 [校射] 脱靶：远弹 +1,180m · 偏右 +340m` → `#2 [校射] 命中阵地！近弹 -160m · 偏左 -45m（已切镜观测）` → `#3 [穿甲] 直接命中主炮区！侦测到剧烈二次殉爆！`）。

---

## 6. 世界层命中判定 → 实时载图与真实爆炸流水线 `[已锁定]`

本节是整个 Boss 战最具表现力与工程关键度的核心机制，必须严格保证**无玩家 Pawn 载图不崩、落点物理精准、毁伤真实持久**。

### 6.1 宏观误差到局部地图坐标的精确映射

- 定义战术地图尺度常数：`ImpactMetersPerCell = 15f`（即 `1` 局部地图格对应 `15 m`）；
- 定义目标地图有效命中接收半径：`MapHitHalfSpanCells = 48`（对应 `±720 m` 的正方形阵地接收域，落在 `120 × 120` 标准战区地图内且距边缘留出安全余量）；
- 当一枚 `PendingRailwayShell` 到达 `impactTick` 时，计算炮弹最终物理落点相对目标列车炮（以 β 号当前世界坐标和局部 `TrainCenter` 为参考）的东/北向二维误差 $(\Delta E, \Delta N)$（单位：米）：
  - **脱靶判定**：若 $|\Delta E| > 720\text{ m}$ 或 $|\Delta N| > 720\text{ m}$：
    - 判定为**阵地外脱靶**；不载入 β 号地图，不触发 β 号索敌切换；
    - 向火控台日志写入声测误差口令（校射弹误差精度 `±20 m`，高爆/穿甲弹 `±60 m`）。
  - **命中判定**：若 $|\Delta E| \le 720\text{ m}$ 且 $|\Delta N| \le 720\text{ m}$：
    - 判定为**命中目标列车炮地图**！
    - 映射为目标地图上的精确落地格：
      $$\text{impactCell} = \text{TrainCenter} + \left(\operatorname{Round}\!\left(\frac{\Delta E}{15}\right),\; 0,\; \operatorname{Round}\!\left(\frac{\Delta N}{15}\right)\right)$$
    - 若超出地图边界则安全钳制在距离边界 `3` 格以内。

### 6.2 无玩家殖民者时的强制载图与观战保活机制

炮弹判定为「命中目标列车炮地图」的同一 tick，按以下严格顺序执行：

1. **强制锁定目标列车位置**：将目标列车世界状态设为 `LockedInPlace`，确保其 `Site_KingdomRailwayGun` 固定于当前 `PlanetTile`。
2. **立即载入或生成局部地图**：
   - 若 `!targetSite.HasMap`，调用 `GetOrGenerateMapUtility.GetOrGenerateMap(targetSite.Tile, targetSite.PreferredMapSize, null)` 立刻生成地图；
   - `GenStep_KingdomRailwayGun` 在生成时，若 `record.mapGeneratedOnce == true`，则严格从持久化战损快照恢复主炮 HP、指挥台 HP、残存建筑与人员（与 [KingdomCounterBattery.cs](file:///c:/Projects/Last-autumn/Source/LastAutumn/KingdomCounterBattery.cs) 保持完全一致）。
3. **激活无殖民者地图保活锁**：
   - 设置 `targetSite.keepMapAliveUntilTick = Find.TickManager.TicksGame + ImpactObservationTicks`（占位符 `ImpactObservationTicks = 1200`，即 `1×` 速下约 `20` 实秒，足够完整播放炮弹下坠、爆炸、连锁殉爆与火焰蔓延）；
   - `Site_KingdomRailwayGun.ShouldRemoveMapNow(out bool alsoRemoveWorldObject)` 严格遵守以下保活优先级：
     - 若存在玩家 Pawn / 阻挡卸载建筑 / 来袭空投仓 → 返回 `false`；
     - 若存在发往本图的在途炮弹（`HasIncomingShellsFor(this)`）→ 返回 `false`；
     - 若 `Find.TickManager.TicksGame < keepMapAliveUntilTick` → 返回 `false`；
     - 若玩家当前摄像机正停留在本地图（`Find.CurrentMap == Map`）→ 返回 `false`（防止玩家观战途中画面突然消失！）；
     - 仅当以上条件全部解除后，才执行 `SnapshotSiteBeforeMapUnload(this)` 保存真实战损并允许卸载地图释放内存。
4. **局部揭雾与自动/手动观战切镜**：
   - 对 `impactCell` 周围半径 `18` 格以及目标列车主炮与指挥车区域执行去雾（确保全图无己方 Pawn 时，玩家视角切入后仍能清晰看到敌列车、守军与落弹）；
   - 若玩家开启了「自动切镜观战」，自动关闭或最小化火控窗口并将 `CameraJumper.TryJump(new GlobalTargetInfo(impactCell, targetMap))` 切至落弹区（镜头切入在炮弹落地前约 `90 ticks` 完成，让玩家亲眼看到巨炮弹拖着火尾砸进白幕！）；
   - 若关闭了自动切镜，则弹出带跳转锚点的实时战报提示，玩家可随时点击跳入观战。
5. **真实下行轨迹、爆炸与穿顶结算**：
   - 在 `targetMap` 生成专用下行物 `RailwayGunIncomingShell`（视觉上沿实际来袭方位角倾斜高速俯冲，带尖啸音效与黑烟尾迹，耗时 `90 ticks`）；
   - 触地后执行真实 `GenExplosion.DoExplosion`：
     - **重型穿甲弹（AP）**：先剥离/击穿落点 `3×3` 范围内的人造屋顶与薄装甲顶（普通山岩顶除外），再以高穿甲倍率结算中心点与 `3.2` 格半径的巨额爆炸伤害，对 `Building_KingdomRailwayGun` 与 `Building_RailwayGunCommandTerminal` 造成高额真实掉血；
     - **重型高爆弹（HE）**：半径 `6.8` 格高额冲击波与纵火，触发车厢内易爆弹药箱的真实二次连锁殉爆！
   - **触发索敌切换**：落地爆炸同一刻通知 `GameComponent_KingdomRailwayGunBoss`，立刻执行 §4.2 的索敌切换逻辑（β 号锁向 α 号）。

### 6.3 真实物理瘫痪判定契约 `[已锁定]`

每次爆炸结算后（以及 `Building_KingdomRailwayGun` / `Building_RailwayGunCommandTerminal` 的 `PostApplyDamage` / `Destroy` 回调触发时），立即实时校核目标列车状态：

- **主炮瘫痪判定**：`Building_KingdomRailwayGun` 被摧毁，或其真实耐久降至 `HitPoints <= MaxHitPoints * 0.25f`；
- **指挥/火控系统瘫痪判定**：`Building_RailwayGunCommandTerminal` 被摧毁，或其真实耐久降至 `HitPoints <= MaxHitPoints * 0.25f`；
- **最终瘫痪生效**：
  - 对于敌方控制中的列车炮：**主炮系统瘫痪 OR 指挥/火控系统瘫痪**（或玩家登车作战全歼专职炮手且无人接管），**立即判定该列车炮永久瘫痪（`Neutralized`）**！
  - 瘫痪瞬间触发剧烈蒸汽泄压/二次殉爆特效、永久终止该车全部反炮兵倒计时、向玩家弹出凯旋级高优先级提示，并通知 `Chapter5Director` 校验双车清场状态（满足全部清除即解除 `EC-01` 结局阻塞）。

---

## 7. 边界条件清单（Edge Cases Checklist） `[已锁定原则]`

| 编号 | 边界场景 | 必须实现的精确行为 |
| :--- | :--- | :--- |
| **EC-RG01** | 玩家在夺取 α 号的交火中把 α 号主炮打到 ≤25%（但未彻底炸毁） | α 号进入可修复瘫痪态，不直接判死；清场后允许殖民者现场抢修主炮至 >25% 再接管使用 |
| **EC-RG02** | 玩家把 α 号彻底炸毁，导致无法劫持 α 号 | α 号标记为 `Neutralized`（不再炮击 143）；β 号保持以 143 工程为目标，玩家仍可组织主力远征队强攻 β 号，绝不软锁 |
| **EC-RG03** | 炮弹命中 β 地图时，β 地图从未被访问过且无玩家 Pawn | 立即强制生成 β 地图并按保活锁保持存活至观战窗结束；去雾、真实落弹爆炸、结算建筑损坏；观战结束切离地图后先快照战损再卸载 |
| **EC-RG04** | 玩家连续快射，第一发尚未落地/观战未完，第二发又命中 β 地图 | 每次命中刷新 `keepMapAliveUntilTick`，绝不中途卸载地图；两发炮弹按各自精确坐标依次下落结算 |
| **EC-RG05** | α 号开火打偏（脱靶落在 β 地图外） | 不载入 β 地图、不触发 β 索敌切换，仅返回声测误差口令供玩家夹叉修正 |
| **EC-RG06** | 对射期间 β 号反炮兵一炮炸毁了玩家劫持的 α 号主炮或指挥台 | α 号进入瘫痪/受损状态（若未全毁仍可现场抢修）；若 α 彻底报废或玩家全员撤离弃守，β 号下一轮自动将索敌目标切回 143 工程 |
| **EC-RG07** | 玩家处于路线 2（抗命）或路线 4（双敌对），起义军敌对无法使用起义军电台 | 本 Boss 战全流程的铁道追踪、声测定位与火控弹着回报均**独立于起义军情报系统**，全路线 100% 完整可玩 |
| **EC-RG08** | 玩家在炮弹飞行中、炮架转向中或观战期间存档并读档 | `PendingRailwayShell`、炮架当前/目标角、炮管热负荷、风场种子与当前周期、双车索敌状态、`keepMapAliveUntilTick` 与战损快照全部完整 `ExposeData()`，读档后无缝续演 |
| **EC-RG09** | 白幕在 `W28` 到期时仍有敌对列车炮存活 | 遵循 `EC-01`，挂起白幕终局结算直至双车均不再为敌对威胁 |
| **EC-RG10** | 玩家在 β 地图内已有突击远行队的同时，还留人在 α 号向 β 号开炮 | 允许协同炮火支援！不重复生成地图，炮弹直接按解算坐标真实落入当前已加载的 β 地图（附带真实友伤风险，需玩家自行掌控落点） |
| **EC-RG11** | 143 工程地图内有运行中的气象监测仪 | 气象监测仪不要求王国友好即可提供本地高空风场辅助（仅在本 Boss 火控台读数收窄误差带，不改变原贡献机制） |
| **EC-RG12** | 玩家先去打并劫持了强守卫的 β 号，反过来用 β 号轰 α 号 | 双车采用对称状态机 `RailwayGunUnit`，完整支持反向劫持与 α 号索敌切换至 β 号 |

---

## 8. 持久化数据结构与核心模块清单 `[草案]`

### 8.1 新增/扩展文件规划

| 文件 | 职责 |
| :--- | :--- |
| `Source/LastAutumn/KingdomRailwayGunBoss.cs` | `GameComponent_KingdomRailwayGunBoss` 总控状态机、双轨拓扑规划、`RailwayGunUnit` 数据结构、动态索敌与反炮兵调度、`PendingRailwayShell` 弹道结算与强制载图流水线 |
| `Source/LastAutumn/KingdomRailwayGunBallistics.cs` | 纯函数外弹道解算器（装药/仰角/药温/高空风/自旋漂移/热负荷）、标准射表生成、宏观误差 ↔ 局部坐标映射、声测口令格式化 |
| `Source/LastAutumn/Building_KingdomRailwayGun.cs` | `Building_KingdomRailwayGun`（`17×5` 主炮建筑、回转与后坐力动画、战地抢修、瘫痪检测）与 `Building_RailwayGunCommandTerminal`（接管读条、火控台入口） |
| `Source/LastAutumn/Dialog_RailwayGunFireControl.cs` | 硬核炮兵火控台 `Window`（极坐标态势图、风标/药温仪表、诸元控制台、标准射表、弹着日志） |
| `Source/LastAutumn/Site_KingdomRailwayGun.cs` | `Site_KingdomRailwayGun`（保活锁 `ShouldRemoveMapNow`、世界检视信息）与 `GenStep_KingdomRailwayGun`（双规模 Prefab 生成、铁轨铺设、跨图战损还原） |
| `Source/LastAutumn/RailwayGunOverlay.cs` | 世界地图双轨走廊、声测搜索圈、精确闪光定位点与埋伏截停交互扩展 |
| `1.7/Defs/KingdomRailwayGunBoss.xml` & `1.7/Defs/MapPrefabs/KingdomRailwayGun*Prefab.xml` | 建筑 Def（绑定 `KingdomRailwayGun.png`）、下行炮弹 Def、世界据点 Def 与 α/β 两套列车炮阵地 Prefab |

### 8.2 核心持久化字段（`ExposeData()`）

- **`GameComponent_KingdomRailwayGunBoss`**：
  - `bool bossActive` / `bool bossResolved` / `int bossWaveId`
  - `RailwayGunUnit alphaUnit` / `RailwayGunUnit betaUnit`
  - `float windSpeedTrue` / `float windDirDegTrue` / `float windSpeedBias` / `float windDirBiasDeg` / `int nextWindShiftTick`
  - `List<PendingRailwayShell> pendingShells`
- **`RailwayGunUnit`**（α / β 对称复用）：
  - `RailwayGunRole role`（`Alpha` / `Beta`）
  - `RailwayGunControlState controlState`（`KingdomHostile` / `HijackedByPlayer` / `Neutralized`）
  - `RailwayGunMovementState moveState`（`Moving` / `Anchored` / `LockedInPlace`）
  - `List<PlanetTile> railRoute` / `List<int> sidingIndices` / `int currentRouteIndex` / `float tileProgress` / `int moveDirection`
  - `Site_KingdomRailwayGun worldSite`
  - `RailwayGunTargetKind targetKind`（`HomeColony` / `OpposingRailwayGun`）
  - `int currentRound` / `int nextFireTick` / `bool telegraphTriggered` / `IntVec3 lockedTargetCell`
  - `float currentAzimuthDeg` / `float targetAzimuthDeg` / `float barrelHeat` / `int reloadCompleteTick`
  - `int savedGunHp` / `int savedCommandHp` / `bool gunDisabled` / `bool commandDisabled` / `bool mapGeneratedOnce`
  - `List<Pawn> registeredGunners` / `List<Pawn> registeredGuards` / `List<FireControlLogEntry> fireLogs`

### 8.3 Debug 测试指令（接入 `LastAutumnDebugActions`）

- 一键触发双列车炮 Boss 战（自动校验并生成 α/β 双轨与站点）；
- 一键瞬间截停并劫持 α 号（生成地图、清敌并切为玩家控制，直接测试火控小游戏）；
- 一键显示当前真实高空风与 β 号精确真诸元（用于核验外弹道解算与夹叉精度）；
- 一键从 α 号向 β 号发射「必中校验弹」（直接测试无殖民者强制载图、自动切镜、真实爆炸与瘫痪结算）；
- 一键快进至下次反炮兵预告 / 立即开火。

---

## 9. 待拍板细节清单（TBD）

以下细项均已写入推荐默认规格，可根据实测手感随时调整：

| 编号 | 决策项 | 当前默认推荐 | 状态 |
| :--- | :--- | :--- | :---: |
| **`TBD-RG1`** | α / β 两车具体耐久、护卫配比与 144 三态差异细节 | 见 §2.3 占位符数值（α 占 25% 且 0 督军；β 占 75% 且 3~5 督军） | ⏳ 待确认 |
| **`TBD-RG2`** | α 号被劫持后，王国是否额外派 1 支小规模钻地夺车队骚扰 α 号阵地 | 默认关闭（专注双炮对射与避弹抢修，避免双边操作过载）；若需提压可在 β 受首次重创时加派 1 小队 | ⏳ 待确认 |
| **`TBD-RG3`** | 主炮/指挥台二选一瘫痪 vs 必须两者同时瘫痪 | 默认「主炮或指挥台任一被毁/≤25% 即判定敌车瘫痪」（与 K-E1 拆炮/斩首逻辑直觉一致，奖励精准狙击指挥车或直轰主炮） | ⏳ 待确认 |
| **`TBD-RG4`** | 自动切镜观战行为 | 默认开启「命中目标阵地时自动切镜观战」，并在火控台左下角提供勾选开关可随时关闭改为手动跳转 | ⏳ 待确认 |
| **`TBD-RG5`** | 地图尺度 `ImpactMetersPerCell` 与阵地接收半径 | 默认 `1 格 = 15 m`，有效命中接收域 `±720 m`（`±48` 格），既保证硬核校射门槛，又让偏离 200~500 m 的近失弹也能在真实地图里看到震撼爆炸并据此肉眼修偏 | ⏳ 待确认 |
