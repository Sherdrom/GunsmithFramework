# GunsmithFramework

GunsmithFramework 为 Barotrauma 武器提供模块化改装、快拆、贴图合成、属性汇总、工作台制造与 NPC 预设功能。框架通过游戏官方 C# 插件加载，**制作新的武器扩展包只需编写 XML 与准备贴图，无需 LuaCs，也无需编译自己的 C# 插件**。

> 维护旧版 Lua 扩展包请查看 [Lua 接入说明](Docs/LegacyLua.md)。本页为当前 XML 配置的完整通用指南。

## 目录

- [核心概念](#核心概念)
- [安装启用与按键设置](#安装启用与按键设置)
- [快速上手：5 分钟跑通最小示例](#快速上手5-分钟跑通最小示例)
- [从零打造一把自定义改装武器](#从零打造一把自定义改装武器)
  - [1. 规划目录与 filelist.xml](#1-规划目录与-filelistxml)
  - [2. 编写武器与配件的物品 XML](#2-编写武器与配件的物品-xml)
  - [3. 定义武器与多级装配树](#3-定义武器与多级装配树)
  - [4. 贴图裁切、坐标与锚点编辑器](#4-贴图裁切坐标与锚点编辑器)
  - [5. 复用默认值、挂点模板与高级规则](#5-复用默认值挂点模板与高级规则)
  - [6. 添加本地化文本](#6-添加本地化文本)
  - [7. 游戏内验证清单](#7-游戏内验证清单)
- [专题参考](#专题参考)
  - [多文件配置与跨包引用](#多文件配置与跨包引用)
  - [快拆槽、真实容器与 GunsmithData](#快拆槽真实容器与-gunsmithdata)
  - [枪口偏移、火焰粒子与下挂武器](#枪口偏移火焰粒子与下挂武器)
  - [工作台限制与加工台配方](#工作台限制与加工台配方)
  - [NPC 预设](#npc-预设)
  - [本地化查找顺序](#本地化查找顺序)
  - [属性修正（Stats）](#属性修正stats)
  - [XML 元素与属性速查](#xml-元素与属性速查)
- [存档、联机与排错](#存档联机与排错)
- [工程与构建](#工程与构建)

---

## 核心概念

整个配置体系只有四个核心元素：

```text
Weapon（武器本体：画布、枪身贴图、容器快拆槽、顶层挂点）
  └── Mount（挂点：定义 id、坐标 anchor、接受的标签 accepts，可选必填 required / 快拆 quick）
        └── Part（部件：提供标签 tags，默认绑定同名游戏物品，可带贴图、属性与下一级 Mount）
```

- **路径所见即所得**：从武器顶层挂点开始，用 `/` 逐级连接挂点 `id`（例如 `barrel/muzzle`）。改装界面、NPC 预设和存档共用同一条路径。
- **单轨标签匹配**：`Mount.accepts` 与 `Part.tags` 只要有任意一个相同标签（区分大小写），且满足包引用权限，部件就能装入该挂点。
- **默认同名绑定**：`<Part id="my_barrel" ... />` 默认绑定游戏物品 `identifier="my_barrel"`；只有绑定异名物品（`item="..."`）或虚拟件（`virtual="true"`）时才需要额外写属性。
- **自动复用物品名**：真实部件在未写自定义名称时，会自动回退到物品的 `entityname.<物品ID>`，不需要把同一份名字在语言文件里抄两遍。

---

## 安装启用与按键设置

在游戏模组列表中启用：
1. 游戏官方 C# 插件支持；
2. **GunsmithFramework**；
3. 至少一个提供改装武器的扩展包。

联机时，客户端与服务端需使用相同版本的框架和扩展包。框架本身不向游戏添加武器。

| 操作 | 默认按键 | 生效条件 |
| --- | --- | --- |
| 打开完整改装界面 | **F1** | 手持已配置的武器；标记了 `requiresWorkbench="true"` 的武器需从加工台打开 |
| 打开快拆界面 | **Shift + F1** | 当前装配树上存在已绑定的快拆挂点；否则按完整改装规则处理 |

同时手持两把可改装武器时优先选择右手。可在游戏内的插件设置页面中选中 **GunsmithFramework** 重新录入按键（快拆只需录入主键，`Shift` 由框架自动检测，按 `Esc` 取消）。

[ConfigClient.xml](ConfigClient.xml) 提供默认键位；玩家修改后的键位保存在存档目录的 `ModData/GunsmithFramework/GunsmithFrameworkSettings.xml`，仅对本机生效。

---

## 快速上手：5 分钟跑通最小示例

最快的上手方式是把仓库中的 [Examples/ThirdPartyXml](Examples/ThirdPartyXml) 复制到 `LocalMods` 目录下（与 `GunsmithFramework` 平级），在游戏里启用 **Gunsmith XML Example**。它直接复用原版步枪和瞄具，无需自备贴图。

```text
LocalMods/
├── GunsmithFramework/
└── ThirdPartyXml/
    ├── filelist.xml
    ├── Items.xml
    ├── Gunsmith.xml
    └── English.xml
```

### 1. 注册清单（`filelist.xml`）

```xml
<?xml version="1.0" encoding="utf-8"?>
<contentpackage name="Gunsmith XML Example" modversion="1.0.0" corepackage="False" gameversion="1.15.40.2">
  <Dependency identifier="GunsmithFramework" names="GunsmithFramework" ids="3827696145" order="Above" />
  <Item file="%ModDir%/Items.xml" />
  <Text file="%ModDir%/English.xml" />
  <GunsmithConfig file="%ModDir%/Gunsmith.xml" />
</contentpackage>
```

> 依赖中的 `order="Above"` 必须保留，确保游戏在解析你的 `<GunsmithConfig />` 前已加载框架注册的内容类型。

### 2. 给武器加上存档组件（`Items.xml`）

```xml
<?xml version="1.0" encoding="utf-8"?>
<Items>
  <Item identifier="gf_example_rifle" variantof="rifle">
    <GunsmithData quickslotstart="2" />
  </Item>
</Items>
```

原版 `rifle` 的 0、1 号容器槽分别用于弹药与手电，附件槽从索引 `2` 开始，因此设置 `quickslotstart="2"`。

### 3. 定义武器、挂点与部件（`Gunsmith.xml`）

```xml
<?xml version="1.0" encoding="utf-8"?>
<GunsmithConfig package="example">
  <Weapon id="gf_example_rifle" canvas="200,55" rootSocket="100,14">
    <Visual texture="Content/Items/Weapons/weapons_new.png" order="10"
            source="254,2,200,55" attachPoint="100,14" />
    <QuickSlot key="optic" slot="2" showWhenContained="scope" />
    <Mount id="top" accepts="example_optic" anchor="-10,-14" quick="optic" />
  </Weapon>

  <Part id="example_scope" tags="example_optic" category="sight" item="scope">
    <Stats Ergonomics="-3" RangedSpreadReduction="0.05" />
  </Part>

  <NpcPreset id="example_marksman" weapon="gf_example_rifle">
    <Install path="top" part="example_scope" />
  </NpcPreset>
</GunsmithConfig>
```

### 4. 提供名称并验证（`English.xml`）

```xml
<?xml version="1.0" encoding="utf-8"?>
<infotexts language="English" nowhitespace="false">
  <entityname.gf_example_rifle>Gunsmith Example Rifle</entityname.gf_example_rifle>
  <example.gunsmith.slot.top>Optic</example.gunsmith.slot.top>
  <example.gunsmith.category.sight>Sights</example.gunsmith.category.sight>
</infotexts>
```

这三条文本键是怎么拼出来的？对照上面的 `Gunsmith.xml` 一一对应就能看懂：

- **前缀 `example.gunsmith`**：来自 `<GunsmithConfig package="example">`。只要没写 `localizationPrefix`，框架默认用 `<package>.gunsmith` 当作前缀。
- **`<entityname.gf_example_rifle>`**：Barotrauma 原版物品名，对应 `Items.xml` 里的 `identifier="gf_example_rifle"`。
- **`<example.gunsmith.slot.top>`**：**`前缀 + .slot. + 挂点 id`**，对应 `<Mount id="top" ... />`，决定这个挂点在改装界面里叫什么。
- **`<example.gunsmith.category.sight>`**：**`前缀 + .category. + 分类名`**，对应 `<Part ... category="sight" ... />`，决定这类配件在加工台枪匠分页里的分组标题。
- **为什么没写瞄具名称？** 因为 `example_scope` 绑定了真实物品 `item="scope"`，框架会自动复用游戏已有的 `entityname.scope`。只有在想覆盖物品原名，或它是虚拟件（`virtual="true"`）时，才需要写 `<example.gunsmith.part.部件ID>`。

进入游戏测试：
1. 在控制台执行 `GunsmithFrameworkValidate`，确认 `0 errors` 且武器数不为 0。
2. 生成 `gf_example_rifle` 和 `scope`，手持步枪按 **F1** 装上瞄具。
3. 按 **Shift + F1** 检查快拆界面与武器容器第 2 槽是否同步。

---

## 从零打造一把自定义改装武器

下面以一个虚构的扩展包 **`my_armory`** 和一把自定义卡宾枪 **`my_carbine`** 为例，完整演示如何做出一把支持换枪管、换护木、装消音器（带枪口偏移）、装瞄具（可快拆）、带双改装芯片槽的自定义武器。

### 1. 规划目录与 `filelist.xml`

当配件较多时，推荐按武器和部件拆成多个 XML 文件。**同一个 Mod 下，只需在一个入口文件写 `package="..."`（和可选的 `localizationPrefix`），其余文件写裸 `<GunsmithConfig>` 即可自动归入同一个包。**

```text
LocalMods/MyArmory/
├── filelist.xml
├── Items/
│   ├── Carbine.xml          # 武器物品定义
│   └── Parts.xml            # 部件物品与制造配方
├── Gunsmith/
│   ├── Carbine.xml          # 入口配置（声明 package）与武器装配树
│   ├── Barrels.xml          # 枪管部件
│   ├── Handguards.xml       # 护木部件与挂点模板
│   └── Attachments.xml      # 枪口、瞄具、芯片等通用配件
├── Sprites/
│   ├── carbine_body.png
│   ├── barrels.png
│   ├── handguards.png
│   └── attachments.png
└── Texts/
    ├── Chinese.xml
    └── English.xml
```

在 `filelist.xml` 中逐一登记：

```xml
<?xml version="1.0" encoding="utf-8"?>
<contentpackage name="My Armory" modversion="1.0.0" corepackage="False" gameversion="1.15.40.2">
  <Dependency identifier="GunsmithFramework" names="GunsmithFramework" ids="3827696145" order="Above" />

  <Item file="%ModDir%/Items/Carbine.xml" />
  <Item file="%ModDir%/Items/Parts.xml" />

  <GunsmithConfig file="%ModDir%/Gunsmith/Carbine.xml" />
  <GunsmithConfig file="%ModDir%/Gunsmith/Barrels.xml" />
  <GunsmithConfig file="%ModDir%/Gunsmith/Handguards.xml" />
  <GunsmithConfig file="%ModDir%/Gunsmith/Attachments.xml" />

  <Text file="%ModDir%/Texts/Chinese.xml" />
  <Text file="%ModDir%/Texts/English.xml" />
</contentpackage>
```

### 2. 编写武器与配件的物品 XML

#### 武器物品（`Items/Carbine.xml`）

武器仍是标准的 Barotrauma `<Item>`，只需额外做好三件事：
1. 在 `<Item>` 下添加 `<GunsmithData quickslotstart="1" />`（本例中槽 `0` 留给弹匣，快拆槽从 `1` 开始）；
2. `<ItemContainer>` 只需定义好原有弹匣槽，后续快拆槽由框架根据 `<QuickSlot>` 自动补齐容量与允许列表；
3. 若希望开火火光跟随动态枪口，给对应的开火粒子 `<StatusEffect>` 加上 `statuseffecttags="Gunsmith_BarrelParticle"`。

```xml
<?xml version="1.0" encoding="utf-8"?>
<Items>
  <Item identifier="my_carbine" category="Weapon" tags="mediumitem,weapon,gun" scale="0.5">
    <Sprite texture="%ModDir%/Sprites/carbine_body.png" sourcerect="0,0,160,64" depth="0.55" origin="0.5,0.5" />
    <Body width="150" height="45" density="25" />

    <Holdable slots="RightHand+LeftHand" controlpose="true" holdpos="40,-10" aimpos="55,2" handle1="-30,-10" handle2="25,5" />

    <RangedWeapon barrelpos="70,8" spread="8" unskilledspread="16" reload="0.12">
      <StatusEffect type="OnUse" target="This" statuseffecttags="Gunsmith_BarrelParticle">
        <ParticleEmitter particle="muzzleflash" particleamount="1" />
        <ParticleEmitter particle="spark" particleamount="3" />
      </StatusEffect>
      <StatusEffect type="OnUse" target="Contained" targetslot="0">
        <Use />
      </StatusEffect>
    </RangedWeapon>

    <ItemContainer capacity="1" maxstacksize="1" hideitems="true">
      <Containable items="smgmagazine" />
    </ItemContainer>

    <!-- 槽 0 是弹匣，槽 1 起交给 Gunsmith 快拆管理 -->
    <GunsmithData quickslotstart="1" />
  </Item>
</Items>
```

#### 配件物品（`Items/Parts.xml`）

普通配件只是普通 Barotrauma 物品，**不需要加 `<GunsmithData>`**。只要给配件写好 `<Fabricate>`，它就会在选枪后自动出现在加工台的枪匠分类里：

```xml
<?xml version="1.0" encoding="utf-8"?>
<Items>
  <Item identifier="my_barrel_short" category="Misc" tags="smallitem" scale="0.5">
    <Sprite texture="%ModDir%/Sprites/barrels.png" sourcerect="0,0,90,18" depth="0.55" origin="0.5,0.5" />
    <Body width="45" height="10" density="20" />
    <Holdable slots="Any" />
    <Fabricate suitablefabricators="fabricator" requiredtime="8">
      <RequiredItem identifier="steel" />
    </Fabricate>
  </Item>

  <Item identifier="my_barrel_long" variantof="my_barrel_short" />
  <Item identifier="my_handguard_short" variantof="my_barrel_short" />
  <Item identifier="my_handguard_long" variantof="my_barrel_short" />
  <Item identifier="my_suppressor" variantof="my_barrel_short" />
  <Item identifier="my_red_dot" variantof="my_barrel_short" />
  <Item identifier="my_chip_stability" variantof="my_barrel_short" />
</Items>
```

### 3. 定义武器与多级装配树

#### 武器入口（`Gunsmith/Carbine.xml`）

`<Weapon>` 直接作为装配树根节点：
- `canvas="320,120"` 定义合成整枪贴图的画布像素尺寸；
- `rootSocket="120,60"` 定义枪身在画布上的锚点；
- `<Visual>` 绘制固定枪身，`<Stats>` 可给枪身提供基础属性；
- `<QuickSlot>` 集中声明这把武器的容器快拆槽；
- `<Mount>` 定义顶层挂点，其中 `required="true"` 表示拆空后禁止开火。

```xml
<?xml version="1.0" encoding="utf-8"?>
<GunsmithConfig package="my_armory" localizationPrefix="my_armory.gunsmith">
  <!-- 短枪管装不下长护木：按标签双向互斥 -->
  <Conflict a="carbine_barrel_short" b="carbine_handguard_long" />

  <Weapon id="my_carbine" canvas="320,120" rootSocket="120,60">
    <Visual texture="%ModDir%/Sprites/carbine_body.png" source="0,0,160,64" attachPoint="80,32" order="20" />
    <Stats Ergonomics="50" />

    <!-- 预览、背包图标与手持外观微调 -->
    <Preview padding="8" />
    <Inventory scale="0.45" rotation="45" padding="4" />
    <World scale="1" offset="12,-4" />

    <!-- 容器槽 1 绑定瞄具，槽 2 绑定枪口，槽 3 绑定侧导轨 -->
    <QuickSlot key="optic" slot="1" showWhenContained="scope" />
    <QuickSlot key="muzzle" slot="2" />
    <QuickSlot key="side_rail" slot="3" />

    <!-- 顶层挂点 -->
    <Mount id="barrel" accepts="carbine_barrel" default="my_barrel_short" required="true" anchor="58,-4" />
    <Mount id="handguard" accepts="carbine_handguard" default="my_handguard_short" anchor="58,-4" />
    <Mount id="optic" accepts="carbine_optic" anchor="-8,-26" quick="optic" />
    <Mount id="chip_a" accepts="weapon_chip" anchor="0,0" />
    <Mount id="chip_b" accepts="weapon_chip" anchor="0,0" />
  </Weapon>
</GunsmithConfig>
```

> **如果机匣本身也要可更换？** 省略 `<Weapon>` 里的 `<Visual>`，把机匣改成普通挂点即可，例如 `<Mount id="receiver" accepts="carbine_receiver" default="my_receiver_std" required="true" anchor="0,0" />`。

#### 多级子挂点：枪管 → 枪口（`Gunsmith/Barrels.xml`）

枪管装在武器的 `barrel` 挂点上，自身又提供 `muzzle` 挂点，因此枪口完整路径天然就是 `barrel/muzzle`。拆掉枪管时，`barrel/muzzle` 会一并移除。

```xml
<?xml version="1.0" encoding="utf-8"?>
<GunsmithConfig>
  <Defaults tags="carbine_barrel" category="barrel">
    <Visual texture="%ModDir%/Sprites/barrels.png" order="15" />
  </Defaults>

  <Part id="my_barrel_short" tags="carbine_barrel,carbine_barrel_short">
    <Stats Ergonomics="10" RangedSpreadReduction="-0.05" />
    <Visual source="0,0,90,18" attachPoint="4,9" />
    <Mount id="muzzle" accepts="carbine_muzzle" anchor="86,0" quick="muzzle" />
  </Part>

  <Part id="my_barrel_long">
    <Stats Ergonomics="-8" RangedSpreadReduction="0.12" />
    <Visual source="0,24,130,18" attachPoint="4,9" />
    <Mount id="muzzle" accepts="carbine_muzzle" anchor="126,0" quick="muzzle" />
  </Part>
</GunsmithConfig>
```

> 注意：`Defaults` 的 `tags` 会被部件上显式写的 `tags` 整体替换，因此 `my_barrel_short` 需要写全 `carbine_barrel,carbine_barrel_short`。

#### 挂点模板与复用（`Gunsmith/Handguards.xml`）

```xml
<?xml version="1.0" encoding="utf-8"?>
<GunsmithConfig>
  <Defaults tags="carbine_handguard" category="handguard">
    <Visual texture="%ModDir%/Sprites/handguards.png" order="25" />
  </Defaults>

  <!-- MountTemplate 在整个逻辑包内共享，其他 XML 文件也可以 UseMounts -->
  <MountTemplate id="carbine_side_rail">
    <Mount id="side_rail" accepts="rail_accessory" anchor="42,0" quick="side_rail" />
  </MountTemplate>

  <Part id="my_handguard_short">
    <Stats Ergonomics="6" />
    <Visual source="0,0,72,26" attachPoint="2,13" />
    <UseMounts template="carbine_side_rail" />
  </Part>

  <Part id="my_handguard_long" tags="carbine_handguard,carbine_handguard_long">
    <Stats Ergonomics="-4" WeaponsSkillBonus="10" />
    <Visual source="0,32,108,26" attachPoint="2,13" />
    <UseMounts template="carbine_side_rail" />
  </Part>
</GunsmithConfig>
```

#### 异名物品、枪口偏移与双槽唯一件（`Gunsmith/Attachments.xml`）

```xml
<?xml version="1.0" encoding="utf-8"?>
<GunsmithConfig>
  <!-- 枪口：muzzleOffset 把枪口火焰出口从挂点再向右移 32 像素 -->
  <Part id="my_suppressor" tags="carbine_muzzle" category="muzzle" muzzleOffset="32,0">
    <Stats Ergonomics="-10" SoundRangeMultiplier="-0.7" />
    <Visual texture="%ModDir%/Sprites/attachments.png" source="0,0,40,14" attachPoint="2,7" order="18" />
  </Part>

  <!-- 瞄具：同名绑定 my_red_dot -->
  <Part id="my_red_dot" tags="carbine_optic" category="optic">
    <Stats RangedSpreadReduction="0.08" />
    <Visual texture="%ModDir%/Sprites/attachments.png" source="0,20,34,20" attachPoint="17,18" order="30" />
  </Part>

  <!-- 复用原版瞄具：item="scope" 指定异名游戏物品 -->
  <Part id="my_vanilla_scope" tags="carbine_optic" category="optic" item="scope">
    <Stats Ergonomics="-4" RangedSpreadReduction="0.15" />
    <Visual texture="Content/Items/Tools/tools.png" source="80,256,64,16" attachPoint="32,14" order="30" />
  </Part>

  <!-- 芯片：无 Visual（纯属性件），unique="true" 防止 chip_a 与 chip_b 同时装同一块芯片 -->
  <Part id="my_chip_stability" tags="weapon_chip" category="chip" unique="true">
    <Stats RangedSpreadReduction="0.1" />
  </Part>
</GunsmithConfig>
```

### 4. 贴图裁切、坐标与锚点编辑器

所有坐标均使用画布像素坐标系：**向右为 +X，向下为 +Y**，二维点写作 `X,Y`（支持负数与小数），裁切框写作 `X,Y,宽,高`（四个整数，宽高必须大于 0）。

#### 图层怎么对齐（3 步口算）

以 `my_carbine` 装上 `my_red_dot` 为例（缩放均为 1）：
1. **枪身图层左上角** = `rootSocket - attachPoint` = `(120, 60) - (80, 32)` = `(40, 28)`
2. **`optic` 挂点坐标** = `rootSocket + anchor` = `(120, 60) + (-8, -26)` = `(112, 34)`
3. **瞄具图层左上角** = `挂点坐标 - 瞄具 attachPoint` = `(112, 34) - (17, 18)` = `(95, 16)`

- 若图层超出画布边缘会被裁切：增大 `Weapon.canvas` 并相应平移 `rootSocket` 留出边距。
- 如不想用 `attachPoint`，可改写 `relativeOffset="X,Y"` 直接指定图层左上角相对锚点的偏移（两者二选一）。
- 当父图层带 `scale` 时，子挂点 `anchor` 会先乘以父图层 `scale`；若父图层使用 `relativeOffset`，则从 `父锚点 + relativeOffset + anchor * scale` 计算。
- `order` 越小越先绘制（位于底层），`Mount.order` 可按位置覆盖装入部件的图层顺序。

#### 使用内置锚点编辑器

不需要纯手算坐标：直接用浏览器打开 [GunsmithAnchorEditor/index.html](GunsmithAnchorEditor/index.html)，导入你的贴图或整个 Mod 目录，在画布上点选裁切框、`rootSocket`、`attachPoint` 和各级 `anchor`，即可导出对应格式的 `Weapon`、`Part`、`Mount` XML 片段。编辑器只读取本地文件，不会自动改写你的源文件。

### 5. 复用默认值、挂点模板与高级规则

- **文件级 `<Defaults>`**：每个文件最多一个，可为本文件内的 `<Part>` 提供默认 `tags`、`category`、`virtual`，以及已有 `<Visual>` 的 `texture`、`order`、`scale`。没有 `<Visual>` 的纯属性部件不会凭空长出图层。
- **包级 `<MountTemplate>`**：在包内任意 XML 定义，通过 `<UseMounts template="模板ID" />` 在 `Weapon` 或 `Part` 中按位置展开。模板不可嵌套，展开后同级挂点 `id` 不能重复。
- **拆空占位件 `empty`**：给挂点设置 `empty="my_empty_placeholder"`，指向一个兼容的虚拟件（`virtual="true"`）。玩家拆空该槽时会装入该占位件（常用于“拆掉后照门后，底座导轨仍需继续提供瞄具挂点”的场景）。注意占位件算作已安装，若希望拆空后禁止开火，请不要为该 `required="true"` 挂点配置 `empty`。
- **互斥规则**：
  - 同把武器禁止重复安装同一部件：`Part` 上写 `unique="true"`；
  - 两个具体部件互斥：`Part` 上写 `excludes="partA,partB"`（只需单向声明，自动双向生效）；
  - 两类标签互斥：在 `<GunsmithConfig>` 下写 `<Conflict a="tagA" b="tagB" />`（自动双向生效，作用于本包及导入本包的武器）。

### 6. 添加本地化文本

文本键的拼接规则很固定（本例入口文件写了 `localizationPrefix="my_armory.gunsmith"`，若省略则默认是 `<package>.gunsmith`）：
- **物品名 / 真实部件名**：`entityname.<物品ID>`（真实部件会自动复用它，不用再写一份 `part.*`）；
- **挂点名**：`<前缀>.slot.<Mount.id>`（对应改装界面里的槽位名）；
- **加工台分组名**：`<前缀>.category.<Part.category>`（省略 `category` 时取 `Part.tags` 的第一项）；
- **虚拟件或改名覆盖**：`<前缀>.part.<Part.id>`（或在 XML 上直接写 `nameKey="..."`）。

```xml
<?xml version="1.0" encoding="utf-8"?>
<infotexts language="Simplified Chinese" nowhitespace="true">
  <!-- 武器与配件物品名（游戏原版与枪匠部件列表共用） -->
  <entityname.my_carbine>自定义卡宾枪</entityname.my_carbine>
  <entityname.my_barrel_short>短枪管</entityname.my_barrel_short>
  <entityname.my_barrel_long>长枪管</entityname.my_barrel_long>
  <entityname.my_handguard_short>短护木</entityname.my_handguard_short>
  <entityname.my_handguard_long>长护木</entityname.my_handguard_long>
  <entityname.my_suppressor>消音器</entityname.my_suppressor>
  <entityname.my_red_dot>红点瞄具</entityname.my_red_dot>
  <entityname.my_chip_stability>稳定芯片</entityname.my_chip_stability>

  <!-- 挂点名（格式：前缀.slot.挂点ID） -->
  <my_armory.gunsmith.slot.barrel>枪管</my_armory.gunsmith.slot.barrel>
  <my_armory.gunsmith.slot.handguard>护木</my_armory.gunsmith.slot.handguard>
  <my_armory.gunsmith.slot.optic>瞄具位</my_armory.gunsmith.slot.optic>
  <my_armory.gunsmith.slot.muzzle>枪口</my_armory.gunsmith.slot.muzzle>
  <my_armory.gunsmith.slot.side_rail>侧导轨</my_armory.gunsmith.slot.side_rail>
  <my_armory.gunsmith.slot.chip_a>芯片槽 A</my_armory.gunsmith.slot.chip_a>
  <my_armory.gunsmith.slot.chip_b>芯片槽 B</my_armory.gunsmith.slot.chip_b>

  <!-- 加工台枪匠分类名（格式：前缀.category.分类名） -->
  <my_armory.gunsmith.category.barrel>枪管</my_armory.gunsmith.category.barrel>
  <my_armory.gunsmith.category.handguard>护木</my_armory.gunsmith.category.handguard>
  <my_armory.gunsmith.category.muzzle>枪口装置</my_armory.gunsmith.category.muzzle>
  <my_armory.gunsmith.category.optic>光学瞄具</my_armory.gunsmith.category.optic>
  <my_armory.gunsmith.category.chip>改装芯片</my_armory.gunsmith.category.chip>
</infotexts>
```

### 7. 游戏内验证清单

1. 启动游戏并开启你的扩展包，先检查控制台是否有 XML 载入错误。
2. 执行 `GunsmithFrameworkValidate`，确认 `0 errors` 且识别到的武器数包含你的新枪。
3. 生成武器与配件，逐项测试：
   - **F1 完整改装**：检查顶层挂点、进入 `barrel` 查看子挂点 `muzzle`、拆下 `required="true"` 的枪管确认无法开火、测试短枪管与长护木互斥、测试双芯片槽 `unique="true"` 防重复；
   - **Shift + F1 快拆**：确认瞄具/枪口与武器容器对应槽位实时同步；
   - **加工台**：把枪拖入枪匠分类页，确认所有兼容配件都能按 `category` 分类显示；
   - **重读存档**：执行 `GunsmithFrameworkDebugState`，保存重载后再核对一次外观与装配状态。

---

## 专题参考

### 多文件配置与跨包引用

- **同 Mod 自动归组**：同一 `ContentPackage` 下，只要任意一份文件写了 `package="my_armory"`，其他裸 `<GunsmithConfig>` 文件会自动归入该包（无论 `filelist.xml` 登记顺序）。如果整 Mod 都未写 `package`，框架自动将 Mod 名称转小写、非字母数字替换为 `_` 生成默认包名；建议对外共享的包显式指定稳定的 `package`。
- **同包属性共享**：`localizationPrefix`、`imports`、`override` 属于逻辑包级，同包多份文件若重复声明必须保持一致，否则报错。
- **跨包引用 `imports`**：默认只能使用同包部件。若本包武器需要兼容其他扩展包的部件，在包头写 `imports="other_optics,other_stocks"`（并在 `filelist.xml` 中声明对这些 Mod 的依赖）。导入权限以武器所在包为准，同时作用于候选部件、默认件、加工台配方和 NPC 预设。
- **覆盖 `override="true"`**：跨包出现同名定义默认报错；仅补丁包应开启 `override="true"` 覆盖先加载的同名定义。
- **命名约束**：`Weapon`、`Part`、`Mount`、`MountTemplate`、`NpcPreset` 的 `id` 不可包含 `| ; , : / ~ =`，且 `__empty` 为系统保留值。

### 快拆槽、真实容器与 `GunsmithData`

接通快拆只需两边对接：
1. 挂点上写 `quick="optic"`（不同父件的挂点可以共用同一个 `quick` 键）；
2. 武器下写 `<QuickSlot key="optic" slot="1" />`（槽号范围 `0..255`，同一武器内不可重复）。

框架会从武器出发遍历所有可达的兼容分支，把能装进该快拆键的真实物品自动汇总并注册到对应容器槽的允许列表中，并自动扩充 `ItemContainer` 容量与隐藏子容器（保留原有槽位的位置和特效）。

| `QuickSlot` 属性 | 说明 |
| --- | --- |
| `key` | 必填，与 `Mount.quick` 对应 |
| `slot` | 必填，武器容器槽索引（`0..255`），建议从武器已有槽位之后连续编号 |
| `itemPosOffset` | 可选，微调真实附件在容器中的显示偏移（`X,Y`） |
| `rotation` | 可选，微调真实附件旋转角度（度） |
| `showWhenContained` | 可选，逗号分隔的物品 identifier 列表；装入这些物品时显示该原生容器槽 |

| `GunsmithData` 属性 | 默认值与行为 |
| --- | --- |
| `quickslotstart` | 有快拆绑定时默认 `1`。指定从哪个容器槽索引开始接管快拆子容器 |
| `quickslotmax` | 已注册 `<QuickSlot>` 时自动取最大 `slot`；无注册绑定时才读取此属性 |
| `quickslotitems` | 可选，手动指定所有快拆槽共用的物品 identifier 列表，优先于标签和自动推导 |
| `quickslottags` | 可选，手动指定所有快拆槽共用的物品标签，优先于 `Weapon.quickSlotTags` 并覆盖自动推导 |
| `savedstate` | 框架读写的装配状态 JSON，请勿手工填写初始装配（默认件应写在 `Mount.default`） |

### 枪口偏移、火焰粒子与下挂武器

| `Mount.quick` 键 | 行为 |
| --- | --- |
| `muzzle` | 注册为主枪口 `primary`。若已装部件声明了 `muzzleOffset="X,Y"`，出口在挂点基础上叠加该偏移；否则直接使用挂点坐标 |
| `lower_rail` | 适配 Vanilla-Components-Expanded（VCE）下挂武器。仅当已装部件声明了 `muzzleOffset` 时注册下挂枪口，否则回退主枪口 |

给武器 `RangedWeapon` 中需要跟随动态枪口的粒子效果加上 `statuseffecttags="Gunsmith_BarrelParticle"`，抛壳和音效留在独立 `StatusEffect` 中即可。保留原版 `barrelpos` 作为无动态枪口时的回退位置。

### 工作台限制与加工台配方

- **强制工作台改装**：在 `<Weapon>` 上写 `requiresWorkbench="true"`，完整改装只能从加工台进入（快拆仍可随时使用）。
- **自定义加工台**：原版 `fabricator` 默认启用枪匠分类；自定义加工台在 `<Fabricator>` 组件上添加 `gunsmithframeworkbutton="true"` 即可启用：
  ```xml
  <Fabricator canbeselected="true" gunsmithframeworkbutton="true" />
  ```
- **配方筛选规则**：把枪拖入加工台枪匠分类的枪械槽后，框架沿该枪所有可达挂点收集真实配件物品，按 `Part.category` 分组展示（仅显示当前加工台有配方的物品；即使尚未安装中间导轨，也可提前制造后续配件）。

### NPC 预设

在 `<GunsmithConfig>` 下声明 `<NpcPreset>`：

```xml
<NpcPreset id="carbine_specops" weapon="my_carbine">
  <Install path="barrel" part="my_barrel_long" />
  <Install path="barrel/muzzle" part="my_suppressor" />
  <Install path="optic" part="my_red_dot" />
  <Install path="handguard" part="__empty" />
</NpcPreset>
```

在 NPC 装备 XML 的武器节点上引用：

```xml
<Item identifier="my_carbine" gunsmithpreset="carbine_specops" />
```

- 预设在默认装配树基础上按路径从浅到深依次应用；
- `part="__empty"` 表示明确拆空该槽（若挂点定义了 `empty`，则填入对应虚拟占位件）；
- 只要预设中任一条路径/部件无效或触发互斥，整套预设会回滚到应用前状态；已有非空存档的武器自动跳过预设；
- 快拆槽对应的真实物品由单机或服务端按需生成，**不要**同时在 NPC 武器容器内手动塞入同一个附件。

### 本地化查找顺序

包的默认前缀为 `<package>.gunsmith`，可在 `<GunsmithConfig>`、`<Weapon>` 或 `<Part>` 上通过 `localizationPrefix` 覆盖。下表中的 `prefix` 表示最终生效的前缀：

| 显示位置 | 查找顺序 |
| --- | --- |
| 部件名 | 显式 `Part.nameKey` → 已定义的 `prefix.part.<部件ID>` → 真实物品的 `entityname.<物品ID>`（虚拟件保留 `prefix.part.<部件ID>`） |
| 挂点名 | 显式 `Mount.nameKey` → `prefix.slot.<挂点ID>` → `prefix.path.<挂点ID>`（均未定义时保留 `slot` 键） |
| 快拆挂点名 | 显式 `Mount.quickNameKey` → 沿用普通挂点名 |
| 加工台分类名 | `prefix.category.<分类>` → `prefix.slot.<分类>` → `prefix.path.<分类>`（均未定义时保留 `category` 键） |
| 属性提示 | 先查武器或部件前缀下的 `prefix.stattypes.<属性名>`，再回退框架内置译文 |

### 属性修正（`Stats`）

`<Weapon>` 和 `<Part>` 均可包含一个 `<Stats />` 节点，将属性名与数值写成属性。属性名**区分大小写**，值必须为有限数值，未知属性名会导致配置校验失败。

```xml
<Stats Ergonomics="5" RangedSpreadReduction="0.1" WeaponsSkillBonus="10" />
```

| 属性类型 | 示例 | 写法 |
| --- | --- | --- |
| 框架自有属性 | `Ergonomics="5"` | 操控值（影响抬枪速度），支持正负值 |
| 百分比类属性 | `RangedSpreadReduction="0.1"` | 写小数（`0.1` 表示 +10%），汇总后下限为 −100% |
| 平值类属性 | `WeaponsSkillBonus="10"` | 直接写点数。包含所有 `SkillBonus` / `SkillOverride` 结尾属性及 `ExtraLevelGain`、`ExtraMissionCount`、`ExtraSpecialSalesCount`、`MaxAttachableCount`、`LockedTalents`、`InventoryExtraStackSize` |

<details>
<summary>展开查看完整支持的 Stats 键列表（共 84 项）</summary>

#### 框架自有
`Ergonomics`

#### 战斗与武器
`AttackMultiplier`, `TeamAttackMultiplier`, `RangedAttackSpeed`, `RangedAttackMultiplier`, `RangedSpreadReduction`, `MeleeAttackSpeed`, `MeleeAttackMultiplier`, `NaturalMeleeAttackMultiplier`, `NaturalRangedAttackMultiplier`, `AimWobble`, `DualWieldingPenaltyReduction`, `TurretAttackSpeed`, `TurretPowerCostReduction`, `TurretChargeSpeed`, `ExplosionRadiusMultiplier`, `ExplosionDamageMultiplier`, `BallastFloraDamageMultiplier`

#### 移动、生存与感知
`MaximumHealthMultiplier`, `MovementSpeed`, `WalkingSpeed`, `SwimmingSpeed`, `PropulsionSpeed`, `FlowResistance`, `HoldBreathMultiplier`, `SoundRangeMultiplier`, `SightRangeMultiplier`, `BuffDurationMultiplier`, `DebuffDurationMultiplier`, `MedicalItemEffectivenessMultiplier`, `MedicalItemApplyingMultiplier`, `BuffItemApplyingMultiplier`, `PoisonMultiplier`, `CPRBoost`

#### 技能加成、覆盖与成长
`ElectricalSkillBonus`, `HelmSkillBonus`, `MechanicalSkillBonus`, `MedicalSkillBonus`, `WeaponsSkillBonus`, `ElectricalSkillOverride`, `HelmSkillOverride`, `MechanicalSkillOverride`, `MedicalSkillOverride`, `WeaponsSkillOverride`, `SkillGainSpeed`, `ExtraLevelGain`, `ElectricalSkillGainSpeed`, `HelmSkillGainSpeed`, `MechanicalSkillGainSpeed`, `MedicalSkillGainSpeed`, `WeaponsSkillGainSpeed`, `ExperienceGainMultiplier`, `MissionExperienceGainMultiplier`, `Apprenticeship`, `LockedTalents`

#### 维修、制造与工程
`RepairSpeed`, `MechanicalRepairSpeed`, `ElectricalRepairSpeed`, `MaxRepairConditionMultiplierMechanical`, `MaxRepairConditionMultiplierElectrical`, `DeconstructorSpeedMultiplier`, `RepairToolStructureRepairMultiplier`, `RepairToolStructureDamageMultiplier`, `RepairToolDeattachTimeMultiplier`, `IncreaseFabricationQuality`, `FabricationSpeed`, `GeneticMaterialRefineBonus`, `GeneticMaterialTaintedProbabilityReductionOnCombine`, `TinkeringDuration`, `TinkeringStrength`, `TinkeringDamage`

#### 经济、任务与物品栏
`ReputationGainMultiplier`, `ReputationLossMultiplier`, `MissionMoneyGainMultiplier`, `ExtraMissionCount`, `ExtraSpecialSalesCount`, `StoreSellMultiplier`, `StoreBuyMultiplierAffiliated`, `StoreBuyMultiplier`, `ShipyardBuyMultiplierAffiliated`, `ShipyardBuyMultiplier`, `HireCostMultiplier`, `MaxAttachableCount`, `InventoryExtraStackSize`

</details>

### XML 元素与属性速查

| 元素 | 所属父级 | 必填属性 | 可选属性 | 允许子元素 |
| --- | --- | --- | --- | --- |
| `GunsmithConfig` | 根节点 | — | `package`, `localizationPrefix`, `imports`, `override` | `Defaults`, `MountTemplate`, `Conflict`, `Weapon`, `Part`, `NpcPreset` |
| `Defaults` | `GunsmithConfig` | — | `tags`, `category`, `virtual` | `Visual`（仅 `texture`, `order`, `scale`） |
| `MountTemplate` | `GunsmithConfig` | `id` | — | `Mount` |
| `Conflict` | `GunsmithConfig` | `a`, `b` | — | — |
| `Weapon` | `GunsmithConfig` | `id`, `canvas`, `rootSocket` | `requiresWorkbench`, `quickSlotTags`, `localizationPrefix` | `Visual`, `Stats`, `Preview`, `Inventory`, `World`, `QuickSlot`, `Mount`, `UseMounts` |
| `QuickSlot` | `Weapon` | `key`, `slot` | `itemPosOffset`, `rotation`, `showWhenContained` | — |
| `Preview` / `Inventory` / `World` | `Weapon` | — | `scale`, `rotation`, `padding`, `offset`（省略 `Preview` 默认 `padding="12"`，显式写 `<Preview />` 为 `0`） | — |
| `Part` | `GunsmithConfig` | `id`, `tags`（可继承） | `category`, `item`, `virtual`, `unique`, `uiOrder`, `nameKey`, `excludes`, `muzzleOffset`, `localizationPrefix` | `Visual`, `Stats`, `Mount`, `UseMounts` |
| `Mount` | `Weapon` / `Part` / `MountTemplate` | `id`, `accepts` | `default`, `empty`, `required`, `anchor`, `order`, `nameKey`, `quick`, `quickNameKey` | — |
| `UseMounts` | `Weapon` / `Part` | `template` | — | — |
| `Visual` | `Weapon` / `Part` | `texture`（可继承）, `source`, `attachPoint` 或 `relativeOffset` | `order`, `scale` | — |
| `Stats` | `Weapon` / `Part` | — | 任意支持的 Stat 键值 | — |
| `NpcPreset` | `GunsmithConfig` | `id` | `weapon` | `Install`（`path`, `part`） |

---

## 存档、联机与排错

武器的 `GunsmithData.savedstate` 使用 JSON 保存完整路径与部件 ID（显式拆空的默认件记为 `"__empty"`），单把武器状态上限为 **8192 字符**，装配树最大深度为 **32 层**。发布更新时请尽量保持已有部件 ID 与挂点路径稳定，避免影响已有存档。联机时由客户端发起换件请求，服务端校验并广播状态。

### 控制台命令

| 命令 | 用途 |
| --- | --- |
| `GunsmithFrameworkValidate` | 校验全部已载入定义、默认装配树、快拆绑定、NPC 预设与存档长度，输出错误数与已载入武器数 |
| `GunsmithFrameworkValidationSelfTest` | 自检配置解析器是否会拒绝非法定义（如同时写 `virtual="true"` 和 `item`） |
| `GunsmithFrameworkDebugState` | 在客户端输出当前手持武器的存档、装配状态与渲染状态（联机时同步向服务端请求最新状态） |

> 先看载入日志，再看 `GunsmithFrameworkValidate` 报告的武器数。**若显示 0 把武器，即使 0 errors 也说明配置根本未成功载入。**

### 常见问题排查

| 现象 | 排查顺序 |
| --- | --- |
| 游戏无法识别 `<GunsmithConfig>` | 确认已开启官方 C# 插件支持、已启用 GunsmithFramework、且 `filelist.xml` 中依赖带 `order="Above"` |
| 整份配置未生效 | 检查控制台载入报错：`filelist.xml` 路径、同包多文件的包头属性冲突、重复 ID、未知属性或非法数值 |
| 按 F1 打不开界面 | 核对武器物品 `identifier` 与 `Weapon.id` 一致；检查是否设置了 `requiresWorkbench="true"`；检查武器是否存在顶层挂点 |
| 能打开但装不上部件 | 武器物品是否添加了 `<GunsmithData />`；背包中是否有对应物品；`Mount.accepts` 与 `Part.tags` 大小写是否一致；是否跨包未写 `imports`；是否触发 `unique` / `excludes` / `Conflict` |
| 快拆打不开或槽位里放不进附件 | 检查 `Mount.quick` 与 `QuickSlot.key` 一致、提供该挂点的父件是否已安装、槽号是否冲突、`quickslotstart` 是否正确 |
| 贴图缺失或错位 | 检查贴图路径与大小写、`source` 宽高是否大于 0、`rootSocket` / `anchor` / `attachPoint` 方向（右下为正）、画布尺寸是否裁切 |
| 加工台枪匠分类为空 | 是否拖入了武器；部件是否为真实物品且具备该加工台的 `<Fabricate>` 配方；是否被搜索栏或可用性筛选隐藏 |
| NPC 没装上预设配件 | 检查 `gunsmithpreset` 名称、`NpcPreset.weapon`、路径是否从顶层挂点写起、是否与已有存档冲突 |

---

## 工程与构建

C# 插件解决方案位于 [.AssemblyCSharpSource/GunsmithFramework/GunsmithFramework.sln](.AssemblyCSharpSource/GunsmithFramework/GunsmithFramework.sln)，包含 Windows、Linux、Mac 三个平台的 Client 与 Server 共 6 个目标，依赖版本统一在 [Directory.Packages.props](.AssemblyCSharpSource/Directory.Packages.props) 管理。

```powershell
# 全平台构建（输出 DLL 到 bin/{Windows,Linux,Mac}/{Client,Server}）
dotnet build .AssemblyCSharpSource/GunsmithFramework/GunsmithFramework.sln -c Release /p:UseSharedCompilation=false

# 仅检查编译，不覆盖 bin/ 下运行时 DLL
dotnet build .AssemblyCSharpSource/GunsmithFramework/GunsmithFramework.sln -c Release /p:UseSharedCompilation=false /p:SkipModDeploy=true

# 运行全部单元测试
dotnet test .UnitTests/GunsmithTest/GunsmithTest.sln -c Release /p:UseSharedCompilation=false
```
