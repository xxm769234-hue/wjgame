# Unity 新手教程 V198 接入与回滚

更新日期：2026-12-15。依据用户提供的《weijun-game-project-接口文档(4).md》第 56 节。迁移 V198、展示协议 contractVersion=2、玩家冻结 guideVersion 是不同字段；继续兼容已绑定的协议 1。

## 完整改造前备份

固定目录：`D:/ShuYuMengXing/Backups/20261215-Before-OnboardingV198`。

- `Unity项目-重做新手教程前.zip`：Assets（含 meta）、Packages、ProjectSettings、Tools、Docs 与项目根目录文件，包含磁盘上的未提交修改。
- `PC服务器版-重做新手教程前.zip`：改造前的 PC 成品。
- `backup-manifest.json`：26,169 个源码/资源文件的逐项 SHA-256；压缩包内容已验证。
- `restore_project.py`、`回滚说明.md`：恢复工具和说明。

备份不含 Library、Temp、Logs、obj、.git、Builds、输出、其他备份、Unity 未保存编辑、服务器数据库或账号进度。不要覆盖此备份。

回滚到独立空目录：

```powershell
python "D:/ShuYuMengXing/Backups/20261215-Before-OnboardingV198/restore_project.py" --destination "D:/ShuYuMengXing/RollbackProjects/Before-OnboardingV198"
```

在 Unity Hub 添加恢复目录，用 Unity 2022.3.62f3c1 打开。工具不覆盖当前主工程；恢复源码不重置服务端教程或消费记录。

## 从选角开始

登录先查 `/player/gender`。未选择或初始伙伴未同步时保留必选界面，没有“稍后再选”，其他教学不覆盖选角。403/2014 恢复选角检查，不自动重试消费或领奖。初始角色按原协议发放，客户端不发放、不重置已选记录。

| 主线步骤 | 展示和推进 |
| --- | --- |
| WELCOME | 正式欢迎文案，确认后 ACK |
| CHOOSE_STARTER | 必选角色；已选择时等待服务端对账 |
| OPEN_HOME_MAP | 先关挡住入口的窗口，再点小镇经营；地图就绪后 ACK |
| FOCUS_FREE_LAND | 聚焦兼容免费地块；持续可见后 ACK，不额外点继续 |
| PLACE_FARM_LAND | 建造栏 → 按住颜料罐 → 拖到目标地块 → 松开；真实放地 |
| START_FARM_BUILD | 指定玩家地块上的农场建造 |
| COMPLETE_FARM_BUILD | 同一建筑的加速入口、最新报价确认或自然等待；服务端确认完成 |
| FIRST_CARD_DRAW | 普通池正费用 SINGLE；召唤动画和结果确认优先 |
| UPGRADE_NPC | 角色培养预览及真实升级 |
| FIRST_PRODUCTION_COLLECT | 指向真实产物浮标；正数收取 |
| LEARN_FOOD_SUPPLY | 查看食品、有效建筑数与工时；不要求额外消耗食物 |
| FINISH | 完成说明，确认后 ACK |

旧 `COLLECT_PRODUCTION` 继续兼容。提前成功事实由服务端对账，不要求重复消费。正文按服务端纯文本显示，导航提示另行说明先关窗口、接下来点哪里，不替换正式数量。

## 通用与页内教程

`PlayerOnboardingCatalog` 收录 18 条主线/通用与 46 条页内编码。三条建造提醒继续用独立 `/onboarding/building-reminders`、“知道了／去看看”和 NOTICE 确认，不强制建造。

通用列表按服务端顺序展示：主线、冒险、生产、入驻、装备穿戴/升级/突破、补给、净化、购地、伙伴合成/突破、任务、签到、挂机、商城、邮件、好友。装备按玩家伙伴/装备实例精确定位；净化和购地按场景及坐标分别处理；居民入驻后先指向关窗，再解锁地块。补给成功关窗后不重复要求同一笔补给。

页内索引使用 `/onboarding/page-guides`。只有页面已打开、数据就绪、实际控件可见且可用时才查询相应 current。实操优先说明，同时只展示一条。对应代码位于 `PlayerOnboardingPages.cs`、`HomePageUIPageGuides.cs`、`PlayerOnboardingGameplayPages.cs`、`LandInfoPanelOnboarding.cs`。

覆盖入口包括建筑管理/升级/搬迁/拆除/加速/取消、生产/一键收取/持续供给、场景切换、伙伴图鉴/合成/培养、装备材料、背包/出售、活动/商城/召唤、好友申请/赠礼、补签/邮件/公告、冒险暂停/重试/增益/结算和挂机加速。场景宝箱在当前项目的任务成就列表中按目标类型匹配可领奖行。

