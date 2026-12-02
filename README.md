<div align="center">

# L4D2 Mod Manager

《Left 4 Dead 2》的 Windows 模组管理器

管理本地 MOD 与创意工坊 VPK，SourceMod 插件，编辑 cfg 与浏览创意工坊

![version](https://img.shields.io/badge/version-v1.2.3-c0392b)
![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-2f80ed)
![.NET](https://img.shields.io/badge/.NET-8.0-512bd4)
![license](https://img.shields.io/badge/license-MIT-2ea44f)

[功能](#功能) · [截图](#截图) · [下载](#下载与运行) · [快速上手](#快速上手) · [数据位置](#数据持久化) · [从源码构建](#从源码构建) · [更新日志](CHANGELOG.md) · [常见问题](#常见问题)

</div>

---

## 说明

- **运行环境**：需要 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（x64）。程序只有一个 exe、不需要安装；如果双击提示缺少 .NET 框架，装上运行时再打开即可。
- **图标来源**：程序图标取自游戏《开放空间》（OF）角色「兔」的表情包，版权归原版权方与原作者所有，此处仅作个人、非商业用途；本项目与游戏官方无关，如有侵权请联系删除。

## 简介

管理 Left 4 Dead 2 游戏文件夹 `left4dead2\addons` 和 `addons\workshop` 的 vpk文件。

直读 VPK  `addoninfo.txt`，提取标题、分类、角色、大小、预览图。
创意工坊 mod 一键下载，只读本地。

- 单文件
- 操作留档，可找回
- mod可复原

## 功能

### Mods：多位置管理

- 同时管理 `addons\*.vpk` 与 `addons\workshop\*.vpk`
- 自动分类：地图、武器、近战、皮肤、特感、音效、特效、界面、材质、脚本
- 关键字搜索、分类筛选、导出 CSV
- **右键菜单**：行上右键即可启用/禁用、复制到 addons 或改回工坊读取、在创意工坊打开、打开文件夹、复制 ID、重命名、删除；菜单项按当前 mod 的状态与来源切换
- 失效条目检测：`addonlist.txt` 里有记录但文件已不在的，一键清掉
- 脚本入口冲突提示：多个 vscript 插件都带 `director_base_addon.nut` 时给出警告
- **删除 mod**：选中后一键删除，vpk 和同名预览图移到 `backup\mod_removed_…`，同时清掉 `addonlist.txt` 里的记录
- **拖入即装**：把 vpk（或带 vpk 的文件夹）拖到窗口任意位置，自动校验 VPK 文件头并复制进 `addons`；同名同大小视为已有，同名不同大小自动改名成「名字 (2).vpk」，不会覆盖原文件

### 仅本地读取

游戏启动时不用再等工坊内容校验和下载：

- 一键把 `addons\workshop` 里的全部工坊 VPK 在 `addonlist.txt` 中设为禁用，游戏只挂载 `addons` 根目录
- 不移动、不删除文件，也不需要去 Steam 取消订阅
- 会记住开启前的启用集合，关闭时原样恢复
- 重启后仍然生效；游戏若把某条改回启用，下次扫描会自动纠正
- 开启期间手动勾选工坊 mod 会被拦下并提示

### 来源：本机已有的东西

- **外部插件**：扫描 SourceMod 的 `plugins` 与 `plugins/disabled`，勾选即启停；显示 SourceMod / MetaMod 是否装好
- **按包分组**：导入过的插件以包名为主、插件明细为副折叠展示；组头「移除」整包回滚，每行的 ✕ 只移一个插件
- **导入插件包**：支持 7z / zip，也可以直接选解压好的文件夹
- **启动项**：读取 Steam `localconfig.vdf`，一键给 L4D2 加/去 `-insecure`

### 创意工坊：浏览与下载

- 仿创意工坊的浏览界面：缩略图列表 + 大图详情 + 简介，显示订阅数、大小、物品 ID
- 关键词搜索、热门/最新/好评/订阅最多排序、翻页
- 一键下载到 `left4dead2\addons`

### 我的订阅：读已订阅MOD

- **全部下载**：把还没落地的订阅逐个下载到 addons，已存在的自动跳过，进度在状态栏，可随时「停止」
- **全部下载 + 仅本地读取**：下完顺手把所有工坊项在 addonlist 里静默，之后游戏只挂载 addons 根目录
- 工坊浏览页里已订阅的条目会带一个「已订阅」标记，方便不重复下载

### 恢复：误删的东西

- 删除的 mod 先收在这里，按本地 addons / 创意工坊分组
- 恢复会搬回 addons，同名自动改名成「(恢复 2)」；永久删除要确认两次，也可以一键清空

### 配置与设置

- 内置 cfg 编辑器：列出 `left4dead2\cfg` 下的配置文件，保留原编码（UTF-8 / GBK / BOM），保存前备份
- 设置页集中放外观、addonlist 备份、工坊标题补齐、数据目录（可更换）与重置
- 日间 / 夜间主题，设置自动保存
- 自定义背景：可调模糊度与淡化程度

## 截图

| Mods | 来源 |
| --- | --- |
| ![Mods](assets/screenshots/mods.png) | ![来源](assets/screenshots/source.png) |

| 创意工坊 | 配置 |
| --- | --- |
| ![创意工坊](assets/screenshots/workshop.png) | ![配置](assets/screenshots/cfg.png) |

**恢复页 · 误删的东西**：按本地 addons / 创意工坊分组，可直接恢复或永久删除。

![恢复](assets/screenshots/recovery.png)

**关于页 · 自定义背景**：换成角色皮肤壁纸也照样能读，滑块会同步压暗内容区。

![关于](assets/screenshots/about.png)

## 下载与运行

1. 到 [Releases](https://github.com/SakuraAzusa/L4D2-Mod-Manager/releases) 下载 `L4D2-Mod-Manager.exe`
2. 需要 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

> 单文件程序首次启动会自解压到临时目录，个别杀软可能误报，加信任即可。

## 快速上手

1. **首次启动**会提示配置与缓存的位置，并自动查找游戏目录；找不到时手动选包含 `left4dead2` 文件夹的那一层
2. 在 **Mods** 页勾选想启用的 mod，状态立即写入 `addonlist.txt`
3. 想让游戏启动更快：打开顶部的 **仅本地读取**
4. 想找新 mod：去 **创意工坊** 页搜索、预览、下载；已经订阅过的可以切到「我的订阅」看清单或一键全部下载
5. 手上是 vpk 文件：直接拖进窗口，会自动放进 `addons` 并刷新列表
6. 装了 SourceMod 整合包：到 **来源** 页导入，插件在列表里勾选启停

## 数据持久化

默认放在游戏目录下：

```
<游戏目录>\
└─ L4D2 Mod Manager\
   ├─ settings.json      界面、开关、窗口尺寸等设置
   ├─ cache\             预览图缓存
   ├─ backup\            插件导入、启动项修改、删除 mod 前的备份
   └─ steamcmd\          需要用到 SteamCMD 时才下载
```

- 游戏目录不可写时，自动写入 `%APPDATA%\L4D2ModManager`；也可以在设置页把数据目录改到别处（设置、缓存、恢复备份一起复制，重启生效）
- `addonlist.txt` 的备份仍放在 `left4dead2\addons\addonlist.backup-*.txt`，cfg 备份放在原文件旁边

## 从源码构建

需要 .NET 8 SDK（Windows）：

```powershell
cd src
dotnet publish -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

产物在 `src\dist\L4D2ModManager.exe`。

## 目录结构

```
├─ L4D2 Mod Manager.exe     编译好的单文件程序
├─ CHANGELOG.md             版本更新记录（同时内嵌在「关于」页）
├─ LICENSE                  MIT
├─ assets\
│  ├─ app.ico               程序图标
│  └─ screenshots\          README 截图
└─ src\
   ├─ Assets\               程序界面用的图标资源
   ├─ MainWindow.xaml(.cs)  主窗口：Mods / 配置 / 关于
   ├─ Views\
   │  ├─ SourcePage          来源：外部插件、本地 mod 列表、启动项
   │  ├─ WorkshopPage        创意工坊独立页
   │  ├─ WorkshopBrowser     工坊列表 / 详情 / 下载
   │  ├─ SubscribedPage      我的订阅：读本机 Steam 订阅清单
   │  ├─ RecoveryPage        恢复：误删 mod 的恢复 / 永久删除
   │  ├─ ResetDialog         重置设置或连数据一起清
   │  ├─ RenameDialog        本地 mod 改名
   │  ├─ PackPickerDialog    整合包多选安装
   │  ├─ FirstRunDialog      首次启动提示
   │  └─ PasswordDialog      加密插件包密码输入
   ├─ Themes\                Dark.xaml / Light.xaml
   └─ Core\
      ├─ ModScanner          VPK 扫描、分类、角色识别、预览图
      ├─ ModItem             数据模型
      ├─ AddonListFile       addonlist.txt 读写与备份
      ├─ PluginService       SourceMod 插件扫描、启停、整合包导入
      ├─ WorkshopService     工坊列表 / 详情 / 直链下载 / SteamCMD
      ├─ WorkshopAcf         读取 appworkshop_550.acf（订阅表）
      ├─ SteamLocal          读本机 Steam 账号与订阅清单
      ├─ ModImportService    拖入的 VPK 校验与复制（不覆盖同名）
      ├─ ModRenameService    本地 vpk 改名（同步预览图与 addonlist）
      ├─ RecoveryService     恢复页：扫描 / 恢复 / 永久删除 backup\mod_removed_*
      ├─ ModColumns          Mods / 来源两页共用的列宽
      ├─ WorkshopTitleCache  工坊标题缓存（只在点按钮时联网）
      ├─ Vdf                 KeyValues 解析（loginusers / subscriptions）
      ├─ SteamLaunchOptions  Steam 启动项读写
      ├─ CfgService          cfg 读取 / 备份 / 按编码保存
      ├─ GameLocator         游戏目录定位
      ├─ AppSettings         设置持久化
      └─ AppPaths            数据目录（游戏目录 / %APPDATA%）
```

## 常见问题

**Q：读已订阅的 mod 要登录 Steam 吗？**
不用。清单是 Steam 客户端自己维护的本地文件，只要这台机器上的 Steam 登录过账号就有，本程序只读它。

**Q：能在这里订阅 / 退订吗？**
不能，也不打算做。订阅状态由 Steam 客户端和服务端维护，容易违反 Steam 的条款。要订阅或退订，去 Steam 客户端或工坊页面点一下就行。

**Q：为什么工坊 mod 勾不上？**
顶部「仅本地读取」开着。它会把工坊条目统一设为禁用，先关掉开关再勾。

**Q：开「仅本地读取」要先去 Steam 取消订阅吗？**
不用。它只改 `addonlist.txt`，不动文件；只要 `addons\workshop` 里的 vpk 还在，Steam 就不会重新下载。只有你要移走或删除这些文件时，才需要退订。

**Q：会改坏游戏或 mod 吗？**
不会改 vpk。写 `addonlist.txt`、导入插件、改启动项前都会备份，备份位置在 `L4D2 Mod Manager\backup\` 或原文件旁。

**Q：`-insecure` 是什么？有什么风险？**
关闭 VAC 安全校验，第三方 SourceMod 插件通常需要它。只建议单机或自建服使用，不要带着它进官方服。

**Q：工坊下载失败？**
部分物品没有公开直链，需要 SteamCMD 兜底；先点「准备 SteamCMD」，再重试下载。网络不通时也可能失败。

**Q：为什么导入地图包提示「没有找到插件包」？**
导入只认插件内容（`addons\sourcemod`、`addons\metamod`、`addons\l4dtoolz` 或 `.smx` 文件）。只有 vpk 的地图、材质、角色包请走 **Mods** 或 **创意工坊**，不要用插件包导入。

**Q：支持正版以外的版本吗？**
只按标准 Steam 目录结构（`steamapps\common\Left 4 Dead 2`）工作，其他版本未测试。

## 免责声明

- 与 Valve、Steam 无关，使用第三方插件与 `-insecure` 的风险由使用者自行承担
- 工坊内容版权归原作者所有，本工具只做本地管理与下载
- 工坊浏览用的是 Steam 社区公开页面与 Web API，请求过多可能被限流
- 「我的订阅」只读本机 Steam 的订阅清单文件，不登录、不写 Steam 数据、不收集任何账号信息

## License

[MIT](LICENSE) © 2026 SakuraAzusa
