# 酒鬼女神的酒诡 · 存档修改器

[下载 Windows 版](https://github.com/pengzhirui851-cmd/PukeySaveEditor/releases/latest/download/PukeySaveEditor-v1.0.0-win-x64.zip)　·　[全部版本](https://github.com/pengzhirui851-cmd/PukeySaveEditor/releases)　·　[使用说明](使用说明.md)

用于 [Steam 版《酒鬼女神的酒诡》](https://store.steampowered.com/app/4150720/?l=schinese) 的非官方中文存档修改器。可分别调整金币、酒量上限、玩家等级和累计经验，写入前会显示变更清单并自动备份。

**想在对局中修改？** [实时版 v1.1.0-beta.1](https://github.com/pengzhirui851-cmd/PukeySaveEditor/releases/tag/v1.1.0-beta.1) 是独立程序，支持当前醉酒度和金币锁定。仅适配 Steam 构建 27263398。[实时版使用说明与测试范围](Live/README.md)

![中文界面预览，使用模拟存档](docs/preview.png)

## 开始使用

1. 退出游戏，等 Steam 云同步完成。
2. 下载发行版 ZIP，解压后双击 `PukeySaveEditor.exe`。程序自动查找当前 Windows 用户的存档。
3. 核对当前值，输入新值，点击「保存修改」并确认。若要回退，打开「备份与还原」选择此前的存档。

程序只在本机编辑 `GameData.sav`。写入前会检查游戏是否运行、磁盘内容是否已变更，并验证备份。还原会恢复整份进度。备份保存在 `%LOCALAPPDATA%\PukeySaveEditor\Backups`。

## 兼容性与限制

- 适用于 64 位 Windows 10 / 11，建议使用 .NET Framework 4.8。发行程序未签名。
- 已核对 Steam 构建号 `27263398` 的 UE 5.8 存档，支持 `SaveDataVersion = 19`。如果存档结构不符，程序会停止写入。
- 修改的是玩家等级，剧情关卡保持不变。「按等级估算」只提供经验参考值。「同步永久酒量加成」默认为关闭，开启后可能额外修改永久加成。
- 已用存档副本测试写入和还原，尚未在游戏内验证各项效果。游戏可能在载入或升级时重新计算属性。

## 本地构建

在 Windows 上使用 PowerShell，从仓库根目录执行以下命令。构建使用 .NET Framework 自带的 C# 编译器，无需下载第三方依赖。

```powershell
.\Build.ps1 -Test
```

编译结果为根目录下的 `PukeySaveEditor.exe`。测试会生成模拟存档，覆盖读写、备份校验、还原、并发更新保护、输入校验和界面操作。测试不依赖游戏安装或玩家的存档。

## English

An unofficial Windows save editor for **PUKEY GODDESS SHOT TRICK** with a Simplified Chinese interface. Edit coins, maximum intoxication, player level and total XP. Exit the game and wait for Steam Cloud to finish syncing before saving. Every edit creates a local backup. Only save format v19 is supported. XP suggestions are estimates.
