# Gunsmith Anchor Editor

在 Chrome 或 Edge 中打开 [index.html](index.html)，即可在本地裁切贴图、拾取坐标并生成 XML 片段。右上角可切换简体中文和 English。编辑器只读取 Mod 文件，**保存工程** 写入的是编辑器 JSON。完整配置规则见[主指南的贴图裁切、坐标与锚点编辑器](../README.md#4-贴图裁切坐标与锚点编辑器)。

## 载入武器或部件

- **读取 Mod 目录**　选择含有 `filelist.xml` 的目录。编辑器读取清单中登记的 `GunsmithConfig` 文件，并尝试加载预览用的贴图。
- **导入 XML**　一次选中武器、部件和挂点模板所在的配置文件。只选部件文件也可以。找不到贴图时，用 **项目根目录** 指定 Mod 目录，或用 **导入精灵图** 手动选图。
- **载入装配示例**　用内置的通用武器练习取点。示例坐标和贴图路径可按自己的素材修改。

默认载入第一把武器。没有武器时，载入第一个部件。在下拉框选择 `Weapon` 或 `Part` 后点击 **载入**，会按原始配置重建预览。切换前请保存需要保留的修改。

`Weapon` 自身就是装配树的起点。`canvas` 决定画布宽高，`rootSocket` 指定枪身锚点。预览沿每个 `Mount` 的 `default` 逐级装入部件，缺失的默认件会列在状态提示中。`empty` 指定游戏中拆空后使用的虚拟占位件，不会自动加入初始预览。单独载入 `Part` 时，编辑器将它放在临时画布中央。

## 用一个瞄具练习取点

把下面的配置保存为 XML 并导入。将两处 `texture` 换成自己的贴图，按实际图像调整 `source`。即使还没有贴图，也可以先在下方预览中查看锚点。

```xml
<GunsmithConfig package="example">
  <Weapon id="my_carbine" canvas="320,120" rootSocket="120,60">
    <Visual texture="%ModDir%/Sprites/carbine_body.png"
            source="0,0,160,64" attachPoint="80,32" order="20" />
    <QuickSlot key="optic" slot="1" />
    <Mount id="optic" accepts="carbine_optic" default="my_red_dot"
           anchor="-8,-26" quick="optic" order="30" />
  </Weapon>
  <Part id="my_red_dot" tags="carbine_optic" category="optic">
    <Visual texture="%ModDir%/Sprites/attachments.png"
            source="0,20,34,20" attachPoint="17,18" />
  </Part>
</GunsmithConfig>
```

1. 选中 `my_carbine`，点击 **取 rootSocket**，在下方预览中单击枪身的定位点。也可以直接填写 `rootSocket x` 和 `rootSocket y`。
2. 选中 `my_red_dot`，点击 **框选 source**，在上图拖出瞄具的裁切框。用黄色控制点调整边界，再点 **取 attachPoint**，在裁切框内单击瞄具底部的连接点。
3. 此时 **编辑挂点** 默认显示 **父挂点**。点击 **取 anchor**，在下图单击枪身上安装瞄具的位置。也可以选中 `my_carbine`，在 **编辑挂点** 中选择 `optic`，调整同一个挂点。没有安装部件的挂点也可以这样编辑。
4. 选中瞄具并点击 **生成 XML 片段**。瞄具自身的裁切框和连接点在 `Part` 中，安装位置在父级 `Weapon` 的 `Mount` 中。

上例的枪身锚点为 `(120,60)`，挂点偏移为 `(-8,-26)`，所以瞄具连接点落在 `(112,34)`。减去瞄具的 `attachPoint` 后，图层左上角为 `(95,16)`。

## 坐标与操作

坐标向右、向下为正。蓝色标记对应 `rootSocket`，绿色对应 `attachPoint`，橙色对应当前编辑的 `anchor`。

| 字段 | 参照位置 |
| --- | --- |
| `Weapon.canvas` | 画布宽、高。图层被裁切时可增大画布并调整 `rootSocket` |
| `Weapon.rootSocket` | 相对画布左上角的枪身锚点 |
| `Visual.source` | 相对原图左上角的 `x,y,宽,高`，四项为整数，宽高必须为正 |
| `Visual.attachPoint` | 相对裁切框左上角的连接点。绘制时乘以本图层的 `scale` |
| `Visual.relativeOffset` | 图层左上角相对自身锚点的偏移。与 `attachPoint` 二选一，切换定位方式时自动换算 |
| `Mount.anchor` | 相对父级锚点的偏移。乘以父图层的 `scale`，父图层使用 `relativeOffset` 时还要加上该偏移 |

- 方向键或小键盘 8、2、4、6 微调当前模式的坐标，按住 Shift 每次移动 10。若焦点在输入框或下拉框中，先点击模式按钮。
- 滚轮缩放，中键拖动视图。选择 **移动视图** 后可用左键拖动。
- **查看图片** 只切换上图。右侧 **图片** 更改当前图层的贴图。若浏览器只提供文件名，请补全 `texture` 路径，例如 `%ModDir%/Sprites/parts.png`。
- 眼睛按钮只影响预览。取消勾选 **Visual** 会从导出节点移除图层，挂点仍可保留。挂点的 `order` 优先于装入部件的 `Visual.order`。

## 把 XML 片段放回配置

**生成 XML 片段** 和 **复制 XML** 只处理当前选择。一个片段可能含有两个同级节点，按下表分别放回原配置。

| 当前选择 | 导出内容 | 更新位置 |
| --- | --- | --- |
| 武器 | `Weapon` | 原文件的 `GunsmithConfig` 下，按武器 `id` 替换。画布、枪身锚点和 `QuickSlot` 都在这里 |
| 装配树中的子部件 | `Mount` 和 `Part` | 按 `Mount.id` 更新父级 `Weapon` 或 `Part` 下的挂点，再按 `Part.id` 更新部件原文件 |
| 单独载入的部件 | `Part` | 只替换部件本身。临时画布和定位点不写入部件 |

- 新增部件时填写 `id`、`tags`、**父级** 和 `Mount id`。`category` 只用于加工台分组，省略时默认取第一个标签。新挂点以部件的 `tags` 填充 `accepts`，以部件的 `id` 填充 `default`。
- 导入的节点保留已有的 `Stats`、`item`、`virtual`、`quick` 等配置。需要快拆时，在挂点写 `quick="optic"`，在武器下用同名 `QuickSlot.key` 绑定实际容器槽号。示例中的槽号需要按自己的武器核对。
- 只有 `Part` 继承本文件的 `Defaults`。与默认值相同的字段可能在导出时省略，因此应将部件放回原文件。
- 同包文件可共用 `MountTemplate`。未修改的模板保留 `UseMounts`。只想调整一个引用时，修改坐标后导出引用模板的父级 `Weapon` 或 `Part`，用展开的挂点替换该处引用。要让所有引用同步变化，直接修改原模板。
- 改名、移动或删除部件后，请核对相关引用。编辑器只预览默认装配。在游戏中执行 `GunsmithFrameworkValidate` 检查配置和预设，再实测物品绑定、互斥规则和显示效果。

## 保存和重开工程

**保存工程** 会更新通过可写文件选择器打开的工程 JSON。没有可写目标时，浏览器会提示选择位置或下载文件。读取 Mod 或导入 XML 后，编辑器会断开上一个 JSON 的写入目标。

- **导出(相对路径)** 只记录贴图路径。换电脑后可重新选择项目根目录。
- **导出(内嵌图片)** 将可读取的图片写入 JSON，适合移交工程。
- **导入工程 JSON** 可继续编辑旧工程。符合旧版格式的工程仍可使用 **旧工程 · 导出 Lua**。切换语言不会修改工程中的标识符或坐标。

## English quick start

Open [index.html](index.html) in Chrome or Edge and choose **English**. Use **Open mod folder** for a folder containing `filelist.xml`, or **Import XML** to select the weapon, parts and templates together. Pick a `Weapon` or `Part` and click **Load**. Save any edits before switching targets.

On the top image, use **Select source** to crop a sprite and **Pick attachPoint** to mark its connection point. In the lower preview, use **Pick rootSocket** to position the weapon. Choose **Parent mount** or a specific Mount ID under **Edit anchor**, then use **Pick anchor** to position that mount. Arrow keys nudge the point. Hold Shift for steps of 10.

**Generate XML** exports the selected `Weapon` or `Part`. For an installed part, put the separate `Mount` back on its parent. Keep each part in its original file so its `Defaults` still apply. To change one use of a shared template, export the parent that references it. **Save project** stores an editor JSON file. The editor leaves source XML files untouched.
