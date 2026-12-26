# Dualis 官方插件库（Dualis-Plugins）

> 面向 **[Dualis](https://github.com/AnimisaLiu/Dualis)**（`.NET 10 / C# 14` 桌面 AI 陪伴与 QQ 群聊助手）的官方独立插件源码库。
>
> **许可声明**：沿用 Dualis 非商业署名许可，详见 [LICENSE](LICENSE)。

---

## 插件清单

| 目录 | 插件名称 | 适用版本 | 功能简介 |
| --- | --- | --- | --- |
| `group_control/` | **群管控制** | `Dualis >= 2.1.31` | 从小卖部拆分的独立宿主控制插件：提供 `/silence`（暂停当前群自动回复）、`/notice`（管理员私聊或桌面端安全群发公告）与 `/control`（指令说明），无需安装小卖部即可单独使用。 |
| `yuyu_shop/` | **鱼鱼小卖部** | `Dualis >= 2.1.30` | 纯玩法与鱼鱼币账本插件：签到、钱包、排行、投喂、盲盒、星海扭蛋、塔罗图鉴、便携商店、深海跑团、单飞、二十一点、骗子酒馆，以及小卖部账本管理指令（`/发币`、`/扣币`、`/重置签到`、`/商店状态`）。 |
| `lanxi/` | **蓝汐桌宠** | `Dualis >= 2.1.30` | 桌面透明陪伴宠、主动看屏与主对话桥接、动态立绘与语音联动。 |
| `singing/` | **RVC 翻唱（纯源码）** | `Dualis >= 2.1.30` | 翻唱与混音插件源码（C# + Python DSP/RVC 桥接与教程）。**本仓库不含 RVC 运行环境、音色模型权重或歌曲音频**，请按 `singing/必看-安装与下载地址.txt` 自行下载配置。 |

---

## 安装方法（普通用户）

1. 将你需要的插件文件夹（例如 `group_control`、`yuyu_shop`、`lanxi`、`singing`）复制到 `Dualis.exe` 同级的 `plugin\` 目录中：
   ```text
   Dualis\
   ├── Dualis.exe
   └── plugin\
       ├── group_control\
       ├── yuyu_shop\
       ├── lanxi\
       └── singing\
   ```
2. 启动 Dualis（或在 **「引擎插件 → 插件工作台」** 点击 **重载插件**），主程序内置的 Roslyn 编译器会自动完成编译加载，无需安装 Visual Studio 或 `.NET SDK`。
3. 首次启用 `group_control` 或 `yuyu_shop` 后，请在插件设置页按需填写 `adminQq`（管理员 QQ 号）与 `disabledGroups`（禁用群号）。

> ⚠️ **关于 `singing` 插件**：安装完源码目录后，请务必阅读 `singing\必看-安装与下载地址.txt` 与 `singing\说明.md`，自行准备 RVC 运行包与个人授权音色模型，放入本地 `plugin\singing\rvc\` 与 `plugin\singing\models\` 目录。

---

## 开发者工具

默认假设本仓库与主仓库并排放置在同一父目录下（例如 `D:\bot\Dualis` 与 `D:\bot\Dualis-Plugins`）：

- **`scripts\运行插件测试.bat`**：联合主程序源码运行 `group_control` 与 `yuyu_shop` 的全量离线回归测试（含 `/silence`、`/notice`、防通胀经济、深海跑团、二十一点与骗子酒馆）。
- **`scripts\同步源码到Dualis.ps1`**：将本仓库中的插件源码安全同步到 `..\Dualis\plugin\`，**绝不覆盖**你本机的 `config.json`、`data/`、`models/`、`rvc/`、`songs/`、`input/`、`work/` 与 `bin/`。
