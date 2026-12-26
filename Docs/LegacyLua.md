# GunsmithFramework 旧版 Lua 配置

[返回新版 XML 指南](../README.md) · [旧版示例目录](../Examples/ThirdPartyMinimal) · [XML 字段对照](#xml-与旧配置字段对照)

本文供旧版扩展包维护者查阅。联机使用旧版配置时，客户端和服务端都要启用 LuaCs。新包请从 [XML 示例](../Examples/ThirdPartyXml) 开始。

## 目录

- [注册旧包](#1-注册旧包)
- [包级配置与跨包引用](#21-包级配置registerpackage)
- [平台](#22-platform枪械平台)、[武器](#23-weapon武器)、[部件与挂点](#24-part部件与-mount挂点)
- [互斥规则](#25-配件互斥excludes-与-exclusivegroups)、[坐标与存档](#26-贴图坐标兼容性与存档限制)
- [快拆](#31-quick-slot-配置)、[枪口偏移](#32-枪口出口偏移与粒子跟随)、[NPC 预设](#33-npc-预设npc-presets)
- [本地化](#4-本地化配置)、[属性](#5-数值属性partstats)、[旧版接口速查](#6-旧版配置接口速查)
- [迁移到 XML](#xml-与旧配置字段对照)

## 兼容模式

旧包继续使用 `RegisterPackage`、`PendingPackages`、`CurrentPackage()` 和 `Config.*`。LuaCs 只负责读取旧配置，注册结束时将配置快照传给 C#。后续装配、库存、校验、渲染、属性和联机同步都由官方插件处理。运行期间再修改 Lua 表不会更新已导入的快照。

LuaCs 可以排在 GunsmithFramework 上方。框架在整批模组加载完成后连接 LuaCs，并接收已经注册的旧配置。进入回合后在控制台运行 `GunsmithFrameworkValidate`，检查 `LuaCs connected` 和旧包 ID 列表。若显示 `inactive`，请检查 LuaCs 官方插件是否已启用并成功加载。若已连接但缺少目标包，请检查扩展包的 Lua 启动脚本及配置报错。

同一模组的清单已声明 `GunsmithConfig` 时，兼容入口跳过旧配置脚本。同一包 ID 优先采用 XML。迁移时请将该包的所有定义一并转到 XML，保留原有包 ID、部件 ID、物品 identifier 和挂点路径。不同包仍通过 `imports` 显式共享。

## 1. 注册旧包

### 旧版 Lua 目录结构

```text
MyGunsmithMod/
├── ModConfig.xml
├── filelist.xml
├── Items/
│   ├── Weapons.xml
│   └── Parts.xml
├── text/
│   └── English.xml
└── Lua/
    ├── Autorun/
    │   └── init.lua
    └── Scripts/MyGunsmithMod/
        ├── Config.lua
        └── Config/
            ├── Platforms/ExamplePlatform.lua
            ├── Parts/ExampleParts.lua
            └── Weapons/ExampleWeapon.lua
```

### 旧版 Lua 示例

以下示例只包含 `receiver` 根部件。请自备 `Items/my_receiver.png`。如果没有单独的部件物品文件，省略清单中的 `Items/Parts.xml`。

#### 第一步：配置模组清单与入口

**`ModConfig.xml`**
```xml
<?xml version="1.0" encoding="utf-8"?>
<ModConfig>
  <Lua File="%ModDir%/Lua/Autorun/init.lua" IsAutorun="true" />
</ModConfig>
```

**`filelist.xml`**
```xml
<?xml version="1.0" encoding="utf-8"?>
<contentpackage name="My Gunsmith Mod" modversion="1.0.0" corepackage="False" gameversion="1.15.40.2">
  <Dependency identifier="GunsmithFramework" names="GunsmithFramework" ids="3827696145" order="Above" />
  <Item file="%ModDir%/Items/Weapons.xml" />
  <Item file="%ModDir%/Items/Parts.xml" />
  <Text file="%ModDir%/text/English.xml" />
</contentpackage>
```

**`Lua/Autorun/init.lua`**（同时支持直接注册与延迟注册）
```lua
local package = {
    modDir = ...,
    id = "my_gunsmith_mod",
    name = "My Gunsmith Mod",
    entry = "Lua/Scripts/MyGunsmithMod/Config.lua",
    localizationFiles = { "text/English.xml" }
}

GunsmithFramework = GunsmithFramework or {}
if GunsmithFramework.RegisterPackage then
    GunsmithFramework.RegisterPackage(package)
else
    GunsmithFramework.PendingPackages = GunsmithFramework.PendingPackages or {}
    table.insert(GunsmithFramework.PendingPackages, package)
end
```

**`Lua/Scripts/MyGunsmithMod/Config.lua`**
```lua
local package = GunsmithFramework.CurrentPackage()
local configPath = package.modDir .. "/Lua/Scripts/MyGunsmithMod/Config"

dofile(configPath .. "/Platforms/ExamplePlatform.lua")
dofile(configPath .. "/Parts/ExampleParts.lua")
dofile(configPath .. "/Weapons/ExampleWeapon.lua")
```

#### 第二步：声明 Platform、Part 与 Weapon

**`Config/Platforms/ExamplePlatform.lua`**
```lua
local platforms = GunsmithFramework.Config.platforms

platforms.my_platform = {
    canvas = { w = 128, h = 64 },
    rootSlots = {
        { path = "receiver" }
    },
    pathNameKeys = {
        receiver = "my.gunsmith.path.receiver"
    }
}
```

**`Config/Parts/ExampleParts.lua`**
```lua
local parts = GunsmithFramework.Config.parts

parts.my_receiver = {
    type = "receiver",
    nameKey = "my.gunsmith.part.receiver",
    provides = { "my_receiver" },
    item = { virtual = true },
    visual = {
        texture = "%ModDir%/Items/my_receiver.png",
        source = { x = 0, y = 0, w = 128, h = 64 },
        attachPoint = { x = 64, y = 32 },
        order = 0,
        scale = 1.0
    }
}
```

**`Config/Weapons/ExampleWeapon.lua`**
```lua
local weapons = GunsmithFramework.Config.weapons

weapons.my_rifle = {
    platform = "my_platform",
    roots = {
        receiver = {
            part = "my_receiver",
            socket = { x = 64, y = 32 }
        }
    },
    preview = { padding = 12, scale = 1.0, offset = { x = 0, y = 0 } },
    inventory = { scale = 1.0, rotation = 0, padding = 0 },
    world = { scale = 1.0, rotation = 0, padding = 0, offset = { x = 0, y = 0 } }
}
```

#### 第三步：添加 XML 物品与文本

**`Items/Weapons.xml`**（必须带有 `<GunsmithData />`）
```xml
<?xml version="1.0" encoding="utf-8"?>
<Items>
  <Item identifier="my_rifle" nameidentifier="entityname.my_rifle" category="Weapon" tags="weapon,gun,gunsmith">
    <Sprite texture="%ModDir%/Items/my_receiver.png" sourcerect="0,0,128,64" depth="0.55" />
    <Body width="128" height="32" />
    <Holdable slots="RightHand,LeftHand" controlpose="true" holdpos="0,0" aimpos="0,0" />
    <RangedWeapon barrelpos="64,32" />
    <GunsmithData />
  </Item>
</Items>
```

**`text/English.xml`**
```xml
<?xml version="1.0" encoding="utf-8"?>
<infotexts language="English">
  <entityname.my_rifle>My Rifle</entityname.my_rifle>
  <my.gunsmith.path.receiver>Receiver</my.gunsmith.path.receiver>
  <my.gunsmith.part.receiver>Example Receiver</my.gunsmith.part.receiver>
</infotexts>
```

#### 第四步：游戏内验证

进游戏后打开控制台运行：

```text
GunsmithFrameworkValidate
```

输出 `0 errors` 后，拿起 `my_rifle` 按 `F1` 即可打开完整改装 UI。

---

## 2. 核心配置参考

> [!TIP]
> **本文档的 Lua 类型约定**：
> - `point`：`{ x = 0, y = 0 }`（坐标点或偏移）
> - `rect`：`{ x = 0, y = 0, w = 128, h = 64 }`（图片像素裁切区域）
> - `string array`：`{ "a", "b" }`（**必须是连续数组**，不能写成键值表）
> - `path`：`"receiver/barrel/muzzle"`（由 root slot 与各级 mount path 拼接）

### 2.1 包级配置（`RegisterPackage`）

`GunsmithFramework.RegisterPackage(package)` 接受一个配置表（或直接传字符串作为 `entry`）。若在 `Autorun` 执行时框架尚未加载，把同一个表放入 `GunsmithFramework.PendingPackages`，框架启动后会自动依次注册。

```lua
GunsmithFramework.RegisterPackage({
    modDir = ...,
    id = "my_pack",
    name = "My Pack",
    entry = "Lua/Scripts/MyPack/Config.lua",
    localizationFiles = { "text/English.xml", "text/Chinese.xml" },
    -- 可选：覆盖框架 UI 文案前缀，不写也能正常工作
    -- localizationPrefix = "my.gunsmith",
    -- 可选：显式引用其他包的配置
    -- imports = { "shared_gunsmith_pack" },
    weaponTags = { "my_gunsmith_weapon" },
    partTags = { "my_gunsmith_part" },
    override = false
})
```

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `entry` | string | **必填** | 相对 `modDir` 的 Lua 配置入口（可放在模组内任意路径）。 |
| `modDir` | string | 从调用来源推断 | 模组根目录；Autorun 中通常写 `modDir = ...`。 |
| `modPath` | string | 无 | `modDir` 的别名。 |
| `id` | string | 从目录名推断 | 包唯一 ID，用于配置归属隔离和重复定义检测。 |
| `name` | string | 从 filelist/目录推断 | 显示与日志用名称。 |
| `localizationFiles` | string array | 从 filelist `<Text>` 推断 | 兼容入口推断本地化前缀时读取的文本文件。 |
| `localizationPrefix` | string | `id .. ".gunsmith"` 或自动推断 | 可选。用于默认路径和物品提示的文本键前缀（详见[第 4 节](#4-本地化配置)）。 |
| `imports` | string array | `{}` | 可选。允许本包引用其他已注册包的 platform/part/weapon/preset。 |
| `weaponTags` | string array | 从 XML tags 推断 | 注册为 Gunsmith 武器标签。 |
| `partTags` | string array | 从 XML tags 推断 | 注入 Quick Slot 容器时允许放入的部件标签。 |
| `override` | boolean | `false` | 为 `true` 时允许覆盖其他旧包的同名定义。XML 定义优先。 |

在配置入口中可通过 `GunsmithFramework.CurrentPackage()` 获取当前包信息（如 `package.modDir`）。

#### Owner 隔离规则

- 通过 `RegisterPackage` 加载的所有 platform、weapon、part、NPC preset 都会自动记录所属 package。
- **默认禁止跨包引用**：weapon 的 `platform` / root part、`defaultPart`、NPC preset 以及 UI / Quick UI 候选项均按 owner 过滤。
- 如需复用其他包的内容，声明 `imports = { "other_package_id" }`（被引入的包必须已注册）。
- `imports` 仅允许**引用**，不允许覆盖同名配置；覆盖必须显式设置 `override = true`。
- 建议所有全局配置 ID 均带模组前缀（如 `my_mod_ar_platform`、`my_mod_receiver`），避免键名冲突。
- **不要**绕过 `RegisterPackage` 直接写全局 `GunsmithFramework.Config`；未分配给包的条目不会随快照导出。

---

### 2.2 Platform（枪械平台）

Platform 定义一类武器共享的合成画布、根槽结构与路径显示名。

```lua
GunsmithFramework.Config.platforms.my_platform = {
    canvas = { w = 512, h = 160 },
    rootSlots = {
        { path = "receiver", hidden = true }
    },
    requiredSlots = { "barrel", "stock" },
    pathNameKeys = {
        receiver = "my.gunsmith.path.receiver",
        hidden_root = "my.gunsmith.path.hidden_root",
        barrel = "my.gunsmith.path.barrel",
        stock = "my.gunsmith.path.stock"
    }
}
```

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `canvas.w` / `canvas.h` | number | 是 | 合成整枪贴图的画布宽高（像素）。 |
| `rootSlots` | array | 是 | 根槽数组，必须写成 `{ { path = "receiver" } }`，不能写成键值表。 |
| `rootSlots[].path` | string | 是 | 根槽路径段，**不能包含 `/`**。 |
| `rootSlots[].hidden` | boolean | 否 | 设为 `true` 时隐藏该根槽，将其子挂点直接提升到 UI 根层显示。 |
| `pathNameKeys` | table | 是 | 路径段到本地化 key 的映射；root path 与 requiredSlots 的每一段都需要对应 key。 |
| `requiredSlots` | string array | 否 | 重要子槽列表。仅当**存在且仅存在一个 `hidden = true` 的根槽**时可用；路径写相对该 hidden root 的路径（不要包含 hidden root 自身）。 |
| `localizationPrefix` | string | 否 | 可选。覆盖该 platform 的路径 UI 文案前缀，大多数模组可省略。 |

> [!IMPORTANT]
> **重要部件（禁射）规则**：
> - `rootSlots` 中的根槽**天生就是重要槽**，无需也不应写 `required = true`。
> - 重要部件（根槽或 `requiredSlots`）允许玩家拆空，但**只要有任意重要槽为空，主武器就无法开火**，尝试开火时会提示玩家。
> - `requiredSlots` 必须是数组（如 `{ "barrel", "stock" }`），不能写成 `{ barrel = true }`；没有 hidden root 时不要写此字段。
> - 若武器使用 `SwitchableRangedWeapon` 切换到下挂武器（索引 `1`），下挂武器仍可开火，重要部件限制仅作用于主武器。

---

### 2.3 Weapon（武器）

Weapon 配置的键名必须与 XML `<Item identifier="...">` 完全一致。

```lua
GunsmithFramework.Config.weapons.my_rifle = {
    platform = "my_platform",
    requiresWorkbench = false,
    roots = {
        receiver = {
            part = "my_receiver",
            socket = { x = 256, y = 80 }
        }
    },
    preview = { padding = 12, scale = 1.0, offset = { x = 0, y = 0 } },
    inventory = { scale = 0.8, rotation = 0, padding = 2 },
    world = { scale = 1.0, rotation = 0, padding = 0, offset = { x = 0, y = 0 } },
    quickSlotTags = { "my_gunsmith_part" },
    quickSlotBindings = {
        muzzle = {
            slot = 1,
            itemPosOffset = { x = 0, y = 0 },
            rotation = 0
        }
    }
}
```

| 字段 | 类型 | 必填 / 默认值 | 说明 |
| --- | --- | --- | --- |
| `platform` | string | **必填** | 引用 `Config.platforms[platformId]`。 |
| `roots` | table | **必填** | 必须为 platform 的每个 root slot 提供配置。 |
| `roots[path].part` | string | **必填** | 默认 root part ID，该 part 的 `type` 必须等于 `path`。 |
| `roots[path].socket` | point | **必填** | root part 在画布上的连接点 `{ x, y }`。 |
| `requiresWorkbench` | boolean | 否（`false`） | 为 `true` 时，普通 `F1` 键无法打开完整改装 UI，需通过工作台打开；`Shift+F1` 的 Quick UI 仍可用。 |
| `preview` | table | 否 | UI 预览渲染参数：`padding`（≥0，默认 `12`）、`scale`（>0，默认 `1.0`）、`offset`（默认 `{0,0}`）。 |
| `inventory` | table | 否 | 物品栏图标参数：`scale`（>0，默认 `1.0`）、`rotation`（度，默认 `0`）、`padding`（≥0，默认 `0`）。 |
| `world` | table | 否 | 世界贴图参数：`scale`（>0，默认 `1.0`）、`rotation`（度，默认 `0`）、`padding`（≥0，默认 `0`）、`offset`（默认 `{0,0}`）。 |
| `quickSlotBindings` | table | 否 | 将挂点的 `mount.quick.key` 绑定到武器 `ItemContainer` 槽位（从 `0` 开始）。每个绑定含 `slot`（必填，≥0 整数）、`itemPosOffset`（可选）、`rotation`（可选，默认 `0`）。 |
| `quickSlotTags` | string array | 否 | 覆盖动态注入 Quick Slot 的 containable tags；省略时沿用所属 package 的 `partTags`。 |
| `localizationPrefix` | string | 否 | 可选。覆盖该武器属性提示的文本键前缀。 |

<details>
<summary>兼容旧字段：<code>weapon.quickSlots</code>（不推荐新模组使用）</summary>

`weapon.quickSlots` 仍可作为 fallback 被运行时读取，但不会经过同等严格的可达性校验，也不会从 `mount.quick` 自动推导锚点。新模组请统一使用 `mount.quick` + `weapon.quickSlotBindings`。

旧格式参考（数组）：
```lua
quickSlots = {
    {
        key = "muzzle",
        path = "receiver/barrel/muzzle",
        slot = 1,
        nameKey = "my.gunsmith.quick.muzzle",
        anchor = { x = 120, y = 40 },
        itemPosOffset = { x = 0, y = 0 },
        showWhenContained = { "my_suppressor_item" },
        rotation = 0
    }
}
```

</details>

---

### 2.4 Part（部件）与 Mount（挂点）

Part 描述所有可安装部件、默认结构件与附件。

```lua
GunsmithFramework.Config.parts.my_handguard = {
    type = "handguard",
    nameKey = "my.gunsmith.part.handguard",
    uiOrder = 0,
    provides = { "my_ar_handguard" },
    excludes = { "my_conflicting_part" },
    groups = { "my_mod:long_handguard" },
    item = {
        identifier = "my_handguard_item"
    },
    visual = {
        texture = "%ModDir%/Items/my_parts.png",
        source = { x = 0, y = 64, w = 160, h = 48 },
        attachPoint = { x = 10, y = 24 },
        order = 20,
        scale = 1.0
    },
    stats = {
        Ergonomics = 2,
        RangedSpreadReduction = 0.05
    },
    mounts = {
        {
            path = "muzzle",
            partType = "muzzle",
            nameKey = "my.gunsmith.path.muzzle",
            accepts = { "my_muzzle" },
            defaultPart = "my_flash_hider",
            anchor = { x = 150, y = 20 },
            visualOrder = 30,
            quick = {
                key = "muzzle",
                nameKey = "my.gunsmith.quick.muzzle",
                showWhenContained = { "my_flash_hider_item", "my_suppressor_item" }
            }
        }
    }
}
```

#### Part 字段说明

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `type` | string | **是** | 部件类型。装在根槽时必须等于 root `path`；装在子挂点时必须等于 `mount.partType`（或未写时的 `mount.path`）。 |
| `nameKey` | string | **是** | UI 显示名本地化 key。 |
| `provides` | string array | **是** | 兼容性标签；必须与目标 mount 的 `accepts` 至少有一个交集。 |
| `item.identifier` | string | 条件必填 | 真实 XML 物品 identifier。非默认部件必须提供 `item.identifier` 或 `item.virtual = true`。 |
| `item.virtual` | boolean | 条件必填 | 为 `true` 表示无需真实物品。 |
| `uiOrder` | number | 否（`0`） | 配件列表排序权重，越小越靠前；同权重按 part ID 排序；`[空]` 始终排在最前。 |
| `excludes` | string array | 否 | 与指定 part ID 双向互斥（详见 [2.5](#25-配件互斥excludes-与-exclusivegroups)）。 |
| `groups` | string array | 否 | 所属分类组；配合 `Config.exclusiveGroups` 实现组间互斥。 |
| `visual` | table | 否 | 视觉图层配置。无 `visual` 的部件仍参与兼容、默认树与属性计算，但不绘制贴图。 |
| `visual.texture` | string | `visual` 存在时必填 | 贴图路径，支持 `%ModDir%`。 |
| `visual.source` | rect | `visual` 存在时必填 | `{ x, y, w, h }`，图片像素裁切区域。 |
| `visual.attachPoint` | point | 与 `relativeOffset` 二选一 | `source` 内的连接点坐标。 |
| `visual.relativeOffset` | point | 与 `attachPoint` 二选一 | 相对挂点锚点的绘制偏移。（旧字段 `visual.offset` 已废弃，请勿使用。） |
| `visual.order` | number | 否（`0`） | 图层绘制顺序；会被目标 mount 的 `visualOrder` 覆盖。 |
| `visual.scale` | number > 0 | 否（`1.0`） | 单个部件图层缩放。 |
| `stats` | table | 否 | 属性修正表，值必须为 `number`（详见[第 5 节](#5-数值属性partstats)）。 |
| `mounts` | array | 否 | 该部件安装后向下提供的子挂点数组。 |
| `quickAttachmentTransform` | table | 否 | 高级选项，仅含 `muzzleOutletOffset`（详见 [3.2](#32-枪口出口偏移与粒子跟随)）。 |

#### Mount 字段说明（`part.mounts` 必须是数组）

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `path` | string | **是** | 子路径段，自动拼接到父路径后（如 `receiver/handguard/optic_mount`）。 |
| `accepts` | string array | **是** | 接受的 `provides` 标签列表。 |
| `partType` | string | 否 | 要求子部件的 `type`；省略时默认等于 `path`。 |
| `nameKey` | string | 否 | 子槽显示名本地化 key；省略时回退到 `platform.pathNameKeys[path]`。 |
| `defaultPart` | string | 否 | 生成默认装配树时使用的子部件。 |
| `emptyPart` | string | 否 | 选择 `[空]` 时在内部安装的虚拟占位部件，可继续提供下级挂点，且不会在 UI 中显示为第二个选项。 |
| `anchor` | point | 否 | 子挂点坐标，**相对父部件的 `visual.attachPoint`**。 |
| `visualOrder` | number | 否 | 覆盖安装在此挂点上的子部件 `visual.order`。 |
| `quick` | table | 否 | 暴露为 Quick Slot：`key`（存在 `quick` 时必填，对应 `weapon.quickSlotBindings`）、`nameKey`（可选）、`showWhenContained`（可选，string array，仅当槽内为指定 XML item 时显示原生容器槽）。 |

#### `defaultPart` 与 `emptyPart` 规则

- 两者指定的 part 都必须存在，且满足该 mount 的 `partType` 与 `accepts`。
- `emptyPart` 必须声明 `item = { virtual = true }`，且不能带 `item.identifier`。
- `emptyPart` 在状态中会被视为“已安装”，因此表示可用空挂点时**不要**将该路径列入 `requiredSlots`。
- 默认配件树最大深度为 **32**，不允许形成循环引用。

---

### 2.5 配件互斥（`excludes` 与 `exclusiveGroups`）

框架提供两种互斥方式，均在运行时按**双向互斥**处理，**无需反向重复声明**：

1. **少量点对点冲突 → 使用 `part.excludes`**
   ```lua
   parts.my_long_handguard.excludes = { "my_short_barrel" }
   ```
2. **大量类别间冲突 → 使用 `part.groups` + `Config.exclusiveGroups`**
   ```lua
   parts.my_long_handguard.groups  = { "my_mod:long_handguard" }
   parts.my_short_barrel.groups    = { "my_mod:short_barrel" }
   parts.my_short_barrel_v2.groups = { "my_mod:short_barrel" }

   GunsmithFramework.Config.exclusiveGroups["my_mod:short_barrel"] = {
       "my_mod:long_handguard"
   }
   ```
   - 同组配件之间**不会**互相冲突；只有两个配件所属的不同组在 `exclusiveGroups` 中声明了互斥关系时才会冲突。
   - 单个配件可加入多个组；组名是全局字符串，请统一加模组前缀（如 `my_mod:short_barrel`）。

---

### 2.6 贴图坐标、兼容性与存档限制

#### 贴图坐标换算公式

```text
root draw offset  = root.socket - root.attachPoint * root.scale
child anchor      = parent draw offset + (parent.attachPoint + mount.anchor) * parent.scale
child draw offset = child anchor - child.attachPoint * child.scale
```

> 推荐使用 [`GunsmithAnchorEditor/index.html`](../GunsmithAnchorEditor/index.html) 可视化对齐，避免手算出错。

#### 兼容性校验顺序

尝试将某个 `part` 安装到 `path` 时，框架依次校验：

1. `part` ID 存在（且符合 owner / `imports` 权限）。
2. `part.type` 等于该 `path` 期望的部件类型。
3. 不与当前已安装的其他部件互斥（`excludes` / `exclusiveGroups`）。
4. 若为根槽：不检查 `accepts`，仅检查 `type`。
5. 若为子挂点：`mount.accepts` 必须存在，且与 `part.provides` 有交集。

#### 存档长度上限

- 武器保存状态的完整 JSON 上限为 **8192 字符**（含所有路径与部件 ID）。
- 换件前框架会校验长度，超限时直接拒绝换件并保留原存档，不会截断 JSON。配件树较深时，建议使用简短的路径段与 ID。

---

## 3. 旧版系统配置

武器物品仍需要 `<GunsmithData />`。真实物品、原版容器和工作台的声明方式与 XML 扩展包相同，参见 [Quick Slot](../README.md#快拆与真实容器) 和 [工作台](../README.md#工作台与制造配方)。

### 3.1 Quick Slot 配置

Quick Slot 将挂点与武器自身的真实 `ItemContainer` 槽位双向同步：

```text
part.mounts[].quick.key  ──(按 key 匹配)──▶  weapon.quickSlotBindings[key]  ──▶  武器 ItemContainer 槽位（0-based）
```

> [!IMPORTANT]
> `quickSlotBindings` 的键是 **`quick.key`**，**不是**完整部件路径。完整路径由框架根据当前已安装部件树自动解析。

#### 三步配置示例

**1. 在提供挂点的父部件上声明 `mount.quick`**
```lua
parts.my_barrel = {
    type = "barrel",
    nameKey = "my.gunsmith.part.barrel",
    provides = { "my_barrel" },
    item = { virtual = true },
    visual = {
        texture = "%ModDir%/Items/my_parts.png",
        source = { x = 0, y = 0, w = 160, h = 40 },
        attachPoint = { x = 8, y = 20 }
    },
    mounts = {
        {
            path = "muzzle",        -- 决定路径段
            partType = "muzzle",
            nameKey = "my.gunsmith.path.muzzle",
            accepts = { "my_muzzle" },
            anchor = { x = 152, y = 20 },
            quick = {
                key = "muzzle",     -- 武器绑定用的稳定 key（可与 path 同名，但含义不同）
                nameKey = "my.gunsmith.quick.muzzle",
                showWhenContained = { "my_suppressor_item" } -- 可选：仅控制原生槽何时显示，不影响兼容性
            }
        }
    }
}
```

**2. 在武器上绑定真实容器槽位**
```lua
weapons.my_rifle.quickSlotTags = { "my_gunsmith_part" }
weapons.my_rifle.quickSlotBindings = {
    muzzle = {
        slot = 1,                           -- 必填，非负整数；同一武器下不可重复
        itemPosOffset = { x = 0, y = 0 },   -- 可选，相对 mount anchor 的显示偏移
        rotation = 0                        -- 可选，显示旋转角度
    }
}
```

**3. 确保配件 Part 与 XML 物品能互相匹配**
- `part.type` == `mount.partType`（或 `mount.path`）
- `part.provides` 与 `mount.accepts` 有交集
- `part.item.identifier` == XML `<Item identifier="...">`
- XML Item 带有 `weapon.quickSlotTags` 或所属包 `partTags` 允许的 tag

<details>
<summary>进阶示例：多层嵌套路径的 Quick Slot（如 <code>receiver/stock_mount/stock</code>）</summary>

```lua
parts.my_receiver.mounts = {
    {
        path = "stock_mount",
        accepts = { "my_buffer_tube" },
        defaultPart = "my_buffer_tube",
        anchor = { x = -60, y = 0 }
    }
}

parts.my_buffer_tube = {
    type = "stock_mount",
    provides = { "my_buffer_tube" },
    item = { virtual = true },
    mounts = {
        {
            path = "stock",
            accepts = { "my_stock" },
            anchor = { x = -16, y = 0 },
            quick = { key = "stock" }   -- 写在最终提供 stock 挂点的父部件上
        }
    }
}

weapons.my_rifle.quickSlotBindings = {
    stock = { slot = 2 }                -- 仍写 quick.key，不要写完整路径
}
```

要点：
- 如果有多个可替换的 buffer tube 都希望支持快速换枪托，每个 buffer tube 都需要提供带相同 `quick.key = "stock"` 的 `stock` mount。
- 运行时仅为**当前已安装部件树中实际存在**的 Quick mount 生成槽位。

</details>

### 3.2 枪口出口偏移与粒子跟随

如果枪口附件（消音器、制退器）或下挂武器改变了实际枪口位置，想让枪口火光/火花等粒子自动跟随当前枪口，按下面两步配合使用。

> [!NOTE]
> **普通部件不需要此字段**：瞄具、握把、只改外观的护木/枪托均无需配置 `quickAttachmentTransform`，常规贴图对齐仍只看 `visual.attachPoint` 和 `mount.anchor`。

#### 在配件上声明 `muzzleOutletOffset`

```lua
parts.my_suppressor = {
    type = "muzzle",
    nameKey = "my.gunsmith.part.suppressor",
    provides = { "my_muzzle" },
    item = { identifier = "my_suppressor_item" },
    visual = {
        texture = "%ModDir%/Items/my_parts.png",
        source = { x = 0, y = 48, w = 64, h = 24 },
        attachPoint = { x = 4, y = 12 }
    },
    quickAttachmentTransform = {
        -- 单位为 Gunsmith canvas 像素（x 向右，y 向下），相对该 Quick Slot 的 anchor 偏移
        muzzleOutletOffset = { x = 60, y = 0 }
    }
}
```

- 目前仅识别两个 `quick.key`：
  - **`muzzle`**：主枪口（注册为 `primary` barrel rule）。
  - **`lower_rail`**：专为 **Vanilla-Components-Expanded (VCE)** 下挂武器准备的兼容路径（仅在所装部件声明了 `muzzleOutletOffset` 时注册；不使用 VCE 时普通下导轨附件无需使用该 key）。
- 省略此字段等价于 `{ x = 0, y = 0 }`（无额外偏移）。

需要让火光跟随出口时，参见 [枪口偏移与粒子](../README.md#枪口偏移与粒子)。

### 3.3 NPC 预设（NPC Presets）

#### 1. Lua 中定义预设 Profile

```lua
local profiles = GunsmithFramework.Config.npcPresets.profiles

profiles.guard_rifle = {
    weapon = "my_rifle",    -- 可选但推荐：限定武器 XML identifier，不匹配时忽略
    parts = {               -- path -> part id；未列出的路径保持默认
        receiver = "my_receiver",
        ["receiver/barrel"] = "my_barrel_short",
        ["receiver/handguard"] = "my_handguard",
        ["receiver/handguard/top_rail/optic_mount"] = "my_red_dot",
        ["receiver/handguard/bottom_rail/grip_mount"] = "my_vertical_grip",
        ["receiver/barrel/muzzle"] = "my_suppressor"
    }
}
```

#### 2. XML 中引用预设

```xml
<Item identifier="my_rifle" gunsmithpreset="guard_rifle">
  <Item identifier="my_magazine" />
</Item>
```

> [!WARNING]
> **不要**在 NPC XML 里把瞄具、握把、枪口等 Quick Slot 配件手动塞进武器容器。把它们写在 Lua profile 的 `parts` 中，框架会自动为带有 `part.item.identifier` 的 Quick Slot 部件生成真实物品（若无 `item.identifier`，则仅生效视觉与属性）。

应用预设前，C# 会检查武器、路径、兼容性和互斥关系。若无法完整应用预设，会保留原装配。已有非空存档的武器跳过预设。

## 4. 本地化配置

`part.nameKey`、`mount.nameKey`、`mount.quick.nameKey` 与 `platform.pathNameKeys` 都使用完整文本键。旧包可以通过 `localizationFiles` 帮助兼容入口推断前缀。详见 [文本键与本地化](../README.md#文本键与本地化)。

## 5. 数值属性（`part.stats`）

`part.stats` 使用数值。属性名区分大小写，未知属性不会生效。

```lua
stats = {
    Ergonomics = 3,
    RangedSpreadReduction = 0.05,
    WeaponsSkillBonus = 10
}
```

完整属性列表及单位见 [新版属性说明](../README.md#部件属性)。

## 6. 旧版配置接口速查

```lua
-- 配置表（第三方模组主要使用这些表）
GunsmithFramework.Config.platforms
GunsmithFramework.Config.weapons
GunsmithFramework.Config.parts
GunsmithFramework.Config.exclusiveGroups
GunsmithFramework.Config.npcPresets.profiles

-- 常用函数
GunsmithFramework.RegisterPackage(package) -- 注册扩展包
GunsmithFramework.CurrentPackage()         -- 在入口脚本中获取当前包信息
```

## XML 与旧配置字段对照

迁移时保持标识不变，按下表将 Lua 字段转为 XML。XML 使用下表中的元素名和小驼峰属性名。列表属性用逗号分隔，布尔值用 `true` 或 `false`，小数使用英文小数点。

| 旧配置 | XML 写法 |
| --- | --- |
| 包级元数据 | `<GunsmithConfig id="..." imports="base,extra" weaponTags="..." partTags="..." localizationPrefix="..." override="false">`。XML 包请显式指定需要的标签 |
| `Config.platforms[id]` | `<Platform id="..." requiredSlots="barrel,stock">` 下放 `Canvas`、可重复的 `RootSlot` 和 `PathName`。使用相对必填路径时需要唯一的隐藏根槽 |
| `Config.weapons[identifier]` | `<Weapon id="..." platform="..." requiresWorkbench="true" quickSlotTags="...">` 下放 `Root`、`Preview`、`Inventory`、`World`。显示参数用 `scale`、`rotation`、`padding` 和子元素 `Offset` |
| `weapon.quickSlotBindings[key]` | `<QuickSlotBinding key="optic" slot="2" rotation="0"><ItemPosOffset x="0" y="0" /></QuickSlotBinding>`。槽位从 0 开始 |
| `Config.parts[id]` | `<Part id="..." type="..." nameKey="..." provides="..." uiOrder="0" groups="..." excludes="...">`。真实件使用 `<Item identifier="..." />`，虚拟件使用 `<Item virtual="true" />` |
| `part.visual` | `<Visual texture="%ModDir%/layer.png" order="1" scale="1">` 下放 `<Source x="0" y="0" w="32" h="16" />`，并指定 `AttachPoint` 或 `RelativeOffset` 之一。贴图路径相对声明部件的包解析 |
| `part.stats` | `<Stats Ergonomics="5" RangedSpreadReduction="0.1" />` |
| `part.mounts[]` | `<Mount path="top" partType="sight" accepts="rail" defaultPart="..." emptyPart="..." visualOrder="5">` 下可放 `Anchor`、`<Quick key="optic" showWhenContained="scope" />` |
| `part.quickAttachmentTransform` | `<QuickAttachmentTransform><MuzzleOutletOffset x="12" y="0" /></QuickAttachmentTransform>` |
| `Config.exclusiveGroups[id]` | 根元素下的 `<ExclusiveGroup id="my:short" excludes="my:long" />` |
| `Config.npcPresets.profiles[id]` | `<NpcPreset id="..." weapon="my_rifle"><Install path="receiver/top" part="my_sight" /></NpcPreset>`。可重复写 `Install` |
