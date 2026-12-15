# Level1-Crossdock｜后室：夜班回声

Unity HDRP 原工程与发行入口。第三方素材仍受原许可约束，来源和署名见游戏内附说明。

## 双人求生测试 · v0.2.4-coop.2

[下载双人测试版 ZIP](https://github.com/yxu9949-design/Level1-Crossdock/releases/download/v0.2.4-coop.2/Crossdock-v0.2.4-coop.2-Win64.zip) · [给队友的联机指南](COOP-TEST.md) · [预发布页与校验文件](https://github.com/yxu9949-design/Level1-Crossdock/releases/tag/v0.2.4-coop.2)

本版优化 Level 1 的队友和怪物同步，增加 F1 帧时间和网络统计。短暂断网时，保持两边游戏运行，最多保留 5 分钟，按 R 可立即重试。主动离开或关闭游戏不能续接。

两人都用这一版，分别完整解压到新文件夹，启动 **Windows-HDRP/Level0.exe**。先在同一局域网或 Radmin VPN 会合，再选 **多人模式**。Level 0 彼此隔离，进入 Level 1 后共享物资和标记。此包独立于正式版，**不要用下方正式版更新器安装测试版**。

## Windows 64 位 · 正式版

- **已经安装旧版**：先退出游戏。已有 **更新游戏.exe** 就直接双击并按回车确认。如果没有，[只下载小更新器](https://github.com/yxu9949-design/Level1-Crossdock/releases/latest/download/Crossdock-Updater.zip)，把其中的 **更新游戏.exe** 放到与 Windows-HDRP、实体模型 两个文件夹同级的位置，再运行。
- **第一次玩**：[下载 Windows 完整游戏 ZIP](https://github.com/yxu9949-design/Level1-Crossdock/releases/latest/download/Crossdock-Win64.zip)。完整解压，打开 **Windows-HDRP/Level0.exe**。已包含更新器，无需安装 Unity。不要下载 Source code 或仓库的 Download ZIP。
- **以后更新**：双击根目录的 **更新游戏.exe**。它会获取签名清单 update.dat，按需下载缺少的分块。不需要手动打开 .dat，单人游戏仍可离线玩。

[更新与回滚说明](Work/Updater/使用说明.txt) · [维护者发布步骤](Work/Updater/发布说明.md) · [保留旧单人版](https://github.com/yxu9949-design/Level1-Crossdock/releases/download/v0.1.0-single/Crossdock-single-Win64.zip)

### 和朋友联机

同一局域网或同一虚拟局域网下，双方使用同一测试版。房主选择多人模式、切换到对应的网卡地址，创建房间，把邀请地址私发给队友。队友粘贴并加入。
双方在 Level 0 各自探索，进入 Level 1 后会合。联机只适合可信好友，暂不支持重连或联机存档。[操作与限制](Windows-HDRP/联机说明.txt)。

### 工程说明

- 实体模型目录须与 Windows-HDRP 并列。程序通过相对路径读取猎犬、窃皮者与笑魇。
- 使用 Unity 6000.3.30f1 打开 Work/HDRP/Project。使用原项目的 HdrpStudy.Build、-keepLevel0Finishes、-reuseHallBake 参数构建。别把 Library、Checks、日志、用户设置及个人存档提交上来。
- 素材来源和操作见 Windows-HDRP/试玩说明与素材来源.txt。
