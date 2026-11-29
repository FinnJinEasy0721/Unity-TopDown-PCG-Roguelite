# 街道路牌 · Unity 接入说明

## 0. 目录里有什么

```
unity/
├─ street_sign.fbx          ← 合并成 1 个 mesh 的引擎版（1492 面）
├─ sign_face.png            ← 牌面贴图，Unity 按名字自动找
├─ Editor/
│   └─ StreetSignSetup.cs   ← 一键设置脚本：导入参数 + 材质 + 碰撞 + Prefab
└─ README_Unity.md
```

## 1. 三步接入

1. 把整个 `unity/` 文件夹拖进 `Assets/`（**必须保留 `Editor` 这个文件夹名**，否则菜单出不来）。
2. 等 Unity 编译完，点菜单 **Tools ▸ 街道路牌 ▸ 一键设置**。
3. 完成。`Assets/unity/StreetSign.prefab` 生成好，直接拖进场景就能用。

如果需要手工配置，按下面第 3 节的表逐项对。

## 2. 模型已经处理好的事（不用再调）

| 项 | 状态 |
|---|---|
| 坐标轴 | Y 向上、**牌面朝 +Z**（Unity 的 forward 方向），已用 GLB 顶点包围盒反查确认 |
| 单位 | 1 Blender 米 = 1 Unity 单位，总高 **1.6555** |
| 原点 | 在**底座中心、贴地 y=0**，直接拖到地面上就对 |
| 网格 | 合并成 1 个 `SM_StreetSign`，**1492 三角面 / 768 顶点** |
| 材质槽 | 4 个，顺序固定为 `M_Panel_Metal(0) · M_Sign_Face(1) · M_Post_Metal(2) · M_Bolt(3)` |
| UV | 1 套 `UVMap`，牌面正面严格 0–1 |
| 贴图 | 已内嵌在 `sign_face.png`，3080×1042 |

> 相比出图用的高模（3124 面），引擎版把 6 颗螺栓从 236 面/颗砍到 44 面/颗、管体从 48 段降到 36 段，
> 整体面数砍掉 **52%**，视觉在正常观看距离下没有区别。要更高精度的特写版，用根目录的 `street_sign.glb`。

## 3. 如果不用脚本，手工设置的对照表

### Model Importer（选 `street_sign.fbx`）

| 项 | 值 | 为什么 |
|---|---|---|
| Scale Factor | **1** | 不是 1 就会出现 0.01 倍或 100 倍 |
| Convert Units | 勾上（默认） | — |
| Import Animation | **关** | 静态道具 |
| Generate Lightmap UVs | **开** | 要烘光照就必须有 |
| Mesh Compression | **Off** | 面数很少，压缩反而掉精度 |
| Read/Write | 关 | 省内存 |
| Normals | Import | — |
| **Tangents** | **None** | 没用做法线贴图，省 4 字节/顶点 |
| Material Import | **None**（不导入） | 材质我们用脚本给的 |

### Texture Importer（选 `sign_face.png`）

| 项 | 值 | 为什么 |
|---|---|---|
| Texture Type | Default | — |
| sRGB | **开** | 关掉蓝色会发灰发暗 |
| Generate Mip Maps | **开** | 远处不闪 |
| **Aniso Level** | **8** | 斜看牌面不糊，这是路牌最常被看到的视角 |
| Wrap Mode | **Clamp** | 不重复、边缘不渗色 |
| Max Size | **4096** | 原图 3080 宽，别让 Unity 压到 2048 |
| **Non-Power of 2** | **None** ★ | **最关键的坑**：3080×1042 是非 2 的幂，默认会缩成 2048×1024 并轻微变形；设成 None 才能保持比例 |
| Compression | High Quality | 文字边缘更干净 |

> `Non-Power of 2` 那个选项默认是 `ToNearest`，很多人换完贴图发现文字"变胖了"就是它干的。

## 4. 换贴图（Unity 侧）

### 场景 A：只保留一种文案

直接把新的 PNG 覆盖 `Assets/unity/sign_face.png`，Unity 自动重导入，**材质引用不变，场景里所有路牌一起更新**。零操作。

### 场景 B：场景里要同时出现好几种文案

一个材质只能挂一张贴图，所以要复制材质：

1. 复制 `Assets/unity/sign_face.png` → `sign_face_chongqing.png`（换成新文案的图）
2. 复制 `Assets/unity/Materials/M_StreetSign_Face.mat` → `M_StreetSign_Face_Chongqing.mat`
3. 在新材质上把 Base Map 换成新 PNG
4. 复制 `StreetSign.prefab` → `StreetSign_Chongqing.prefab`，把渲染器的**第 1 号材质槽**（Index 1）换成新材质

`textures/variants/` 里已经有 4 套现成文案的 PNG，可以直接拿来练手。

> 要几十种文案同场景、又不想爆材质数量，走图集/Texture2DArray + 运行时换 UV 偏移那条路。
> 需要的话跟我说，我可以加一个 `MaterialPropertyBlock` 的运行时换图组件（只改第 1 号子网格）。

## 5. 碰撞体

脚本已经在 prefab 上放好 3 个碰撞体（都挂在根节点，原点在底座中心贴地）：

| 类型 | Center (x, y, z) | 尺寸 |
|---|---|---|
| BoxCollider（底座） | (0, 0.057, 0) | 0.29 × 0.114 × 0.29 |
| CapsuleCollider（立柱+托座） | (0, 0.732, 0) | radius 0.045，height 1.236，方向 Y |
| BoxCollider（牌面） | (0, 1.503, 0) | 0.90 × 0.305 × 0.05 |

用的是 3 个基本体，**没有用 MeshCollider** —— 对道具来说又快又能被物理查询正确剔除。
托座那个 0.19 m 宽的喇叭口没被胶囊覆盖，14 cm 的误差可以忽略；如果你要做精确射线检测（比如打枪留弹孔），告诉我，我可以导一版专用碰撞壳。

## 6. 性能

- **4 个材质 = 4 个 draw call**（SRP Batcher 下会合并成很少的批次）
- 标记了 `BatchingStatic / ContributeGI / ReflectionProbeStatic / OccludeeStatic`，可直接参与静态合批和烘焙
- 散射摆放几十上百块完全没压力；如果真要摆几百块，建议：
  - 场景里统一用同一张图 → 4 个材质能走 SRP Batcher
  - 或把 4 个材质精简成 1 个（牌面以外的部件都用同一张灰色贴图），draw call 降到 1

## 7. 常见问题

| 现象 | 原因 | 解法 |
|---|---|---|
| 模型进来只有 1.6 cm 高 | Scale Factor 不是 1 | Model 面板把 Scale Factor 改成 1 |
| 牌面文字发灰、蓝色偏暗 | sRGB 没开 | Texture 面板勾 sRGB |
| 牌面看着"变胖/变扁" | NPOT Scale 默认缩放 | 改成 `None` |
| 斜看牌面文字糊 | 没开 Aniso | Aniso Level 设 8 |
| 牌面朝向反了 | 场景约定不同 | 模型朝 +Z；若你的预制体前向是 -Z，绕 Y 转 180° |
| 材质全白 | 没跑脚本也没手动指定 | 按第 3 节顺序贴 4 个材质，顺序别错 |
| 烘焙后牌面全黑 | 没生成 Lightmap UV | Generate Lightmap UVs 打开后重新导入 |
