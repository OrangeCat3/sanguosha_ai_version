# ViVi API 配置说明

脱敏配置见 [`config/vivi-api.yml`](../config/vivi-api.yml)。ViVi 在本项目中通过
**Google Generative AI 协议** 接入，API 根地址为：

```text
https://api.viviai.cc/v1beta
```

## 当前 DSH 中的实际配置

DSH 桌面 profile 的配置位于：

```text
C:\Users\hao\.dsh\profiles\desktop\cordis.patch.yml
```

其中已包含：

- **文本模型 provider**：`vivi-gemini` / 显示名 `ViVi Gemini 4`，协议 `google-generative-ai`，
  地址 `https://api.viviai.cc/v1beta`，密钥环境变量 `GEMINI_API_KEY`。
- **可选文本模型**：
  - `gemini-4-carbon`（Gemini 4 Carbon）
  - `gemini-4-neon`（Gemini 4 Neon）
  - `gemini-4-hydrogen`（Gemini 4 Hydrogen）
  - 三者上下文窗口均 1,048,576，最大输出 65,536；输入支持文本和图片；
    `gemini-4-carbon` 支持 low/medium/high 推理强度，`neon`/`hydrogen` 另支持 xhigh。
- **图片生成**：`image-gen` 使用 `provider: google`、`googleEndpoint: https://api.viviai.cc/v1beta`、
  `googleNative: true`、`googleModel: gemini-3-pro-image-preview`，超时 240000ms，默认保存到
  `art/_source/concept`。

DSH profile 中 ViVi provider 的等价片段：

```yaml
- insert:
    - id: llm-pi-ai-vivi-gemini4
      name: '@deepseek-ai/dsh-llm-pi-ai/provider'
      config:
        provider: vivi-gemini
        displayName: ViVi Gemini 4
        apiKeyEnv: GEMINI_API_KEY
        api: google-generative-ai
        baseURL: https://api.viviai.cc/v1beta
        models:
          - id: gemini-4-carbon
            name: Gemini 4 Carbon
            contextWindow: 1048576
            maxTokens: 65536
            input: [text, image]
            reasoningEfforts: { low: low, medium: medium, high: high }
          - id: gemini-4-neon
            name: Gemini 4 Neon
            contextWindow: 1048576
            maxTokens: 65536
            input: [text, image]
            reasoningEfforts: { low: low, medium: medium, high: high, xhigh: xhigh }
          - id: gemini-4-hydrogen
            name: Gemini 4 Hydrogen
            contextWindow: 1048576
            maxTokens: 65536
            input: [text, image]
            reasoningEfforts: { low: low, medium: medium, high: high, xhigh: xhigh }
```

图片生成配置：

```yaml
- id: image-gen
  name: dsh-image-gen
  config:
    provider: google
    googleEndpoint: https://api.viviai.cc/v1beta
    googleNative: true
    googleModel: gemini-3-pro-image-preview
    cloudTimeoutMs: 240000
    saveToWorkspace: true
    workspaceFolder: art/_source/concept
```

> 注意：DSH 当前默认主模型仍是 `deepseek-flash`；`vivi-gemini` 在可选的子代理模型列表中。

## 密钥与安全

- 真实 API Key 已保存在 `C:\Users\hao\.dsh\.credentials.yaml` 的 `GEMINI_API_KEY` 项中。
- DSH 启动时负责把 `GEMINI_API_KEY` 注入 provider；本仓库配置文件只写环境变量名，**不写任何真实 Key**。
- 若在 DSH 之外单独调用，请在当前终端设置 `$env:GEMINI_API_KEY`，不要把密钥提交到 Git。

PowerShell 调用文本模型示例（Key 从安全位置读取后放入环境变量）：

```powershell
$headers = @{
    "x-goog-api-key" = $env:GEMINI_API_KEY
    "Content-Type"   = "application/json"
}
$body = @{
    contents = @(
        @{ parts = @(@{ text = "请用一句话介绍三国杀。" }) }
    )
} | ConvertTo-Json -Depth 8

Invoke-RestMethod -Method Post `
    -Uri "https://api.viviai.cc/v1beta/models/gemini-4-carbon:generateContent" `
    -Headers $headers -Body $body -ContentType "application/json; charset=utf-8"
```
