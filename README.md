# GunsmithFramework

GunsmithFramework 为 Barotrauma 的武器提供改装界面、部件装配、贴图合成、快拆、属性和 NPC 预设。框架通过官方 C# 插件加载。**新扩展包只需 XML 和素材，无需 LuaCs，也无需编译自己的插件。**

第一次接入时，先用[示例步枪](#用一把步枪跑通-xml-接入)验证改装和快拆。添加同系列部件时，再用[默认值和挂点模板](#同系列部件共用默认值和挂点)减少重复配置。维护 Lua 包请看 [Lua 配置与迁移指南](Docs/LegacyLua.md)。

## 目录

- [启用框架与设置按键](#启用框架与设置按键)
- [用一把步枪跑通 XML 接入](#用一把步枪跑通-xml-接入)
- [配置包与跨包引用](#配置包与跨包引用)
- [部件复用与坐标填写](#部件复用与坐标填写)
- [平台与武器](#平台与武器)
- [部件与挂点](#部件与挂点)
- [嵌套装配与互斥](#嵌套装配与互斥)
- [贴图与坐标](#贴图与坐标)
- [快拆与真实容器](#快拆与真实容器)
- [枪口偏移与粒子](#枪口偏移与粒子)
- [工作台与制造配方](#工作台与制造配方)
- [NPC 预设](#npc-预设)
- [文本键与本地化](#文本键与本地化)
- [部件属性](#部件属性)
- [存档、联机与排错](#存档联机与排错)
- [工程与构建](#工程与构建)

## 启用框架与设置按键

启用游戏的官方插件功能、GunsmithFramework 和至少一个提供武器的扩展包。联机时，客户端和服务端使用相同版本的框架与扩展包。框架本身不向游戏添加示例武器。

| 操作 | 默认按键 | 条件 |
| --- | --- | --- |
| 打开完整改装界面 | **F1** | 手持已配置的武器。限制工作台改装的武器从加工台打开 |
| 打开快拆界面 | **Shift + F1** | 当前装配树上有已绑定的快拆挂点。没有时按完整改装规则处理 |

同时持有两把可改装武器时优先选择右手。到游戏的插件设置中选择 GunsmithFramework，点击对应按钮，按新键或鼠标键，再应用设置。按 Esc 取消录入。快拆设置只录入主键，Shift 由框架检测。

[ConfigClient.xml](ConfigClient.xml) 提供下列默认值。个人改键由官方设置服务保存在游戏存档目录下的 `ModData/GunsmithFramework/GunsmithFrameworkSettings.xml`，仅对本机生效。旧版个人按键设置不会自动导入。

```xml
<Configuration>
  <Settings>
    <Setting Name="OpenKey" Type="control" Value="F1" />
    <Setting Name="QuickOpenKey" Type="control" Value="F1" />
  </Settings>
</Configuration>
```

## 用一把步枪跑通 XML 接入

最快的验证方式是把 [Examples/ThirdPartyXml](Examples/ThirdPartyXml) 整个目录复制到 `LocalMods` 下，与 `GunsmithFramework` 平级，并启用 **Gunsmith XML Example**。示例复用原版步枪和瞄具，无需准备新贴图。自己建包时按下面四个文件逐步配置。

```text
LocalMods/
├── GunsmithFramework/
└── ThirdPartyXml/
    ├── filelist.xml
    ├── Items.xml
    ├── Gunsmith.xml
    └── English.xml
```

### 第一步　注册内容文件

[框架清单](filelist.xml) 通过 [PluginInfo.xml](PluginInfo.xml) 选择当前平台的客户端或服务端 DLL。扩展包在自己的 [filelist.xml](Examples/ThirdPartyXml/filelist.xml) 中声明依赖、物品、文本和枪匠配置即可。

```xml
<?xml version="1.0" encoding="utf-8"?>
<contentpackage name="Gunsmith XML Example" modversion="1.0.0" corepackage="False" gameversion="1.15.40.2">
  <Dependency identifier="GunsmithFramework" names="GunsmithFramework" ids="3827696145" order="Above" />
  <Item file="%ModDir%/Items.xml" />
  <Text file="%ModDir%/English.xml" />
  <GunsmithConfig file="%ModDir%/Gunsmith.xml" />
</contentpackage>
```

保留依赖的 `order="Above"`，让游戏能够识别框架注册的 `GunsmithConfig` 内容类型。`%ModDir%` 指当前扩展包目录。文件名可以调整，路径与大小写要和磁盘一致。**清单里的 `<GunsmithConfig file="…" />` 指向配置文件，配置文件里的 `<GunsmithConfig id="…">` 定义包内容。**

### 第二步　给武器添加存档组件

[Items.xml](Examples/ThirdPartyXml/Items.xml) 以原版 `rifle` 为基础创建 `gf_example_rifle`，保留原版武器的容器和射击组件。原版步枪的附件槽索引为 2。

```xml
<?xml version="1.0" encoding="utf-8"?>
<Items>
  <Item identifier="gf_example_rifle" variantof="rifle">
    <GunsmithData quickslotstart="2" />
  </Item>
</Items>
```

接入自己已有的武器时，直接把 `<GunsmithData />` 放在原来的 `<Item>` 下，与 `<RangedWeapon>`、`<ItemContainer>` 同级。普通部件物品无需添加这个组件。使用快拆前先核对自己武器的容器槽位，不能照搬步枪的索引。

### 第三步　定义装配树

把下面的内容保存为 [Gunsmith.xml](Examples/ThirdPartyXml/Gunsmith.xml)。这把步枪只有一条装配路径 `receiver/top`。机匣提供顶部挂点，瞄具装在这个挂点上。机匣的 `Quick` 声明快拆键，武器的 `QuickSlotBinding` 将同名键绑定到容器槽位。

```xml
<?xml version="1.0" encoding="utf-8"?>
<GunsmithConfig id="example">
  <Platform id="example_platform">
    <Canvas w="200" h="55" />
    <RootSlot path="receiver" hidden="true" />
  </Platform>

  <Weapon id="gf_example_rifle" platform="example_platform">
    <Root path="receiver" part="example_receiver" socket="100,14" />
    <QuickSlotBinding key="optic" slot="2" />
  </Weapon>

  <Part id="example_receiver" type="receiver" provides="example_receiver">
    <Item virtual="true" />
    <Visual texture="Content/Items/Weapons/weapons_new.png" order="10"
            source="254,2,200,55" attachPoint="100,14" />
    <Mount path="top" partType="sight" accepts="example_optic" anchor="-10,-14">
      <Quick key="optic" showWhenContained="scope" />
    </Mount>
  </Part>

  <Part id="example_scope" type="sight" nameKey="entityname.scope" provides="example_optic">
    <Item identifier="scope" />
    <Stats Ergonomics="-3" RangedSpreadReduction="0.05" />
  </Part>

  <NpcPreset id="example_marksman" weapon="gf_example_rifle">
    <Install path="receiver/top" part="example_scope" />
  </NpcPreset>
</GunsmithConfig>
```

读这份配置时，可以沿着三条关系逐项核对。

1. **放好机匣。** `Root` 的 `socket="100,14"` 指向整枪画布上的位置。`Visual` 从贴图裁出机匣，再把它的 `attachPoint="100,14"` 对齐到这个位置。
2. **指定能装的部件。** `top` 挂点接受类型为 `sight`、提供 `example_optic` 标签的部件。这里的机匣是虚拟件，瞄具对应背包里的原版物品 `scope`。
3. **接通快拆。** `Quick` 和 `QuickSlotBinding` 都使用 `optic`。框架沿装配树找到瞄具的物品 ID，将它加入第 2 号槽的允许列表。

下表列出每种标识的引用位置，替换成自己的武器时可逐行核对。

| 标识 | 示例值 | 在哪里使用 |
| --- | --- | --- |
| 武器物品 identifier | `gf_example_rifle` | 物品的 `identifier`、`Weapon.id` 和 `NpcPreset.weapon` 一致 |
| 平台 ID | `example_platform` | `Weapon.platform` 引用 `Platform.id` |
| 根部件 ID | `example_receiver` | `Root.part` 引用 `Part.id`，其 `type` 与根槽 `receiver` 同名 |
| 完整挂点路径 | `receiver/top` | 存档和 `Install.path` 使用完整路径，即使根槽已隐藏 |
| 部件类型 | `sight` | `Mount.partType` 与候选 `Part.type` 匹配 |
| 兼容标签 | `example_optic` | `Mount.accepts` 与 `Part.provides` 至少有一项相同 |
| 瞄具部件 ID | `example_scope` | `Install.part`、`defaultPart`、`excludes` 引用这个 ID |
| 瞄具物品 identifier | `scope` | 部件的 `Item.identifier` 用于查找背包中的原版瞄具，也用于配方筛选 |
| 快拆键 | `optic` | `Quick.key` 对应 `QuickSlotBinding.key`，最终绑定到容器槽 `2` |

### 第四步　提供名称并验证

[English.xml](Examples/ThirdPartyXml/English.xml) 定义新武器、机匣和挂点名称。包 ID 为 `example`，默认文本前缀就是 `example.gunsmith`。框架按机匣部件 ID 生成 `example.gunsmith.part.example_receiver`，按挂点路径段生成 `example.gunsmith.path.top`。瞄具直接复用游戏已有的 `entityname.scope`。

```xml
<?xml version="1.0" encoding="utf-8"?>
<infotexts language="English" nowhitespace="false">
  <entityname.gf_example_rifle>Gunsmith Example Rifle</entityname.gf_example_rifle>
  <example.gunsmith.path.receiver>Receiver</example.gunsmith.path.receiver>
  <example.gunsmith.path.top>Optic</example.gunsmith.path.top>
  <example.gunsmith.part.example_receiver>Rifle receiver</example.gunsmith.part.example_receiver>
</infotexts>
```

1. 重新加载内容包，先查看控制台有没有 XML 载入错误，再执行 `GunsmithFrameworkValidate`。仅启用示例包时，应识别到 1 把武器。
2. 取得 `gf_example_rifle` 和一个 `scope`。手持武器按 F1，首页应直接显示瞄具挂点，因为机匣根槽已隐藏。
3. 装上瞄具后按 Shift + F1，检查快拆槽与武器容器的第 2 号槽是否一致。拆下后确认瞄具回到背包或掉落在角色附近。
4. 执行 `GunsmithFrameworkDebugState`，核对 `receiver/top` 对应的部件 ID。存档重载后再检查一次。

## 配置包与跨包引用

一个配置文件使用一个 `GunsmithConfig` 根元素，下面可重复放置 `Platform`、`Weapon`、`Part`、`NpcPreset` 和 `ExclusiveGroup`。定义可以按类型分文件，每个文件在 `filelist.xml` 中各登记一次。同一包的文件使用相同的包 ID，避免重复声明同一条定义。

| 根元素属性 | 默认值 | 用法 |
| --- | --- | --- |
| `id` | 必填 | 配置所属包的稳定标识。建议使用模组专属前缀 |
| `localizationPrefix` | `包ID.gunsmith` | 用于生成默认部件名、路径名的文本键和查找物品属性提示 |
| `autoBindItems` | `false` | 设为 `true` 后，本文件中省略 `Item` 的部件使用自身 ID 作为游戏物品 identifier |
| `imports` | 空 | 允许本文件定义的武器引用其他包的定义。多个包 ID 用逗号分隔 |
| `weaponTags` | 空 | 武器物品的原版标签，供客户端识别需要使用组合图层的武器外观 |
| `override` | `false` | 设为 `true` 时，允许当前文件覆盖先前载入的同类同 ID 定义。普通扩展包保持默认值 |

例如，武器放在 `my_armory`，平台与部件分别由 `base_frames` 和 `shared_optics` 提供时，给**定义武器的文件**设置以下根元素属性。另在游戏清单中声明对这两个内容包的依赖，确保它们已启用。

```xml
<GunsmithConfig id="my_armory" imports="base_frames,shared_optics"
                 weaponTags="my_modular_weapon">
  <!-- 在此放置 Weapon 等定义 -->
</GunsmithConfig>
```

- 默认只能引用同包定义。导入权限以武器所属包为准，也用于默认部件、候选部件、制造配方和 NPC 预设。导入不会自动授予覆盖权限。
- 按示例书写元素名和属性名。布尔值用 `true`、`false`，小数用英文小数点，列表用逗号分隔。不要在数字里写百分号或单位。
- 平台、武器、部件、预设 ID 以及单个路径段请使用字母、数字和下划线，避免 `|`、`;`、`,`、`:`、`/`、`~`、`=`。`__empty` 是保留值。斜杠用于连接路径段，组名可以用冒号加包前缀。
- 没有使用的可选属性直接省略。拼错字段可能导致整个配置文件载入失败。

## 部件复用与坐标填写

同一系列的部件可以共用类型、兼容标签、贴图和挂点。先把它们放进同一份 XML，再把相同的字段写进 `Defaults`，把重复的挂点写进 `MountTemplate`。每个部件只需填写自己的差异。

### 同系列部件共用默认值和挂点

假设两种护木使用同一张贴图、同一种接口和相同的左导轨，可以把它们放在同一个配置文件里。下面的例子假设物品 XML 中已有 `my_short_guard` 和 `long_guard_item`，武器通过 `QuickSlotBinding` 绑定了 `left_rail`。

```xml
<GunsmithConfig id="my_armory" localizationPrefix="my.gunsmith" autoBindItems="true">
  <Defaults type="handguard" provides="AR_handguard">
    <Visual texture="%ModDir%/GunSmith/guards.png" order="40" />
  </Defaults>

  <MountTemplate id="rails">
    <Mount path="left" partType="accessory" accepts="rail_accessory" anchor="72,0">
      <Quick key="left_rail" />
    </Mount>
  </MountTemplate>

  <Part id="my_short_guard">
    <Visual source="7,8,152,43" attachPoint="1,22" />
    <UseMounts template="rails" />
    <Mount path="front" accepts="front_sight" anchor="132,-19" />
  </Part>

  <Part id="my_long_guard" nameKey="entityname.long_guard_item">
    <Item identifier="long_guard_item" />
    <Visual source="8,61,170,44" attachPoint="-1,23" order="42" />
    <UseMounts template="rails" />
    <Mount path="front" accepts="front_sight" anchor="150,-19" />
  </Part>
</GunsmithConfig>
```

- **名称**　短护木的文本键自动生成为 `my.gunsmith.part.my_short_guard`。仍需在语言文件中提供译文。长护木显式指定了完整的原版物品文本键。
- **物品**　开启 `autoBindItems` 后，短护木直接绑定同名物品 `my_short_guard`。长护木的物品 ID 与部件 ID 不同，用 `Item.identifier` 指定对应物品。虚拟件写 `<Item virtual="true" />`。自动绑定只查找已有物品，不会创建物品或制造配方。
- **默认值**　每份文件最多一个顶层 `Defaults`，可给 `Part` 提供 `type`、`provides`，也可给已有的 `Visual` 提供 `texture`、`order`、`scale`。逐字段补缺，显式值优先，列表整体替换。例中短护木绘制顺序为 40，长护木为 42。没有 `Visual` 的属性件不会凭空多出图层。
- **挂点**　顶层 `MountTemplate` 的 ID 在文件内唯一，内容是一个或多个普通 `Mount`。可以先引用后定义。`UseMounts` 在引用位置按顺序展开，支持挂点下的 `Quick`。模板不能嵌套，展开后同一部件内的 `path` 不能重复。需要单独调整的挂点放在模板外，像例中的前准星一样。

`Defaults`、`autoBindItems` 和挂点模板都只作用于当前文件。同包的其他 XML 也需要单独声明。模板 ID 不进入存档，提取模板时保持原有部件 ID 和挂点路径即可。

### 坐标属性

直接把坐标写在对应元素的属性中。二维坐标按 `x,y` 填写，用英文逗号分隔，允许负数和小数。向右为正 X，向下为正 Y。贴图裁切框按 `x,y,宽,高` 填写四个整数，宽高必须大于零。

| 元素 | 属性示例 | 用途 |
| --- | --- | --- |
| `Root` | `socket="100,14"` | 根部件在整枪画布上的连接点 |
| `Visual` | `source="80,256,64,16"` | 从原图的 (80, 256) 开始裁出 64 × 16 像素的图层 |
| `Visual` | `attachPoint="32,14"` | 从裁切区域左上角量到部件连接点 |
| `Visual` | `relativeOffset="-32,-14"` | 直接指定图层左上角相对锚点的偏移，与 `attachPoint` 二选一 |
| `Mount` | `anchor="72,0"` | 子挂点在父部件上的相对位置 |
| `Preview`、`Inventory`、`World` | `offset="50,-7"` | 调整对应场景中整枪的显示位置 |
| `QuickSlotBinding` | `itemPosOffset="2,-1"` | 微调快拆槽中真实附件的位置 |
| `QuickAttachmentTransform` | `muzzleOutletOffset="24,0"` | 指定枪口出口相对挂点的偏移 |

保留有实际含义的零值。`anchor="0,0"` 指定了连接点，省略锚点会使该路径缺少定位信息。`<Preview />` 表示零留白，省略整个节点时框架使用 12 像素留白。

## 平台与武器

### Platform 定义共享结构

同平台的多把枪可以共用一套画布、根槽与命名规则。具体机匣和放置坐标由各自的 `Weapon` 决定。

| 元素或属性 | 写法与要求 |
| --- | --- |
| `Platform.id` | 平台唯一 ID，与 `Weapon.platform` 对应 |
| `Canvas` | 必填。`w`、`h` 是大于零的整数，单位是画布像素 |
| `RootSlot` | 至少一个。每个 `path` 在平台内唯一。`hidden` 默认 `false`，设为 `true` 会隐藏根槽并把其直接子挂点提到首页 |
| `requiredSlots` | 平台属性，可选。只能在恰有一个隐藏根槽时使用。写相对该根槽的路径，例如 `rail,rail/optic` |
| `PathName` | 默认使用 `平台前缀.path.路径段`。需要覆盖时为该路径段指定 `path` 和完整的 `nameKey`，可重复添加 |
| `localizationPrefix` | 可覆盖平台默认路径名使用的包前缀 |

所有根槽都是必需槽。可见的必需槽允许拆空，缺少必需部件时主武器无法开火。隐藏根槽无法在常规界面直接更换。只有想把某个子部件设为开火必需条件时，才把它加入 `requiredSlots`。

### Weapon 绑定具体物品

每个根槽对应一个 `Root`。下面这段可替换示例文件的整个 `Weapon`，演示如何限制工作台改装、调整背包图标和微调快拆附件的位置。

```xml
<Weapon id="gf_example_rifle" platform="example_platform" requiresWorkbench="true">
  <Root path="receiver" part="example_receiver" socket="100,14" />
  <QuickSlotBinding key="optic" slot="2" itemPosOffset="2,-1" />
  <Inventory scale="0.8" rotation="30" padding="4" />
</Weapon>
```

| 元素或属性 | 作用 |
| --- | --- |
| `id`、`platform` | 分别填武器的 XML 物品 identifier 和平台 ID |
| `Root.path`、`Root.part` | 选择平台根槽和默认根部件。根部件的 `type` 必须等于根槽 `path` |
| `Root.socket` | 必填。根部件在整枪画布上的连接坐标 |
| `requiresWorkbench` | 默认 `false`。设为 `true` 后完整改装从加工台进入，仍可快拆 |
| `Preview` | 调整改装窗口里的预览。支持 `scale`、`padding` 和 `offset`。省略整个节点时默认留白 12 |
| `Inventory` | 调整背包图标，支持 `scale`、`rotation`、`padding` 和 `offset` |
| `World` | 调整手持和落地时的组合图，支持 `scale`、`rotation`、`padding` 和 `offset` |
| `QuickSlotBinding`、`quickSlotTags` | 绑定容器索引，或为该武器指定可放入快拆槽的物品标签。详见 [快拆与真实容器](#快拆与真实容器) |
| `localizationPrefix` | 覆盖这把武器的属性提示前缀 |

显示节点中的 `scale` 必须大于 0，默认 1。旋转单位为度，默认 0。留白不能为负，显式写了显示节点但省略 `padding` 时按 0 处理。偏移默认为 `(0, 0)`。

## 部件与挂点

一个 `Part` 声明一个可安装部件。把 `Mount` 放在**提供挂点的父部件**下，把 `provides` 写在**要装入的子部件**上。父部件拆下后，它提供的所有子路径都会消失。

### Part 的字段

| 字段 | 必填情况 | 含义 |
| --- | --- | --- |
| `id` | 必填 | 全局部件 ID。一个真实物品可以对应不同的部件定义，建议为不同用途分配不同 ID |
| `type` | 必填，可继承 | 根槽使用根路径名。子槽使用挂点的 `partType`，没有指定时使用挂点的 `path` |
| `nameKey` | 可选 | 默认使用 `部件前缀.part.部件ID`。需要覆盖时填写完整文本键，例如 `entityname.scope` |
| `provides` | 必填，可继承 | 至少一个兼容标签。根部件也要声明，根槽安装时只匹配类型 |
| `Item` | 视物品而定 | 开启 `autoBindItems` 后同名物品可省略此节点。异名物品或未开启自动绑定时填写 `<Item identifier="scope" />`，虚拟件填写 `<Item virtual="true" />` |
| `uiOrder` | 可选 | 默认 0，数值小的候选件排在前面。同值按部件 ID 排序 |
| `groups`、`excludes` | 可选 | 分别填写所属组名列表和互斥的部件 ID 列表 |
| `Visual` | 可选 | 在组合图上绘制一层。不画图的结构件、属性件可直接省略此节点 |
| `Stats` | 可选 | 通过属性名和值给出数值修正，详见 [部件属性](#部件属性) |
| `Mount`、`UseMounts` | 可重复 | 部件安装后提供的子挂点，支持引用[文件内的挂点模板](#同系列部件共用默认值和挂点) |
| `QuickAttachmentTransform` | 可选 | 指定枪口出口偏移，详见 [枪口偏移与粒子](#枪口偏移与粒子) |
| `localizationPrefix` | 可选 | 覆盖该部件的默认名称和属性提示前缀 |

真实部件要有对应的游戏物品。普通挂点安装时，从角色背包或其中的容器消耗该物品，拆除时返还同种物品。快拆挂点用武器容器保存真实物品。虚拟部件不消耗、也不返还物品，适合内部结构或形态切换。

### Mount 的字段

```xml
<Mount path="top" partType="sight" accepts="example_optic,shared_optic" anchor="-10,-14" visualOrder="30">
  <Quick key="optic" showWhenContained="scope" />
</Mount>
```

| 字段 | 说明 |
| --- | --- |
| `path` | 必填。只写一段，例如 `top`。同一父部件下不能重名 |
| `partType` | 可选。允许多个不同位置接受同类部件。例如 `top` 和 `side` 都可以指定为 `sight` |
| `accepts` | 必填。列表与候选部件的 `provides` 至少有一项相同，类型也必须匹配 |
| `nameKey` | 可覆盖平台给该路径段定义的名称 |
| `defaultPart` | 构建初始装配树时安装的部件 ID。用于新武器的默认装配，不会在玩家明确拆空后反复补回 |
| `emptyPart` | 拆空时用来占位的部件 ID。必须指向兼容的虚拟件，且不能声明真实物品 identifier |
| `anchor` | 子部件连接点相对父部件的坐标。需要绘制子层、定位快拆附件或计算枪口时应填写 |
| `visualOrder` | 整数，覆盖装在此处的部件的 `Visual.order` |
| `Quick` | 给挂点分配快拆键。省略时按普通挂点处理 |

**判断一件配件能否安装**时，先看武器是否能引用它，再核对类型和兼容标签，最后检查与其他已装部件的互斥关系。即使候选件的原版物品标签符合容器规则，仍需要满足这些条件。

## 嵌套装配与互斥

在示例步枪上加一层导轨时，需要同时调整挂点和 NPC 预设的路径。用下面的内容替换示例包的 `Gunsmith.xml`，再把本节的名称补进 `English.xml`。两份步枪配置使用相同 ID，只加载其中一份。

这次机匣提供导轨和机械瞄具两个挂点，导轨再提供光学瞄具挂点。导轨是开火必需件，光学瞄具可以快拆。竖起的机械瞄具与光学瞄具互斥。

```xml
<GunsmithConfig id="example">
  <Platform id="example_platform" requiredSlots="rail">
    <Canvas w="200" h="55" />
    <RootSlot path="receiver" hidden="true" />
  </Platform>

  <Weapon id="gf_example_rifle" platform="example_platform">
    <Root path="receiver" part="example_receiver" socket="100,14" />
    <QuickSlotBinding key="optic" slot="2" />
  </Weapon>

  <Part id="example_receiver" type="receiver" provides="example_receiver">
    <Item virtual="true" />
    <Visual texture="Content/Items/Weapons/weapons_new.png" order="10"
            source="254,2,200,55" attachPoint="100,14" />
    <Mount path="rail" accepts="example_rail" defaultPart="example_rail" anchor="-10,-14" />
    <Mount path="rear" accepts="example_rear" emptyPart="example_folded" anchor="-45,-14" />
  </Part>

  <Part id="example_rail" type="rail" provides="example_rail">
    <Item virtual="true" />
    <Mount path="optic" partType="sight" accepts="example_optic" anchor="0,0">
      <Quick key="optic" showWhenContained="scope" />
    </Mount>
  </Part>

  <Part id="example_scope" type="sight" nameKey="entityname.scope"
        provides="example_optic" groups="example:optics">
    <Item identifier="scope" />
    <Stats Ergonomics="-3" RangedSpreadReduction="0.05" />
  </Part>

  <Part id="example_raised" type="rear" provides="example_rear" groups="example:raised">
    <Item virtual="true" />
  </Part>
  <Part id="example_folded" type="rear" provides="example_rear">
    <Item virtual="true" />
  </Part>
  <ExclusiveGroup id="example:raised" excludes="example:optics" />

  <NpcPreset id="example_marksman" weapon="gf_example_rifle">
    <Install path="receiver/rail/optic" part="example_scope" />
  </NpcPreset>
</GunsmithConfig>
```

把以下六行加入 `English.xml` 的 `<infotexts>` 内。前三行按挂点的 `path` 命名，后三行按部件的 `id` 命名。

```xml
<example.gunsmith.path.rail>Rail</example.gunsmith.path.rail>
<example.gunsmith.path.rear>Rear sight</example.gunsmith.path.rear>
<example.gunsmith.path.optic>Optic</example.gunsmith.path.optic>
<example.gunsmith.part.example_rail>Optic rail</example.gunsmith.part.example_rail>
<example.gunsmith.part.example_raised>Raised rear sight</example.gunsmith.part.example_raised>
<example.gunsmith.part.example_folded>Folded rear sight</example.gunsmith.part.example_folded>
```

用一把新生成的武器验证这份示例，避免已有存档中的路径干扰结果。

- **默认件与必需件**　`defaultPart="example_rail"` 决定新枪带什么，`requiredSlots="rail"` 决定缺什么会阻止开火。拆掉导轨后，`receiver/rail/optic` 也失去父节点。重新安装导轨后才能再装瞄具。
- **空件**　拆下 `example_raised` 后，`example_folded` 占据 `receiver/rear`。占位件仍算已安装。如果要求拆空后禁止开火，就不要给该必需槽配置占位件。
- **单件互斥**　若只需禁止两个具体部件同时存在，可移除 `ExclusiveGroup`，改为给 `example_raised` 的 `Part` 增加 `excludes="example_scope"`。只写一个方向即可。
- **组间互斥**　`Part.groups` 填所属组，`ExclusiveGroup.excludes` 填冲突组。只需声明一个方向，同组成员不会仅因同组就互斥。组名全局共用，建议加包前缀。
- **路径与 ID**　`requiredSlots` 填相对于隐藏根的路径，NPC 和存档使用完整路径。默认树最多 32 层，避免循环引用和过度展开的默认树。

## 贴图与坐标

给需要绘制的 `Part` 添加 `Visual`。下面用原版瞄具的纹理区域说明如何取点。若原版容器已在同一位置绘制真实物品，先检查是否会重复显示。

```xml
<Visual texture="Content/Items/Tools/tools.png" source="80,256,64,16" attachPoint="32,14" order="30" />
```

- `texture` 可以指向游戏内容或 `%ModDir%/Items/parts.png`。导入其他包的部件时，`%ModDir%` 指声明该部件的包。
- `source` 的前两个数是裁切区域左上角在原图中的位置，后两个数是宽和高。纯属性件应省略 `Visual`，零尺寸裁切框无法通过 XML 校验。
- `attachPoint` 从**裁切区域左上角**开始计量。例子中的连接点是裁切区域内的 `(32, 14)`，无需加上原图里的 `(80, 256)`。
- 想直接指定图层左上角相对锚点的偏移时，填写 `relativeOffset="-32,-14"`。`attachPoint` 和 `relativeOffset` 必须二选一，详见[坐标属性](#坐标属性)。
- `scale` 大于 0，默认 1。`order` 默认 0，数值小的图层先绘制。某个位置需要特殊层级时用 `Mount.visualOrder` 覆盖。

### 手算一个连接点

以入门步枪为例，机匣的 `socket="100,14"` 和 `attachPoint="100,14"` 重合，顶部挂点的 `anchor="-10,-14"` 代表向左 10、向上 14。假设机匣和瞄具的缩放都为 1，按下表计算瞄具的位置。

| 计算目标 | 计算过程 | 结果 |
| --- | --- | --- |
| 机匣图层左上角 | `(100, 14) − (100, 14)` | `(0, 0)` |
| 顶部挂点 | `(100, 14) + (-10, -14)` | `(90, 0)` |
| 上例瞄具图层左上角 | `(90, 0) − (32, 14)` | `(58, -14)` |

这里瞄具上缘超出画布 14 像素。要给上方多留 16 像素，把画布改为 `<Canvas w="200" h="71" />`，再把根部件的连接坐标改为 `socket="100,30"`。调整整枪位置时同步检查背包和手持效果。

缩放图层时，`attachPoint` 乘以当前图层的 `scale`，子挂点的 `anchor` 乘以父图层的 `scale`。父部件使用 `relativeOffset` 时，从父锚点加该偏移，再加缩放后的子挂点偏移。父部件没有 `Visual` 时，直接把 `anchor` 加到父锚点上。

用浏览器打开 [Gunsmith Anchor Editor](GunsmithAnchorEditor/index.html)，选择 **读取 Mod 目录** 或 **导入 XML**，即可预览默认装配、拾取坐标并生成精简 XML 片段。右上角可切换简体中文和 English。编辑器只读源配置，生成的节点按[编辑器指南](GunsmithAnchorEditor/README.md#把-xml-片段放回配置)分别放回原文件。

## 快拆与真实容器

快拆需要三处配置一致。以第一份示例为例，`receiver/top` 是结构路径，`optic` 是快拆键，`2` 是武器容器索引。

1. 在父部件的 `Mount` 下添加 `<Quick key="optic" showWhenContained="scope" />`。
2. 在 `Weapon` 下添加 `<QuickSlotBinding key="optic" slot="2" />`。索引从 0 开始，可用范围为 0 到 255。同一武器的不同绑定不能共用槽号。
3. 绑定真实物品。示例的部件 ID 是 `example_scope`，物品 ID 是 `scope`，因此在部件中写 `<Item identifier="scope" />`。部件与物品同名时，可在文件根节点开启 `autoBindItems="true"` 并省略 `Item`。框架自动把匹配的物品加入对应槽位。

框架从这把武器的根部件出发，遍历同包和已导入包中可以装上的部件。对每个带 `Quick` 的挂点，先按 `partType`（省略时用 `path`）匹配部件类型，再检查 `accepts` 与 `provides` 是否有交集。匹配的实体部件按绑定槽位汇总 `Item.identifier`，虚拟部件本身不占用物品 ID。

同一个快拆键可以出现在不同的可换父部件上。容器会预留这些挂点所需的全部物品 ID，实际装配时仍按当前挂点和互斥规则校验。已有的 `Containable` 规则会保留在新增规则之前，以保留原有的物品位置和特效。

`Quick.nameKey` 可覆盖快拆界面显示名。`showWhenContained` 填写游戏物品 identifier 列表，只控制何时显示原生容器槽。快拆面板仍按当前装配树决定哪些挂点可用。在 `QuickSlotBinding` 上用 `itemPosOffset` 和 `rotation` 微调真实附件的位置和方向。图层对齐由挂点的 `anchor` 与图层的 `attachPoint` 或 `relativeOffset` 决定。

### 自定义武器怎样预留槽位

下面是**另一把自定义武器**的物品组件片段。它已有一个弹匣槽 `0`，需要从 `1` 开始追加附件槽。将这两个组件放在该武器的 `<Item>` 下，并在对应的 `Weapon` 中将快拆键绑定到 `slot="1"`。请用自己的弹匣和部件物品 ID 替换示例值。

```xml
<Item identifier="my_rifle" tags="weapon,gun,my_modular_weapon">
  <ItemContainer capacity="1" maxstacksize="1">
    <Containable items="my_magazine" />
  </ItemContainer>
  <GunsmithData quickslotstart="1" />
</Item>
```

| `GunsmithData` 属性 | 默认值与行为 |
| --- | --- |
| `quickslotstart` | 有绑定时默认 1。决定从哪个槽开始处理快拆子容器。根据武器已占用的槽位设置 |
| `quickslotmax` | 已注册快拆绑定时采用最大的 `slot`。没有注册绑定时才读取此属性。它表示最后一个索引，不能单靠它在 UI 创建挂点 |
| `quickslotitems` | 可选。手动指定所有快拆槽共用的物品 ID，优先于标签和自动推导 |
| `quickslottags` | 可选。手动指定所有快拆槽共用的物品标签，优先于 `Weapon.quickSlotTags`。任一处指定标签都会覆盖自动推导 |
| `savedstate` | 框架读写的装配状态，默认空。为新武器配置默认件请使用 `Root` 和 `Mount.defaultPart` |

框架会在已有 `ItemContainer` 上补齐到最大槽索引所需的容量。新增的 `SubContainer` 每个容纳一个附件，默认隐藏并激活物品。已有的快拆子容器会保留原有位置和效果。建议连续安排槽号，避免为了一个很大的索引追加大量空槽。

## 枪口偏移与粒子

延续上面的自定义武器，假设其枪管可以安装消音器。先在枪管的 `Part` 下添加挂点，然后在 `Weapon` 下添加 `<QuickSlotBinding key="muzzle" slot="1" />`。

```xml
<Mount path="muzzle_device" partType="muzzle" accepts="my_thread" anchor="60,0">
  <Quick key="muzzle" />
</Mount>
```

在物品 XML 中先定义 `my_suppressor`。下面的配置文件把同名部件绑定到这个物品，再将出口从挂点向右移 24 个画布像素。将文件登记到 `filelist.xml`，并使用与武器相同的包 ID。

```xml
<GunsmithConfig id="my_armory" autoBindItems="true">
  <Part id="my_suppressor" type="muzzle" provides="my_thread">
    <QuickAttachmentTransform muzzleOutletOffset="24,0" />
  </Part>
</GunsmithConfig>
```

| 快拆键 | 应用规则 |
| --- | --- |
| `muzzle` | 对应主枪口 `primary`。省略 `muzzleOutletOffset` 时使用挂点坐标 |
| `lower_rail` | 用于 Vanilla-Components-Expanded（VCE）的下挂武器。已装部件声明出口偏移时才注册下挂枪口，否则回退主枪口 |

需要火光和火花跟随枪口时，给武器原有的 `RangedWeapon` 中相应的 `StatusEffect` 添加 `statuseffecttags="Gunsmith_BarrelParticle"`。保留武器原本的 `barrelpos` 作为无自定义变换时的回退位置。

```xml
<StatusEffect type="OnUse" target="This" statuseffecttags="Gunsmith_BarrelParticle">
  <ParticleEmitter particle="muzzleflash" particleamount="1" />
  <ParticleEmitter particle="spark" particleamount="3" />
</StatusEffect>
```

只给需要跟随枪口的粒子效果加这个标签。抛壳和音效可以保留在各自的效果节点中，避免跟随出口一起移动。

## 工作台与制造配方

要让一把武器只能从工作台打开完整改装界面，给它的 `Weapon` 设置 `requiresWorkbench="true"`。快拆仍可使用。默认情况下，工作台可接受所有已配置的枪械。

原版 `fabricator` 默认启用枪匠分类。自定义加工台在现有的 `Fabricator` 组件上增加以下属性，保留原有容器和其他配置。

```xml
<Fabricator canbeselected="true" gunsmithframeworkbutton="true" />
```

枪匠分类只筛选已有制造配方。要在标识为 `my_gunsmith_fabricator` 的加工台制作上例消音器，把以下配方放入**物品 XML** 中 `<Item identifier="my_suppressor">` 的内部。

```xml
<Fabricate suitablefabricators="my_gunsmith_fabricator" requiredtime="8">
  <RequiredItem identifier="steel" />
</Fabricate>
```

- 将背包中的枪拖进分类页的枪械槽，点击打开按钮进入改装。槽位只保存本机选择，枪仍在角色背包中。拖出槽外可清除选择。
- 选枪后，列表从该枪的根部件出发，沿所有兼容挂点查找理论上可安装的真实物品，按部件类型分组。即使尚未安装中间的导轨，也可先制造对应瞄具。
- 列表还受原版搜索、可用性筛选和加工台配方限制。联机时由服务端校验武器归属及工作台访问权限。制造完成的部件需要另外安装。

## NPC 预设

`NpcPreset` 放在 `GunsmithConfig` 下。它的 `id` 是预设名，`weapon` 可选，建议填写目标武器的物品 identifier。每个 `Install` 指定一条完整路径和一个部件 ID。以下配置对应第一份步枪示例，已有同名预设时直接修改原节点。

```xml
<NpcPreset id="example_marksman" weapon="gf_example_rifle">
  <Install path="receiver/top" part="example_scope" />
</NpcPreset>
```

然后在 NPC 装备定义中，将 `gunsmithpreset` 写到发给 NPC 的武器物品节点上。

```xml
<Item identifier="gf_example_rifle" gunsmithpreset="example_marksman" />
```

- 预设从默认装配开始。需要同时更换父件和子件时，在同一预设内写多个 `Install`，子路径要与替换后的父件匹配。框架先处理浅层路径，再处理深层路径。
- 使用 `part="__empty"` 可明确拆空指定位置。如果该挂点定义了 `emptyPart`，框架会使用对应的虚拟件。
- 预设的路径、部件或互斥关系导致整套安装无法完成时，保留应用前的选择。已有非空存档的武器跳过预设。
- 快拆部件的真实物品由单机或服务端按需生成。不要同时在 NPC 容器内手动添加同一附件。弹药和弹匣仍按武器原有规则配置。

## 文本键与本地化

在扩展包的 `filelist.xml` 中为每个语言文件登记一个 `<Text file="%ModDir%/…"/>`。例如新增 `Chinese.xml`，并按下例定义与英文版一致的键。

```xml
<infotexts language="Simplified Chinese" nowhitespace="true">
  <entityname.gf_example_rifle>枪匠示例步枪</entityname.gf_example_rifle>
  <example.gunsmith.path.receiver>机匣</example.gunsmith.path.receiver>
  <example.gunsmith.path.top>顶部瞄具位</example.gunsmith.path.top>
  <example.gunsmith.part.example_receiver>步枪机匣</example.gunsmith.part.example_receiver>
</infotexts>
```

| 显示位置 | 文本键查找方式 |
| --- | --- |
| 物品名 | 原版物品文本键，如 `entityname.gf_example_rifle` |
| 部件名 | 优先使用 `Part.nameKey`，省略时使用 `部件前缀.part.部件ID`。前缀依次取部件、配置根节点的 `localizationPrefix` 和 `包ID.gunsmith` |
| 普通挂点名 | 依次查找 `Mount.nameKey`、平台 `PathName`、`平台前缀.path.路径段` |
| 快拆挂点名 | 优先使用 `Quick.nameKey`，省略时沿用普通挂点名称 |
| 物品属性提示 | 先查武器或部件的前缀，再回退到框架文本。例如 `example.gunsmith.stattypes.RangedSpreadReduction` |

通常只需在语言文件中补齐默认文本键。复用现有译名时再填写完整的 `nameKey`，例如 `entityname.scope`。框架不会给显式指定的键添加前缀。

## 部件属性

每个 `Part` 可以有一个 `Stats` 节点。把所有修正写为该节点的属性。属性名区分大小写，值必须是有限数值。未知属性名会使 XML 配置校验失败。零增量可以省略，全部为零时可省略整个 `Stats`。

```xml
<Stats Ergonomics="3" RangedSpreadReduction="0.05" WeaponsSkillBonus="10" />
```

框架汇总当前装配树上所有已安装部件的同名属性。上例的含义如下。

| 字段 | 示例效果 | 写法 |
| --- | --- | --- |
| `Ergonomics` | 操控值增加 3，影响抬枪速度 | 框架自有属性，支持负值 |
| `RangedSpreadReduction` | 增加 5% 散布减免 | 百分比写小数，`0.05` 表示 5% |
| `WeaponsSkillBonus` | 武器技能增加 10 点 | 平值直接写点数 |

其他属性来自 Barotrauma 的 `StatTypes`。角色持有该武器时叠加对应修正。百分比类属性与原值相加后最低为 −100%。名称以 `SkillBonus`、`SkillOverride` 结尾的属性，以及 `ExtraLevelGain`、`ExtraMissionCount`、`ExtraSpecialSalesCount`、`MaxAttachableCount`、`LockedTalents`、`InventoryExtraStackSize` 按平值处理。

<details>
<summary>展开查看完整支持的 Stats 键列表（按当前引用程序集核对，共 84 项）</summary>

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

## 存档、联机与排错

武器的 `GunsmithData.savedstate` 使用 v1 JSON，保存完整路径与部件 ID，显式拆空的默认件也会记录。单件武器的完整状态上限是 **8192 个字符**。改名或移动挂点会影响旧存档匹配，发布更新时尽量保持 ID 和路径稳定。联机客户端提交换件请求并接收服务端装配状态。

### 游戏内控制台命令

加载或更新配置时，框架会检查定义和引用。在控制台可使用以下命令。

| 命令 | 说明 |
| --- | --- |
| `GunsmithFrameworkValidate` | 检查已载入的定义、默认树、预设和存档长度，输出错误数与武器数。XML 解析失败的文件需查看载入日志。 |
| `GunsmithFrameworkValidationSelfTest` | 确认缺少包 ID 的 XML 会被拒绝。 |
| `GunsmithFrameworkDebugState` | 在客户端显示手持武器的存档、当前装配、渲染状态，联机时重新请求服务端状态。 |

先检查载入日志，再看校验命令报告的武器数。**如果显示 0 把武器，单看 0 个错误无法确认配置已经载入。**

| 现象 | 建议按顺序检查 |
| --- | --- |
| 游戏无法识别 `GunsmithConfig` | 框架是否启用、官方插件是否成功加载、扩展包是否声明了框架依赖 |
| 一整个文件的定义都没出现 | `filelist.xml` 路径、根节点 `id`、元素拼写、同名定义、数值格式、未知属性 |
| F1 没有打开界面 | 手持物品 identifier 与 `Weapon.id`、平台引用、`requiresWorkbench`、根槽是否全隐藏且没有可见子挂点 |
| 能打开但无法换件 | 武器是否带 `GunsmithData`，是否有可用的真实物品，候选件的类型、标签、跨包权限和互斥关系是否匹配 |
| 快拆键不可达或窗口中没有挂点 | `Quick.key` 与绑定键是否一致、提供挂点的父件是否已安装、槽号是否重复、容器是否允许目标物品 |
| 贴图缺失或错位 | 素材路径及大小写、`source` 的裁切尺寸、各级 `anchor`、`attachPoint` 或 `relativeOffset`、缩放与画布范围 |
| 枪匠分类为空 | 是否选枪、部件是否有真实物品、物品是否有适配该加工台的配方、是否开启搜索或可用性过滤 |
| NPC 没有装上指定配件 | 预设名、目标武器、含隐藏根的完整路径、部件 ID、可用快拆槽和已有存档 |

## 工程与构建

[解决方案](.AssemblyCSharpSource/GunsmithFramework/GunsmithFramework.sln) 和平台筛选文件位于 `.AssemblyCSharpSource/GunsmithFramework`。客户端、服务端和共享代码分开维护，Windows、Linux、Mac 共六个目标。版本统一在 [Directory.Packages.props](.AssemblyCSharpSource/Directory.Packages.props) 管理。游戏引用包使用 `1.15.40.2`，HarmonyX 使用 `2.16.0`，System.Collections.Immutable 使用 `9.0.0`。构建从实际引用程序集读取 GameVersion。

```powershell
dotnet build .AssemblyCSharpSource/GunsmithFramework/GunsmithFramework.sln -c Release /p:UseSharedCompilation=false
dotnet test .UnitTests/GunsmithTest/GunsmithTest.sln -c Release /p:UseSharedCompilation=false
```

构建会将 DLL 和依赖清单写入 `bin/{Windows,Linux,Mac}/{Client,Server}`。只检查编译时可加 `/p:SkipModDeploy=true`。客户端离线测试还从本机游戏目录读取 RestSharp 和 Windows 下的 SharpDX。
