# Prefab 俯视预览

在项目根目录运行。需要 Windows、Python 3.10+、Pillow、.NET 9 SDK、.NET 10 运行时及本机 RimWorld 1.7 Waylith。用 `--game` 指定包含 Assets.zip 和 Waylith.dll 的游戏目录。解码器使用游戏附带的 DdsFile，临时贴图在渲染结束后清除。

```powershell
python Tools/PrefabPreview/preview.py --out train.png
python Tools/PrefabPreview/preview.py --mode guards --out guards.png
python Tools/PrefabPreview/preview.py 1.7/Defs/MapPrefabs/Project141RuinsPrefab.xml --mode empty --grid --scale 32 --out ruins.png
python Tools/PrefabPreview/test_train.py
```

预览 XML 中首个朝北的 PrefabDef。坐标原点在左下角。支持 position、positions、rects、相对旋转和多格占地。E、W、G 代表工程师、工人和守军的初始位置。金圈表示完整蓝图和核心。列车测试额外检查封闭性、贯通路径、交互格和任务目标数量。

程序读取 Core、本机已安装的 DLC、项目 Def 和默认创意工坊路径中的鼠族建筑。墙门、地面、材质配色和随机贴图采用近似显示。缺失贴图用字母代替。未知 ThingDef、建筑重叠和越界会在输出图像后报告。工具不执行模组补丁、子预制件、概率抽取、天气或游戏 AI。
