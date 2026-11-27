# PlayerPeek —— 杀戮尖塔 2 联机队友信息模组

纯客户端 UI 增强：**看队友的手牌、牌堆、金币**。不修改任何游戏逻辑、不发网络包，因此

- 不参与联机校验（清单里 `affects_gameplay: false`），**队友没装也能一起玩**；
- 不会引起不同步。

## 功能

1. **队友手牌预览（实时）**：鼠标悬停左上角队友头像，或悬停场上队友的角色，弹出其当前手牌。
   队友抽牌 / 出牌 / 弃牌 / 消耗 / 变牌时会实时同步，并直接复用原版特效
   （消耗用 `NCardExhaustQuickVfx`，变牌用 `NCardTransformShineVfx`），其余变化用自绘的淡入淡出 / 平移；
   另有 0.2s 轮询兜底，保证预览里显示的永远和队友真实手牌一致。
   鼠标移到预览上时卡片会停留，离开后 0.25s 收起。
2. **牌堆视角切换**：打开抽牌堆 / 弃牌堆 / 消耗堆后，界面顶部出现「视角」切换条，
   点队友名字即可查看该队友的同一类牌堆。
3. **队友金币**：点击左上角队友头像打开详情页时，名字下方显示该队友当前金币。
4. **空牌堆也能看**：抽牌堆 / 弃牌堆没有牌时，原版只弹一句"牌堆已空"不打开界面，本模组会照常打开
   （配合视角切换条，任何时刻都能翻队友的牌堆）；消耗堆按钮也从"有牌才显示"改为常驻显示，空堆可打开。
5. **总开关 + 分项开关**：主菜单 → 设置 → Mod Configuration → PlayerPeek。

## 安装

### 依赖

| 依赖 | 说明 |
|---|---|
| 游戏 **≥ 0.113.1** | 清单里的 `min_game_version` |
| **BaseLib**（创意工坊 `3737335127`，≥ 3.0.0） | 清单里声明了这条依赖：**没装 BaseLib 时加载器会把 PlayerPeek 标成 Failed，模组不会加载**。BaseLib 只用来把开关挂进设置菜单；即使设置界面注册失败，功能仍按默认全开运行 |

### 手动安装

1. **完全退出游戏**（运行中的进程会锁住已加载的 DLL）。
2. 先装好 BaseLib（Steam 创意工坊订阅即可）。
3. 取两个文件：`dist/PlayerPeek.dll` 与 `dist/PlayerPeek.json`（清单）。
   仓库里已经放了发布用的二进制，每次 Release 构建会自动刷新；也可以按下面的「从源码构建」自己生成。
