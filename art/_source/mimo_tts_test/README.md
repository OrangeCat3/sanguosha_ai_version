# MiMo TTS 试音样本（最终选用：冰糖）

## 当前主预览：冰糖 5 条

打开 [preview.html](preview.html)。页面是**自包含**的（音频 Base64 内嵌，不依赖旁边的文件），
只展示最终选用的冰糖版本；顶部有「连播（冰糖）」。用 Chrome headless 验证过
`已加载 11/11 条音频，时长正常。`

| 样本 | 文本 | 原始 | 裁边后 | 中间长停顿 |
| --- | --- | ---: | ---: | ---: |
| sha_bingtang | （短促 凌厉）杀！ | 0.96s | 0.48s | 无 |
| shan_bingtang | （急促）闪！ | 0.80s | 0.42s | 无 |
| jiu_bingtang | （豪爽 俏皮）酒！ | 1.12s | 0.65s | 无 |
| wuxie_bingtang | （坚定 短促）无懈可击！ | 1.28s | 0.73s | 无 |
| tao_bingtang | 桃！ | 0.96s | 0.52s | 无 |

全部使用 `mimo-v2.5-tts` 预置音色 **冰糖**；`preview_all.wav` 是裁剪版连播（间隔 0.35s）。
原始与裁边 WAV 都保留（24 kHz / 单声道 / 16-bit）。

## 历史对比样本

目录里仍保留之前试过的 VoiceDesign 5 条、其他预置音色（白桦/苏打/茉莉）等，
`manifest.json` / `trim_manifest.json` 共 16 条；主预览页不再显示它们。
早期 VoiceDesign 与预置音色的时长观察仍可看 git 历史。

## 复现与说明

- 0:00 的问题：旧预览页用相对音频路径，文件预览器加载不到；WAV 本身时长一直正常
  （ffprobe 可读取）。现在已改为 Base64 内嵌页面。
- 生成脚本：[`tools/mimo_tts_probe.py`](../../../tools/mimo_tts_probe.py)（预置音色；
  只从环境变量 `XIAOMI_API_KEY` / `MIMO_API_KEY` 读 Key）。
- 冰糖 5 条的原始风格提示词和带括号标签的文本见 `manifest.json`。