备战伙伴的“查看建筑”读取 `/idle-adventure/players/{playerId}/npcs/settled`，按 definition_id 关联可出战列表。说明入驻不影响上阵，不自动解除、不修改编队。旧服务器没有该接口时隐藏入口。

页面条件有两处边界：

- 项目此前按用户要求隐藏“读取配方”按钮，本次不恢复该旧按钮。配方切换锚点仍以真实控件可用性为准，不在隐藏按钮上弹强制教程。
- 文档要求建筑升级前展示下一等级费用及耗时，但列出的建筑接口没有下一等级预览响应，当前本地 upgradeCost/upgradeSeconds 也不是可信报价。本次增加独立确认窗口，明确升级行为，不用本地默认值冒充正式报价。精确升级费用展示需要后端补充预览或在详情返回下一等级字段。建筑加速、伙伴及装备培养已有正式预览，继续使用实际响应。

## 退出、重试与遮罩

- “退出引导”只本地收起本教程和关联未提交预览，不 ACK、不 skip；已提交业务正常结算。后台进度变化不会又弹出已退出的教程。
- “继续引导”重新查询；永久跳过二次确认且必须 available=true、allowSkip=true。PAUSED 跳过与 IN_PROGRESS 步骤 ACK 分开处理。
- ACK/skip 持久化原 UUID、路径及完整 body，重试不改版本。状态冲突先收起过期提示再查询。
- 相同 stateVersion 的目标也可能变化，新目标立即替换旧目标。已绑定实例不接受新发布版本覆盖；终态不能退回。
- 所有客户端请求同时声明实际构建号和 `X-Onboarding-Presentation-Version: 1`。8007/426 提示升级并保留进度。
- 只有通用列表 404 才回退旧主线路由。单条教程或页内索引 404 不改变其他教程的路由。
- 业务成功触发合并查询；预览、失败、同步、教程自身写入不形成刷新循环，也不生成本地完成事实。
- 目标被弹窗挡住时先指向真实关闭按钮；关闭帧仍保护背后地块。目标不存在时释放输入，不自动 ACK。

## 验证、打包与联调

隔离验证工程：`Builds/PC/20261202-PC-Server/Staging`。报告：`Builds/PC/20261215-PC-OnboardingV198/Checks`。

```powershell
python Tools/pc/prepare_onboarding_v198_release.py
./Tools/pc/run_onboarding_v198_checks.ps1
```

检查使用离线 fixture、真实 UI 与鼠标/触摸射线，覆盖建造拖拽、加速入口、产物浮标、工时去重、居民关窗后解锁、返回路由、新版协议及安全退出。`liveFullGuideTested=false` 必须保留，不能将离线检查称为正式账号端到端通过。未改的图像、音频等历史证据在 validation-provenance.json 明确标记继承。

本轮重新执行并通过：引导目标与交互 561 项（包含新版协议 102 项、流程 198 项和节奏 22 项）、补给 51 项及确认协议 39 项、引导与战斗回归 7,511 项、结算与面板 166 项、奖励契约 193 项。报告存在包含关系，不将这些数字相加当作独立测试数量。UI 截图来自隔离测试场景，简化的灰色底图不代表正式场景背景。

PC 构建命令可使用 `./Tools/pc/run_onboarding_v198_checks.ps1 -Build`。成品启动验证使用 `Player/ShuYuMengXing.exe -bookdream-release-check "Checks 的绝对路径" -logFile "日志绝对路径"`。验证通过后生成交付：

```powershell
python Tools/pc/package_windows_release.py "Builds/PC/20261215-PC-OnboardingV198" "D:/ShuYuMengXing/Updates/20261215-PC-OnboardingV198"
python Tools/pc/package_onboarding_v198.py
```

交付目录必须尚不存在，避免覆盖已经交付的成品。源码补充包包含本轮 32 个运行时脚本及 meta、验证工具和本说明；当前主工程已经应用，不必再次覆盖。补充包不能替代完整旧工程备份。

实施时正式服务器页内索引仍为 404、通用列表仍为旧 13 条。服务器发布新版后，用符合首次分配条件的账号测试 18+46 项实际分配。旧账号按首次冻结版本继续，客户端不会强制重置；从选角完整重测应使用新测试账号，或由服务端提供明确的测试重置流程。本次没有修改正式账号进度，没有消费正式账号的彩墨、食品等资源。
