## 说明

多个时间段重叠时，按 `timeline` 数组顺序依次串行叠加（前一个着色器的输出作为后一个着色器的 `screenTexture`）

`shader.json` 解析、时间轴或着色器编译出现任意错误时，会在日志输出具体报错并**不导入该谱面**

---

## `shader.json` 示例

### 内嵌 GLSL

```json
{
  "shaders": {
    "vignette": {
      "code": "void main() { vec4 col = texture(screenTexture, uv); float d = length(uv - 0.5); col.rgb *= 1.0 - smoothstep(0.3, 0.9, d) * u_value; fragColor = col; }"
    }
  },
  "timeline": [
    {
      "shader": "vignette",
      "keyframes": [
        [[0, 0, 1], 0.0, "outQuad"],   // 第0小节0/1处，程度0.0，以outQuad缓动到下一个节点
        [[4, 0, 1], 0.8, "linear"],    // 第4小节0/1处，程度0.8，以linear缓动到下一个节点
        [[16, 0, 1], 0.8, "inQuad"],   // 第16小节0/1处，保持0.8，以inQuad缓动到结尾
        [[20, 0, 1], 0.0]              // 第20小节0/1处，程度0.0，结尾节点无缓动
      ]
    }
  ]
}
```

### 分难度 + 外部文件 + GLSL/HLSL 混用 + 自定义贝塞尔缓动

```json
{
  "shaders": {
    "chromatic": {
      "lang": "glsl",                  // 可选，默认 "glsl"；支持 "glsl" 与 "hlsl"
      "file": "shaders/chroma.txt"     // 外部源码路径（相对谱面文件夹），后缀名不限
    },
    "flash": {
      "lang": "hlsl",
      "code": "float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target { float4 col = screenTexture.Sample(screenTexture_sampler, uv); return float4(col.rgb + u_value, col.a); }"
    }
  },
  "timeline": [
    {
      "shader": "chromatic",
      "difficulties": [2, 3],          // 仅作用于 Ultimate(2) 与 Forbidden(3)；省略则作用于该曲所有已存在难度
      "keyframes": [
        [[8, 0, 1], 0.0, [0.25, 0.1, 0.25, 1.0]],  // 自定义三次贝塞尔 [x1, y1, x2, y2]
        [[8, 1, 2], 1.0, "outExpo"],
        [[12, 0, 1], 0.0]
      ]
    },
    {
      "shader": "flash",
      "difficulties": 3,               // 单难度可直接写整数 0..3
      "keyframes": [
        [[16, 0, 4], 0.6, "outCubic"],
        [[16, 2, 4], 0.0]
      ]
    }
  ]
}
```

---

## 字段说明

### `shaders`

键为着色器名称，值为定义对象：

| 字段 | 必填 | 说明 |
|---|---|---|
| `lang` | 否 | `"glsl"`（默认）或 `"hlsl"`，其他值报错拒导 |
| `code` | 二选一 | 内嵌着色器源码（单字符串） |
| `file` | 二选一 | 谱面文件夹内的相对文件路径，后缀名不限，禁止跳出谱面文件夹 |

### `timeline`

数组，元素按先后顺序叠加：

| 字段 | 必填 | 说明 |
|---|---|---|
| `shader` | 是 | 引用 `shaders` 中定义的名称 |
| `difficulties` | 否 | `0..3` 整数或非空不重复整数数组（`0` Minimal、`1` Evolved、`2` Ultimate、`3` Forbidden）；省略表示全部已存在难度；若指向该曲为 `null` 的难度则报错拒导 |
| `keyframes` | 是 | 关键帧数组，至少 2 个节点；起始与中间节点为 `[[bar, num, den], value, ease]`，末尾节点为 `[[bar, num, den], value]`；节点时间必须严格递增 |

时间格式 `[bar, num, den]`：
- `bar`：0 基小节号（`[0, 0, 1]` 对应谱面 0 秒，按谱面 BPM 与拍号事件换算）
- `num` / `den`：当前小节内的分拍位置（`0 <= num <= den`，`den > 0`）

---

## 缓动曲线（`ease`）

内置名称（不区分大小写）：
- `linear`、`step`
- `inQuad`、`outQuad`、`inOutQuad`
- `inCubic`、`outCubic`、`inOutCubic`
- `inQuart`、`outQuart`、`inOutQuart`
- `inSine`、`outSine`、`inOutSine`
- `inExpo`、`outExpo`、`inOutExpo`
- `inCirc`、`outCirc`、`inOutCirc`

自定义三次贝塞尔：
- 4 元数字数组 `[x1, y1, x2, y2]`，其中 `x1, x2 ∈ [0, 1]`

---

## 着色器内置变量与写法

mod 会自动前置统一声明头，谱师无需手写 `#version`、`layout` 或 `cbuffer` 绑定。

UV 坐标系原点在**屏幕左下角 `(0, 0)`**，右上角为 `(1, 1)`，采样为线性滤波（Bilinear Clamp）。

### 通用内置变量

| 名称 | 类型（GLSL / HLSL） | 说明 |
|---|---|---|
| `u_resolution` | `vec2` / `float2` | 当前渲染目标分辨率（像素宽高） |
| `u_time` | `float` | 当前谱面时钟（秒，与音符/小节线对齐） |
| `u_value` | `float` | 当前关键帧插值后的程度值 |
| `u_progress` | `float` | 当前时间段归一化进度 `[0, 1]` |
| `u_duration` | `float` | 当前时间段总时长（秒） |
| `u_local_time` | `float` | 距离当前时间段起点的经过时间（秒） |

### GLSL（默认）

- 输入：`uv`（`vec2`），支持 `gl_FragCoord`、`dFdx`/`dFdy`、`textureSize(screenTexture, 0)`
- 纹理：`texture(screenTexture, uv)`
- 输出：写入 `fragColor`（`vec4`）
- 入口：`void main()`

```glsl
void main() {
    vec4 col = texture(screenTexture, uv);
    float gray = dot(col.rgb, vec3(0.299, 0.587, 0.114));
    fragColor = vec4(mix(col.rgb, vec3(gray), u_value), col.a);
}
```

### HLSL（`"lang": "hlsl"`）

- 纹理与采样器：`screenTexture.Sample(screenTexture_sampler, uv)`
- 入口：`float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target`

```hlsl
float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float4 col = screenTexture.Sample(screenTexture_sampler, uv);
    return float4(lerp(col.rgb, 1.0 - col.rgb, u_value), col.a);
}
```

---

## 文件夹示例

```
Charts
      `-- chart
          |-- chart.spc
          |-- if
          |-- jkt.png
          |-- music.mp3
          |-- shader.json
          `-- shaders
              `-- chroma.txt
```
