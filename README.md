# Level1-Crossdock｜后室：夜班回声

私有开发备份。包含现有两层、Unity 工程、游戏实际使用的外置模型和素材说明。第三方素材不因本仓库而变更许可，请勿公开转发。

## 下载即玩（Windows 64 位）

[单人 + 双人测试版 ZIP](https://github.com/yxu9949-design/Level1-Crossdock/releases/download/v0.2.0-lan.1/Crossdock-lan-Win64.zip) ｜ [原单人版 ZIP](https://github.com/yxu9949-design/Level1-Crossdock/releases/download/v0.1.0-single/Crossdock-single-Win64.zip)

请使用有仓库权限的 GitHub 账号下载。选 Releases 中的 Win64.zip，不要下载 Source code 或 Code → Download ZIP。
完整解压到新目录，运行 **Windows-HDRP/Level0.exe**。不用安装 Unity，也不用单独下载模型。不要把 exe 单独拖出来。

### 和朋友联机

同一局域网或同一虚拟局域网下，双方使用同一测试版。房主选择多人模式、切换到对应的网卡地址，创建房间，把邀请地址私发给队友。队友粘贴并加入。
双方在 Level 0 各自探索，进入 Level 1 后会合。联机只适合可信好友，暂不支持重连或联机存档。[操作与限制](Windows-HDRP/联机说明.txt)。

### 工程说明

- 实体模型目录须与 Windows-HDRP 并列。程序通过相对路径读取猎犬、窃皮者与笑魇。
- 使用 Unity 6000.3.30f1 打开 Work/HDRP/Project。使用原项目的 HdrpStudy.Build、-keepLevel0Finishes、-reuseHallBake 参数构建。别把 Library、Checks、日志、用户设置及个人存档提交上来。
- 素材来源和操作见 Windows-HDRP/试玩说明与素材来源.txt。
