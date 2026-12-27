# Karaoke Battle Companion · K 歌助手

Windows x64 独立桌面工具，面向 [Karaoke Battle v2.2.2](https://github.com/Hikari-Tsai/karaoke-battle/releases/tag/v2.2.2)。非官方项目，和原程序分开安装。界面为简体中文。

## 日常使用

打开 **K歌助手.exe**，选歌后进入对应页面。

- **音频导出**会列出演唱日期、时长和调号。用纯伴奏搭配麦克风干声，按录制时的移调和延迟对齐，支持独立音量、立体声混响和 ±500 毫秒的人声微调。默认输出 320 kbps MP3，也可选 24 位 WAV 或 FLAC。输出按实际录音截取，开混响时保留短尾音。试听使用本机默认播放器。
- **同步歌词**会在歌曲目录、系统音乐目录、VipSongsDownload、CloudMusic 和下载目录中查找同名 LRC。选歌时匹配，支持手动选择。只检查目录本层。导入前请核对同名歌曲的版本。
- **本地 AI 识别**默认使用分离后的人声，也可改用原曲。调用现有的 Whisper large-v3，先转换成单声道 16 kHz，关闭跨段提示并移除固定风格提示，减少重复输出。未来版本的原生接口可能变化。识别结果是草稿，可能存在错字、漏句和错位，需要试听校对。
- **作为主歌词写入曲库**需要确认。新增字幕轨道并保留原轨道。旧文件备份在 %LOCALAPPDATA% 下的 KBCompanion/Backups。歌词写回后重新进入歌曲即可。仅导出 LRC 不会改动曲库。

只处理自己有权使用的音频和歌词。工具本身不会把音频发送给在线识别服务。云同步软件会按其设置传输同步文件夹里的内容。不要把工作目录、备份、模型或曲库提交到 GitHub。

## 安装布局

需要 Windows 10/11 x64、.NET Framework 4.8 和已准备好的原版运行文件、FFmpeg 与所需模型。先在官方程序中完成首次设置并退出。在可信的独立目录中准备下列文件，模型和用户数据请先备份。

| 相对路径 | 内容 |
| --- | --- |
| App/ | 官方 Windows 压缩包展开后的程序目录，包含 karaoke_battle.exe、karaoke_engine.dll 和 data |
| Shared/songs/ | 歌曲及 takes 演唱记录 |
| Shared/sidecars/ | 主程序下载的 ffmpeg.exe 等工具 |
| Shared/models/ | 主程序下载的模型，AI 需 whisper-large-v3 |
| Shared/cuda_pack/ | 可选 GPU 运行库，无 GPU 时保留空目录 |
| K歌助手.exe | 独立打开，和 App 文件夹同级 |
| 启动简中版.exe | 可选的同步版主程序启动器 |

启动器按安装路径区分本机设置，在 %LOCALAPPDATA% 下的 KBSync 建立指向上述四个共享目录的 NTFS 目录连接。程序主窗口打开后尝试创建桌面快捷方式。跨设备同步时只同步安装根目录，先等文件完整下载，再在每台电脑上运行一次启动器。避免两台电脑同时编辑同一首歌。仅在自己控制的可信目录中运行软件。

## 从源码构建

使用 Python 3.10+ 和 .NET SDK 8 或 9，目标运行时为 .NET Framework 4.8。在本仓库目录运行以下命令。可用 --csc 参数指定 Visual Studio 的 Roslyn csc.exe。

```powershell
python -B build.py
```

将 dist 里的 K歌助手.exe 放在 App 旁边即可。若已有可用的同步启动器，无需替换它。

**简中界面**仅适用于官方 2.2.2 Windows x64 的原始 data/app.so。请在隔离的副本中操作，下面用 D:/KaraokeDemo 作示例。工具校验输入和输出，仅创建新文件。若版本不匹配会拒绝写入。

```powershell
python -B localize.py "D:/KaraokeDemo/App/data/app.so" "D:/KaraokeDemo/app.zh-CN.so"
```

在副本内备份原文件，再将生成文件放在 App/data/app.so。确认程序及模型完整、来源可信后再构建同步启动器。

```powershell
python -B build.py --layout "D:/KaraokeDemo"
```

把 dist 中的两个程序放到该副本的安装根目录。启动器嵌入构建时的应用校验清单，切勿用未知或同步未完成的目录生成清单。通用启动器不迁移个人账号文件。

## 更新与恢复

- 更新助手时，退出助手后只替换根目录的 K歌助手.exe。
- 官方 Windows 更新包请另解压到测试目录。直接覆盖 App 会替换简中界面，并触发旧启动器的完整性检查。新版需要重新适配翻译、检查歌词与录音格式、模型和原生接口，再构建对应启动器。先用复制的曲库测试。
- 出错时恢复原来成套的 App 和对应的启动器。保留 Shared，勿让新版和旧版同时写入。这里没有提供自动更新或永久兼容承诺。
- 本次适配只验证了 2.2.2。升降调使用 FFmpeg 的采样率及速度补偿，混响为独立算法，结果与原版回放可能有差别。对战对手、其他回放、变速与跨段跳转不在本版导出范围内。

## 来源

简中资源适配自 Hikari Tsai 的 [Karaoke Battle](https://github.com/Hikari-Tsai/karaoke-battle)。原项目 MIT 许可见 LICENSE-KaraokeBattle.txt。仓库仅提供工具源码、说明和特定版本的界面补丁，不含原版程序、音乐、录音、歌词、FFmpeg、模型和账号资料。第三方依赖的许可与声明请参阅各自发行包及上游 THIRD_PARTY_NOTICES.md。