4. 在游戏根目录下建 `mods/PlayerPeek/`，把两个文件放进去：

   ```
   <游戏根目录>/mods/PlayerPeek/PlayerPeek.dll
   <游戏根目录>/mods/PlayerPeek/PlayerPeek.json
   ```

   常见路径：

   - Windows：`C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2\mods\PlayerPeek\`
   - Linux：`~/.steam/steam/steamapps/common/Slay the Spire 2/mods/PlayerPeek/`

5. 启动游戏。首次以带模组的方式启动时，游戏会自己弹一次确认（原版行为）。

> 目录名随意，但 `PlayerPeek.dll` / `PlayerPeek.json` 必须与清单里的 `id` 同名、放在同一目录 ——
> 加载器是按 `<id>.dll` 找程序集的。

### 从源码构建并自动部署

构建脚本跨平台，只依赖 .NET SDK 9+，会自动找 Steam 库里的游戏目录与 `data_sts2_*` 数据目录：

```bash
bash build.sh                  # Linux / macOS / Git Bash：编译并部署
powershell -File build.ps1     # Windows PowerShell
build.cmd                      # Windows cmd
dotnet run --project build --  # 任意平台直接调用
```

部署目标就是上面的 `<游戏根目录>/mods/PlayerPeek/`。只编译不部署用 `--no-deploy`；
找不到游戏目录时显式指定：

```bash
bash build.sh --game "D:/Steam/steamapps/common/Slay the Spire 2"
STS2_GAME_DIR="/path/to/Slay the Spire 2" bash build.sh
```

Release 构建成功后会自动刷新 `dist/PlayerPeek.dll` 与清单副本 —— 那是给人直接下载安装的发布二进制，
发版时连同 `dist/` 一起提交（托管程序集与平台无关，一份就能在 Windows / Linux / macOS 上用）。
`bin/`、`obj/` 等中间产物不入库；编译需要本机的游戏程序集（`data_sts2_*/sts2.dll` 等），这些 DLL 不随仓库分发。

## 卸载

1. **完全退出游戏**。
2. 删除 `<游戏根目录>/mods/PlayerPeek/` 整个目录。
3. 可选：删除配置 `%APPDATA%\SlayTheSpire2\mod_configs\PlayerPeek.cfg`
   （Linux / macOS 上是 `~/.config/SlayTheSpire2/mod_configs/`）。
4. **不要顺手删 BaseLib**：其它模组可能也在用，而且本模组下次安装还会需要它。

## 禁用（保留文件，随时再打开）

游戏内置加载器没有模组开关界面，禁用走下面任意一种：

1. **改设置文件**（推荐，最干净）
   编辑 `settings.save` 里 `mod_settings.mod_list` 中对应条目，把 `is_enabled` 改成 `false`：

   ```json
   { "id": "PlayerPeek", "is_enabled": false, "source": "mods_directory" }
   ```

   文件位置：

   - Steam：`%APPDATA%\SlayTheSpire2\steam\<SteamID>\settings.save`
   - 离线 / 非 Steam：`%APPDATA%\SlayTheSpire2\default\1\settings.save`

   改完重启游戏。`source` 必须与安装位置一致（手动装在 `mods/` 下是 `mods_directory`，
   创意工坊是 `steam_workshop`），否则这条记录不会命中。
2. **移出 `mods/` 目录**：把 `mods/PlayerPeek/` 改名（如 `PlayerPeek.off`）或移到游戏目录外。
3. **临时全部禁用**：启动参数加 `nomods`，本次启动不加载任何模组。

禁用后队友的手牌预览、牌堆视角切换、金币都不再出现；联机不受影响（本来就不参与校验）。

## 使用

| 操作 | 效果 |
|---|---|
| 悬停左上角队友头像 | 弹出队友当前手牌 |
| 悬停场上队友角色 | 同上 |
| 鼠标移到预览上 | 卡片停留，方便细看；移开后 0.25s 收起 |
| 打开抽牌堆 / 弃牌堆 / 消耗堆 | 界面顶部出现「视角」切换条，点队友名字看他的同类牌堆 |
| 点击队友头像打开详情页 | 名字下方显示该队友金币 |
| 主菜单 → 设置 → Mod Configuration → PlayerPeek | 总开关与分项开关 |

配置写在 `%APPDATA%\SlayTheSpire2\mod_configs\PlayerPeek.cfg`（由 BaseLib 管理）。

## 目录

```
.
├── PlayerPeek.csproj              # 只写 AssemblyName/RootNamespace
├── Directory.Build.props          # 编译设置 + 游戏程序集引用（路径由构建器注入）
├── PlayerPeek.json                # 模组清单（affects_gameplay: false，依赖 BaseLib）
├── ModEntry.cs                    # [ModInitializer] 入口（组合根）
├── Patches/
│   └── Patches.cs                 # 10 个 Harmony 补丁（逐个安装 + 容错）
├── Features/                      # 每个功能一块，互不依赖
│   ├── HandPreviewOverlay.cs      # 队友手牌浮层（实时 diff + 原版特效）
│   ├── TransformTracker.cs        # 变牌的确定性 (原卡 → 新卡) 记录
│   ├── PileScreenSwitcher.cs      # 牌堆界面视角切换条
│   ├── EmptyPileAccess.cs         # 空牌堆可打开 + 消耗堆按钮常驻
│   └── GoldBadge.cs               # 队友详情页金币
├── Config/
│   ├── PeekConfig.cs              # BaseLib 设置项
│   ├── FeatureFlags.cs            # 开关的实际存储（BaseLib 缺失时的默认值）
│   └── ConfigBootstrap.cs         # 惰性注册配置，容忍 BaseLib 加载顺序/缺失
├── Common/
│   ├── PlayerUtil.cs              # 玩家/牌堆等只读工具
│   └── UiKit.cs                   # 控件构造与动画小工具
├── build/                         # 跨平台构建器（探测游戏目录 → 编译 → 部署）
├── build.sh / build.ps1 / build.cmd   # 薄壳入口
├── dist/                          # 发布用二进制（<Mod>.dll + 清单副本），随仓库提交
├── tools/Verify/                  # 静态校验：补丁目标 / 字段 / 成员是否还在
├── verify/targets.json            # 给 tools/Verify 的目标清单
└── README.md
```

## 静态校验（开发用）

不启动游戏也能验证补丁目标还在：

```bash
dotnet run -c Release --project tools/Verify
```

输出 `ALL CHECKS PASSED` 表示 `verify/targets.json` 里列的 10 个补丁都能挂到当前版本的
`sts2.dll` 上，依赖的私有字段 / 公开成员也都还在。游戏更新后先跑它。

## 排错

游戏日志：`%APPDATA%\SlayTheSpire2\logs\godot.log`，搜 `[PlayerPeek]`：

- `initializing (v1.0.0.0)` → 模组被加载；
- `patched NMultiplayerPlayerState.OnFocus` ×10 → 补丁全部成功；
- `config registered to BaseLib` → 设置项已注册；
- `hand preview: 某某 (6 cards)` → 悬停时确实抓到了队友手牌数据。

如果只看到 `BaseLib config UI unavailable`，说明 BaseLib 的设置 API 注册失败：
功能仍按默认全开运行，只是设置菜单里看不到 PlayerPeek 的开关。
如果日志里 PlayerPeek 根本没被加载，先确认 BaseLib 已安装并加载成功（依赖检查在加载前）。
