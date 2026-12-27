# K 歌助手 · Karaoke Battle Companion

给 [Karaoke Battle 2.2.2](https://github.com/Hikari-Tsai/karaoke-battle/releases/tag/v2.2.2) 配套的 Windows 工具。把**你的录音和伴奏合成一首歌**，也能给曲库补同步歌词。

Windows 10 / 11 x64 · 助手 1.1.1 · 非官方简中补丁

> 整合包用户直接看下方步骤。GitHub 的 **Download ZIP** 只有源码和补丁，需自行准备原版程序、工具和模型，构建方法见文末。

## 录歌并导出 MP3

1. 打开 **启动简中版.exe** → 添加歌曲 → 从本地文件添加，等伴奏分离完成。
2. 点 **开始录制**，唱完等评分保存。只点「预览」不会生成录音。
3. 打开 **K歌助手.exe** → 音频导出，左侧选歌，点日期选中那次录音。
4. 点 **导出 MP3**，保存后点「试听上次导出」。也可选 WAV 或 FLAC。

![音频导出：左边选歌，上方切换录音，右下角导出](docs/mix.png)

伴奏太响就下调「纯伴奏」。人声抢拍时把「人声对齐」调成正值，拖拍调成负值。双击旋钮复位。

## 原版常见问题

| 遇到的问题 | 处理办法 |
| --- | --- |
| 部分 MP3 导出视频失败 | 2.2.2 中复现过单帧封面被当作视频背景，导致[导出流程](https://github.com/Hikari-Tsai/karaoke-battle/blob/v2.2.2/app/lib/ui/results/video_export.dart)没有输出画面。只要音频时可用助手直接混音。助手不修复视频导出。 |
| 播放器有歌词，唱歌时没有 | 内嵌文字不一定带时间。主程序可直接导入 LRC、SRT 或 VTT，也可用助手匹配 LRC。 |
| AI 提示没听出歌词 | 在助手里选演唱语言，勾选「用原曲识别」重试。仍为空时改用 LRC。 |
| 助手找不到录音 | 先刷新曲库。整合包请从启动器进主程序，直接运行 App 内的程序可能打开另一份曲库。 |

## 补同步歌词

选歌 → **同步歌词** → 选择 LRC 或本地 AI 识别 → 校对 → **设为主歌词并写入**。回主程序重新打开歌曲生效。原字幕会保留，只想保存草稿就点「另存为 LRC」。

<details>
<summary>查看歌词界面</summary>

![同步歌词界面](docs/lyrics.png)

</details>

<details>
<summary>从源码构建与更新</summary>

需要 .NET Framework 4.8、.NET SDK 8 或 9、Python 3.10+。原版完成首次设置后退出，备份曲库，按下表在独立目录准备文件。

| 位置 | 内容 |
| --- | --- |
| `App/` | 原版程序，含 karaoke_battle.exe、karaoke_engine.dll 和 data |
| `Shared/songs/` | 曲库和演唱记录 |
| `Shared/sidecars/` | FFmpeg 等工具 |
| `Shared/models/` | 模型，AI 识别需 whisper-large-v3 |
| `Shared/cuda_pack/` | 可选显卡运行库，无需加速时留空 |

只构建助手时运行 `python -B build.py`，把 dist 里的 K歌助手.exe 放在 App 同级。

简中补丁仅适配 2.2.2 Windows x64。以 D:/KaraokeDemo 为例，在仓库目录运行

```powershell
python -B localize.py "D:/KaraokeDemo/App/data/app.so" "D:/KaraokeDemo/app.zh-CN.so"
```

备份原文件，把生成的文件放到副本的 App/data/app.so，再运行 `python -B build.py --layout "D:/KaraokeDemo"`。将 dist 中两个程序放在 App 同级。启动器用 NTFS 目录连接共享曲库并校验文件。

更新助手只需退出后替换 K歌助手.exe。覆盖 App 会丢失简中补丁并触发启动器校验失败。新版请放在独立目录测试。

</details>

原作 [Hikari Tsai · Karaoke Battle](https://github.com/Hikari-Tsai/karaoke-battle) · [原项目 MIT 许可](LICENSE-KaraokeBattle.txt)
