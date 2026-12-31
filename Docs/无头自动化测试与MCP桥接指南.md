# 无头自动化测试与 MCP 桥接指南

本项目配套的 RimWorld 1.7 无头自动化测试工具位于同级目录：

- 工具根目录：`C:\Projects\RimWorld-MCP-Bridge`
- 详细总览：[C:\Projects\RimWorld-MCP-Bridge\README.md](file:///C:/Projects/RimWorld-MCP-Bridge/README.md)
- 多客户端接入说明：[C:\Projects\RimWorld-MCP-Bridge\Docs\CLIENT_SETUP.md](file:///C:/Projects/RimWorld-MCP-Bridge/Docs/CLIENT_SETUP.md)

## 架构概览

1. **GABS v1.1.3**（`C:\Projects\RimWorld-MCP-Bridge\gabs\gabs.exe`）：标准 MCP Server（Stdio / HTTP）与 RimWorld 进程托管层。配置文件位于 `C:\Projects\RimWorld-MCP-Bridge\config\gabs-config.json`（同步至 `~/.gabs/config.json`），提供两个 Profile：
   - `headless`（默认）：以 RimWorld 1.7 Waylith `-Headless` 启动，直接使用本机真实 `ModsConfig.xml` 与存档目录（100+ Mod 重环境完全一致）。
   - `windowed`：1280×720 窗口模式，用于需要 GUI 画面、截图或模拟点击的场景。
2. **RimBridgeServer v2.8.0**（已安装于 `RimWorld\Mods\RimBridgeServer`，包 ID：`brrainz.rimbridgeserver`）：游戏内 GABP 服务端，暴露 136 个通用工具（读档、Debug Action、God Mode + Architect 建造、格子/建筑查询、时间推进、Lua 批处理等）。
3. **LastAutumn.BridgeTools**（源码位于 `C:\Projects\RimWorld-MCP-Bridge\LastAutumnBridgeTools\`，部署至 `RimWorld\BridgeTools\LastAutumn.BridgeTools\LastAutumn.BridgeTools.dll`）：通过 RimBridgeServer 全局 `BridgeTools` 机制自动加载的 **15 个**专用扩展工具（8 个 `lastautumn/*` 温控/气候/管网工具 + 7 个由已弃用的 `Automated-testing-framework` 迁入的 `diag/*` 通用诊断与 `JobWatch` 巡检工具），不侵入 `LastAutumn.dll` 本体。

## 多客户端复用配置

各类支持 Stdio MCP 的客户端均指向同一条启动命令：

```json
{
  "mcpServers": {
    "rimworld-gabs": {
      "command": "C:\\Projects\\RimWorld-MCP-Bridge\\gabs\\gabs.exe",
      "args": ["server"]
    }
  }
}
```

- **Antigravity**：写入 `~/.gemini/config/mcp_config.json`（已配置，或执行 `.\Scripts\Register-MCPClient.ps1 -Client Antigravity`）。
- **Claude Code**：执行 `.\Scripts\Register-MCPClient.ps1 -Client ClaudeCode` 或 `claude mcp add --scope user rimworld-gabs -- C:\Projects\RimWorld-MCP-Bridge\gabs\gabs.exe server`。
- **Codex CLI**：执行 `.\Scripts\Register-MCPClient.ps1 -Client Codex`（写入 `~/.codex/config.toml`）。
- **HTTP / PowerShell 脚本**：执行 `gabs.exe server --http 127.0.0.1:18765`，配合 `Scripts\Invoke-GabsTool.ps1` 直接调用。

## `LastAutumn.BridgeTools` 专用工具

| 工具名 | 作用 |
| :--- | :--- |
| `lastautumn/get_climate_state` | 查询冰气时代进度（%）、降温偏移、天光/发电倍率、白幕状态/阵风/剩余 tick 与室外温度 |
| `lastautumn/get_room_thermal_state` | 查询目标格所在房间的实时室温、室内格数、密闭与屋顶覆盖统计、以及房间内散热器状态 |
| `lastautumn/get_heating_network_status` | 查询所有能量塔（阶段、煤量、维护度、屋顶遮挡、热输出）与供热管网供需/满足率 |
| `lastautumn/refuel_energy_tower` | （DevMode + GodMode）补满能量塔煤炭与维护度 |
| `lastautumn/set_radiator_target_temp` | 批量设定房间或全图散热器目标温度 |
| `lastautumn/set_roof_rect` | （DevMode + GodMode）无头模式下按矩形铺设/清除屋顶（等效 `Edit roof (rect)`） |
| `lastautumn/clear_radiators_in_room` | （DevMode + GodMode）清空房间内散热器以便多轮测试 |
| `lastautumn/reset_autosave_timer` | 内存中重置 `Autosaver.ticksSinceSave`，防止长时无头测试触发自动存档（避免阻塞并保护用户存档） |
| `diag/get_runtime_snapshot` | 紧凑运行时快照（tick、`meanTickMs`、各图角色工作与任务列表） |
| `diag/list_quests` / `diag/get_quest_details` | 列出任务并安全反射读取 `QuestPart` 激活状态与简单字段（排查任务链卡死） |
| `diag/get_pawn_diagnostics` / `diag/interrupt_pawn_job` | 角色深度诊断（`JobDriver`、`targetA/B/C`、`LordJob`、`ReservationManager` 预留）与强制工作打断 |
| `diag/get_things_summary` | 按 `ThingDef` 汇总地图堆数、总量与坐标样本 |
| `diag/advance_ticks_watched` | 精确推进指定 tick 数并每 30 tick 运行 `JobWatch` 检测卡死/高频重试及错误增量（配套回归脚本：`Scripts\Run-Playtest.ps1`） |

## 验收基准实测结果（100% 冰气时代 + 白幕，13×13 房间 21℃ 稳态）

测试条件（真实 159 Mod 环境，存档 `最后的秋天第二轮测试#§#新伦敦`，`RimWorld.exe -Headless`）：
- **气候状态**：Debug Action 推进冰气时代至 `100%`（`-100℃`）+ 触发白幕（`-50℃`）；全 24 小时昼夜周期室外温度波动范围 **`-147.7℃ ~ -132.7℃`**。
- **试验建筑**：满级完工能量塔（`LastAutumn_EnergyTowerComplete`，2500 heat/s，满煤满维护、上方无顶）+ 13×13 外框钢墙（内部 11×11 = 121 格）+ 完整建筑屋顶 + 供暖管道。
- **判定标准**：预热 10,000 tick 后完整运行 24 小时（62,000 tick），全天最低室温不低于 `20.5℃`（目标 `21.0℃`）。

| 等级 | 散热器型号 | 单台产热 (`energy/s`) | 单台耗热 (`heat/s`) | 24h 稳守 21℃ 最少数量 | 达标全天室温 | 少 1 台时最低室温 | 额定总耗热 (`heat/s`) |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| 基础 | 铸铁暖气片（1×1） | 25 | 25 | **38** | 21.00℃ ~ 21.00℃ | 19.01℃（37 台） | 950 |
| 基础 | 铸铁暖气片（1×2） | 60 | 60 | **16** | 21.00℃ ~ 21.00℃ | 16.27℃（15 台） | 960 |
| 基础 | 双排暖气片（2×2） | 140 | 140 | **7** | 21.00℃ ~ 21.00℃ | 9.54℃（6 台） | 980 |
| 基础 | 挂壁暖气片（1×1） | 22 | 22 | **> 40（满墙不足）** | 13.99℃ ~ 21.00℃（40 台） | — | 880 |
| 基础 | 挂壁暖气片（1×2） | 52 | 52 | **> 18（满墙不足）** | 20.00℃ ~ 21.00℃（18 台） | — | 936 |
| 高级 | 高级铸铁暖气片（1×1） | 110 | 55 | **9** | 21.00℃ ~ 21.00℃ | 13.95℃（8 台） | 495 |
| 高级 | 高级铸铁暖气片（1×2） | 260 | 130 | **4** | 21.00℃ ~ 21.00℃ | 2.91℃（3 台） | 520 |
| 高级 | 高级双排暖气片（2×2） | 600 | 300 | **2** | 21.00℃ ~ 21.00℃ | -16.96℃（1 台） | 600 |
| 高级 | 高级挂壁暖气片（1×1） | 100 | 50 | **10** | 21.00℃ ~ 21.00℃ | 16.22℃（9 台） | 500 |
| 高级 | 高级挂壁暖气片（1×2） | 230 | 115 | **5** | 21.00℃ ~ 21.00℃ | 18.42℃（4 台） | 575 |

**物理校验结论**：
- 该 13×13 普通钢墙建筑屋顶房间在最冷谷值（`-147.7℃`）稳定维持 `21℃` 的热功率门槛约为 **945–950 energy/s**（跨 10 种型号严格单调一致，如 880 energy/s 两组分别稳在 `13.95℃` / `13.99℃`，900 energy/s 两组分别稳在 `16.22℃` / `16.27℃`）。
- 仅靠基础挂壁暖气片贴满四面内墙（40 台 1×1 或 18 台 1×2）在白天（`-132.7℃`）可达 `21℃`，但夜间最冷时仍会分别跌至 `13.99℃` 与 `20.00℃`；升级至高级暖气片后，房间热负荷所需管网热源直接减半（`495–600 heat/s`），仅需 **2 台高级双排（2×2）** 或 **5 台高级挂壁（1×2）** 即可全天候稳守 `21℃`。

复现该测试只需运行：`C:\Projects\RimWorld-MCP-Bridge\Scripts\Run-RadiatorBenchmark.ps1`。
