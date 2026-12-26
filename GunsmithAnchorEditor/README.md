# Gunsmith Anchor Editor

用浏览器打开 [index.html](index.html) 即可使用。编辑器是一个离线 HTML 文件，适合从贴图取点、预览默认装配和生成 [GunsmithFramework XML 片段](../README.md#坐标属性)。右上角可切换 **简体中文 / English**。浏览器允许本地存储时会记住语言，切换语言不会改动部件 ID、挂点路径、名称或坐标。

## 从已有 Mod 开始

1. 在 Edge 或 Chrome 中点击 **读取 Mod 目录**，选择包含 `filelist.xml` 的目录。例如 DDA 的根目录是 `Deep-Diving-Armory`。编辑器只读清单中注册的 `GunsmithConfig` 文件，并按贴图路径装载当前装配用到的图片。
2. 默认显示第一把武器。选择 `Weapon · deep_hk416` 可以查看 HK416 的默认装配。选择 `Part · deep_ar15_handle_rear_sight` 再点 **载入** 可以单独编辑提把。载入会重新从所选配置建立预览，切换前请保存需要保留的工作。
3. 在右侧部件列表选中部件，上方显示对应贴图，下方显示平台画布。眼睛按钮只控制预览可见性。
4. 调整坐标后点 **生成 XML 片段**，按下文说明把需要更新的节点复制到源文件。**编辑器不会直接写回 Mod XML。**

也可以用 **导入 XML** 同时选择多个以 `GunsmithConfig` 为根的文件。要看整枪，需一并选择平台、武器和相关部件文件。同一批文件中若没有武器，编辑器会展示第一个部件。缺失的子部件会列在状态提示中。单独选文件时浏览器可能隐藏所在目录，可用 **项目根目录** 补充贴图来源，或用 **导入精灵图** 手动选图。

编辑器按 `Root.part`、`Mount.defaultPart` 和 `emptyPart` 构建预览。平台 `Canvas` 决定画布尺寸，多个根部件使用各自的 `socket`。单独预览部件时放在临时画布中心，不会为它生成武器根槽。物品兼容、跨包引用和实际游戏效果请在游戏中复核。

## 取点

| 目标 | 操作 | XML |
| --- | --- | --- |
| 裁切区域 | 在上图拖出矩形。拖动黄色控制点调整大小 | `Visual source="x,y,w,h"` |
| 部件连接点 | 选 `attachPoint`，在上图点击部件接触父件的位置 | `Visual attachPoint="x,y"` |
| 图层左上角偏移 | 将定位方式切换为 `relativeOffset`，输入偏移，或在上图拾取对应连接点 | `Visual relativeOffset="x,y"` |
| 根坐标 | 选中这条分支上的部件，点 **取 socket**，在下图点击 | `Root socket="x,y"` |
| 当前部件的安装位置 | 选 **父挂点** 和 **取 anchor**，在下图点击 | 父部件的 `Mount anchor="x,y"` |
| 当前部件提供的挂点 | 在 **编辑挂点** 中选择路径，在下图点击。空挂点也可编辑 | 当前部件的 `Mount anchor="x,y"` |

坐标向右、向下为正。裁切框使用整数，宽高必须大于零。其余坐标支持负数、小数和零。切换定位方式会换算当前图层位置，导出时只保留一种定位属性。父件采用 `relativeOffset` 时，其子挂点从加上偏移后的原点计算。

- 方向键或小键盘 8、2、4、6 微调当前模式的坐标，按住 Shift 每次移动 10。焦点在输入框或下拉框时先点击画布或模式按钮。
- 鼠标滚轮以指针为中心缩放，中键拖动画布。选择 **移动视图** 后也可以用左键拖动。
- **查看图片** 只切换上图。右侧 **图片** 修改部件绑定的贴图。浏览器只提供文件名时，请核对 `texture` 的完整路径，例如 `%ModDir%/GunSmith/AR/Main/HK416.png`。原版 `Content/…` 路径可原样保留，图片不在 Mod 内时需手动提供预览图。
- 属性件或虚拟结构件可以取消勾选 **Visual**。没有图层的父件仍能提供挂点。图层使用自身的 `scale` 和 `order`，安装位置提供的 `visualOrder` 优先。

## 把 XML 片段放回配置

**生成 XML 片段** 针对当前选中部件。输出可能含多个同级元素，分开放回下表所列位置即可。**复制 XML** 会根据最新字段重新生成。

| 输出 | 放置位置 |
| --- | --- |
| `Canvas` | 对应的 `Platform` 下。画布没改时可跳过 |
| `Root` | 对应的 `Weapon` 下，替换相同 `path` 的根节点 |
| 独立的 `Mount` | 父部件下，替换同一路径的挂点 |
| `Part` | 原部件所在文件的 `GunsmithConfig` 下，替换同一 ID 的部件 |

例如选中 DDA 的 `deep_ar15_handle_rear_sight`，在 **编辑挂点** 中选 `optic_mount`，修改锚点后生成片段。这个挂点在提把的 `Part` 内，修改时保留 `Quick` 和 `visualOrder`。如果调整的是提把本身在上机匣上的安装位置，应更新上机匣的 `rear_sight_mount`。

- 从 XML 导入的部件保留 `Stats`、`Item`、`Quick`、`nameKey` 等原有内容。与当前文件 `Defaults` 相同的字段自动省略，沿用原文件的 `autoBindItems`、默认值和本地化设置。
- 未改动的模板引用保留为 `UseMounts`。单独调整模板挂点时，导出的当前 `Part` 会将这组挂点展开，其他引用模板的部件不受影响。如果希望全部共用新坐标，直接把坐标改到原 `MountTemplate` 中。
- 从空工程新建部件时，填写 ID、`type`、`provides`、父部件和 `path`。根部件的 `type` 应与根槽路径一致。未填 `provides` 时用类型作为初始标签。新挂点按子部件的类型、标签和 ID 生成 `partType`（有需要时）、`accepts` 和 `defaultPart`。请按实际需求核对这些值，并在原配置中完成物品绑定和快拆槽映射。
- 这是坐标编辑工具。改 ID、移动部件或删除预览层后，请自行核对其他文件中的引用、已有挂点和默认装配。最后在游戏中执行 `GunsmithFrameworkValidate`，检查预览、背包和手持显示。

## 保存和重开工程

**保存工程** 保存编辑器 JSON。之前通过可写文件选择器打开的 JSON 会原位更新，其他情况选择保存位置或由浏览器下载。读取 Mod 或 XML 后会断开上个 JSON 的写入目标。

- **导出(相对路径)** 只保存贴图路径，文件较小。换电脑后选择对应 Mod 的项目根目录。
- **导出(内嵌图片)** 将图片数据一并写入 JSON，方便移交。图片必须能正常读取。
- **导入工程 JSON** 可继续编辑，包括旧工程的图层、取点和可见性。编辑器语言偏好独立保存。

## English quick start

Open [index.html](index.html) in Edge or Chrome and choose **English** in the top-right corner. **Open mod folder** reads the XML files registered in `filelist.xml`. Alternatively, **Import XML** accepts multiple configuration files. Select a weapon or a part and click **Load**. Save your current project before switching targets.

Crop sprites and pick attachment points on the top canvas. Pick root sockets and mount anchors on the lower canvas. **Edit anchor** selects either the incoming parent mount or a mount provided by the selected part. Use the arrow keys to nudge, Shift for larger steps, the wheel to zoom and the middle button to pan.

**Generate XML** produces snippets for the selected part. Place `Canvas` in the platform, `Root` in the weapon and the incoming `Mount` in its parent part. Keep `Part` in its original file so its defaults and templates still apply. Editing a shared anchor expands that template for the selected part only. Mod files stay read-only. **Save project** stores an editor JSON file for later use.
