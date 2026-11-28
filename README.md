<div align="center">

<img src="screenshots/icon.png" width="88" alt="L4D2 Mod Manager" />

# L4D2 Mod Manager

《Left 4 Dead 2》的 Windows 模组管理器

扫描本地 addons 与创意工坊 VPK，看预览、分类、勾选启停；顺手管 SourceMod 插件、浏览下载工坊内容、编辑 cfg。

![version](https://img.shields.io/badge/version-v1.0.18-c0392b)
![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-2f80ed)
![.NET](https://img.shields.io/badge/.NET-8.0-512bd4)
![license](https://img.shields.io/badge/license-MIT-2ea44f)

[功能](#功能) · [截图](#截图) · [下载](#下载与运行) · [快速上手](#快速上手) · [数据位置](#数据存在哪) · [从源码构建](#从源码构建) · [更新日志](CHANGELOG.md) · [常见问题](#常见问题)

</div>

---

## 说明

- **运行环境**：需要 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（x64）。程序只有一个 exe、不需要安装；如果双击提示缺少 .NET 框架，装上运行时再打开即可。
- **图标来源**：程序图标取自游戏《开放空间》（OF）角色「兔」的表情包，版权归原版权方与原作者所有，此处仅作个人、非商业用途；本项目与游戏官方无关，如有侵权请联系删除。

## 简介

L4D2 的 mod 一多，`left4dead2\addons` 和 `addons\workshop` 就会变成几百个文件名全是数字的 vpk：不知道哪个是地图、哪个是角色皮肤，想关掉一个还得进游戏翻半天。

这个管理器直接读 VPK 里的 `addoninfo.txt`，把标题、分类、角色、大小、预览图整理出来，勾选就写进 `addonlist.txt`，退出即生效。工坊的 mod 也不用等游戏启动时慢慢下载——可以只读本地，也可以把工坊内容直接下到 addons。

- 单文件绿色程序，不写注册表，配置跟着游戏目录走
- 所有写操作先备份，改坏了能找回
- 不直接销毁文件：删除 mod、移除插件都只是移到 `backup`，随时能搬回去

## 功能

### Mods：本地与工坊一起管

- 同时扫描 `addons\*.vpk` 与 `addons\workshop\*.vpk`，一个列表看全
- 自动分类：地图、武器、近战、角色皮肤、特感、音效、特效、HUD/界面、材质、脚本……角色还会细到 Bill / Louis / Zoey / Nick / Coach 等，特感带英文名与常用译名
- 预览图：优先读 VPK 内图片，没有就从工坊补，缓存到本地
- 勾选即启用/禁用，写入 `addonlist.txt`；表头可按名称、分类、大小排序，启用列支持三态全开/全关
- 关键字搜索、分类筛选、导出 CSV
- 失效条目检测：`addonlist.txt` 里有记录但文件已不在的，一键清掉
- 脚本入口冲突提示：多个 vscript 插件都带 `director_base_addon.nut` 时给出警告
- **删除 mod**：选中后一键删除，vpk 和同名预览图移到 `backup\mod_removed_…`，同时清掉 `addonlist.txt` 里的记录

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
- **导入插件包**：支持 7z / zip（加密包会弹窗要密码，只用于本次解压、不保存），也可以直接选解压好的文件夹；只认带 SourceMod / MetaMod 的包，纯地图或材质包会提示没找到插件包；整合包里如果是多个独立子包（JSGME 的 `JS-MODS` 那种），会列出来让你勾选，默认只勾插件平台；装完记下每个包写过哪些文件，用来分组和整包移除
- **启动项**：读取 Steam `localconfig.vdf`，一键给 L4D2 加/去 `-insecure`；Steam 运行时拒绝写入，避免被覆盖
- **本地 addons / 本地工坊**：与 Mods 页同一套列样式，直接在这页看本机已有的 mod 并启停

### 创意工坊：浏览与下载

- 仿创意工坊的浏览界面：缩略图列表 + 大图详情 + 简介，显示订阅数、大小、物品 ID
- 进页面不会自动联网，点「浏览热门」或输入关键词搜索才开始请求；工具栏的刷新也是手动触发
- 网络不好时单次请求 25 秒超时并提示，不会一直卡在"正在获取"
- 关键词搜索、热门/最新/好评/订阅最多排序、翻页
- 一键下载到 `left4dead2\addons`：优先官方直链，没有直链可走 SteamCMD 兜底
- 下载完自动刷新 Mods 列表

### 配置与外观

- 内置 cfg 编辑器：列出 `left4dead2\cfg` 下的配置文件，保留原编码（UTF-8 / GBK / BOM），保存前备份
- 日间 / 夜间主题，设置自动保存
- 关于页内置更新记录：按版本列出改动，读随包内嵌的 `CHANGELOG.md`
- 自定义背景图：可调模糊度与透明度，滑块会同步调整内容遮罩，换成角色皮肤壁纸也不影响文字可读

## 截图

| Mods | 来源 |
| --- | --- |
| ![Mods](screenshots/mods.png) | ![来源](screenshots/source.png) |

| 创意工坊 | 配置 |
| --- | --- |
| ![创意工坊](screenshots/workshop.png) | ![配置](screenshots/cfg.png) |

**关于页 · 自定义背景**：换成角色皮肤壁纸也照样能读，滑块会同步压暗内容区。

![关于](screenshots/about.png)

## 下载与运行

1. 到 [Releases](https://github.com/SakuraAzusa/L4D2-Mod-Manager/releases) 下载 `L4D2-Mod-Manager.exe`
2. 双击运行，不需要安装
3. 需要 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)；如果双击提示缺少框架，装一次即可

> 单文件程序首次启动会自解压到临时目录，个别杀软可能误报，加信任即可。

## 快速上手

1. **首次启动**会提示配置与缓存的位置，并自动查找游戏目录；找不到时手动选包含 `left4dead2` 文件夹的那一层
2. 在 **Mods** 页勾选想启用的 mod，状态立即写入 `addonlist.txt`
3. 想让游戏启动更快：打开顶部的 **仅本地读取**
4. 想找新 mod：去 **创意工坊** 页搜索、预览、下载
5. 装了 SourceMod 整合包：到 **来源** 页导入，插件在列表里勾选启停

## 数据存在哪

默认放在游戏目录下，和游戏一起搬走：

```
<游戏目录>\
└─ L4D2 Mod Manager\
   ├─ settings.json    界面、开关、窗口尺寸等设置
   ├─ cache\           预览图缓存
   ├─ backup\          插件导入与启动项修改前的备份
   └─ steamcmd\        需要用到 SteamCMD 时才下载
```

- 游戏目录不可写（例如装在 `Program Files`）时，自动退回 `%APPDATA%\L4D2ModManager`
- 旧版本放在 `%APPDATA%` 的配置与缓存，首次运行会自动迁移
- `addonlist.txt` 的备份仍放在 `left4dead2\addons\addonlist.backup-*.txt`，cfg 备份放在原文件旁边

## 从源码构建

需要 .NET 8 SDK（Windows）：

```powershell
cd 源码
dotnet publish -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

产物在 `源码\dist\L4D2ModManager.exe`。

## 目录结构

```
├─ L4D2 Mod Manager.exe     编译好的单文件程序
├─ CHANGELOG.md             版本更新记录（同时内嵌在「关于」页）
├─ LICENSE                  MIT
├─ screenshots\             README 截图
└─ 源码\
   ├─ MainWindow.xaml(.cs)  主窗口：Mods / 配置 / 关于
   ├─ Views\
   │  ├─ SourcePage          来源：外部插件、本地 mod 列表、启动项
   │  ├─ WorkshopPage        创意工坊独立页
   │  ├─ WorkshopBrowser     工坊列表 / 详情 / 下载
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
      ├─ SteamLaunchOptions  Steam 启动项读写
      ├─ CfgService          cfg 读取 / 备份 / 按编码保存
      ├─ GameLocator         游戏目录定位
      ├─ AppSettings         设置持久化
      └─ AppPaths            数据目录（游戏目录 / %APPDATA%）
```

## 常见问题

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

**Q：整合插件包导进去，是不是所有可选插件都会开？**
不会。压缩包里有几个独立子包就会列几个（例如 `JS-MODS` 里的 `插件平台`、`选-…`、`修正-…`），默认只勾插件平台，其余自己选。装多了想关掉，在 来源 页取消勾选就行——只是把 `.smx` 移到 `plugins/disabled`，不删文件。整包不想要了，点组头的「移除」，这个包装过的文件会一起进 `backup\plugin_removed_…`。

**Q：导入加密插件包，提示要密码？**
在弹窗里输入压缩包密码即可，密码只用于本次解压，不会写进配置。输了不对会提示重试，点取消就放弃导入。解压支持的 7z / zip 密码由本机 7-Zip 处理，没装 7-Zip 时会提示先安装。

**Q：为什么导入地图包提示「没有找到插件包」？**
导入只认插件内容（`addons\sourcemod`、`addons\metamod`、`addons\l4dtoolz` 或 `.smx` 文件）。只有 vpk 的地图、材质、角色包请走 **Mods** 或 **创意工坊**，不要用插件包导入。

**Q：支持正版以外的版本吗？**
只按标准 Steam 目录结构（`steamapps\common\Left 4 Dead 2`）工作，其他版本未测试。

## 免责声明

- 与 Valve、Steam 无关，使用第三方插件与 `-insecure` 的风险由使用者自行承担
- 工坊内容版权归原作者所有，本工具只做本地管理与下载
- 工坊浏览用的是 Steam 社区公开页面与 Web API，请求过多可能被限流

## License

[MIT](LICENSE) © 2026 SakuraAzusa
