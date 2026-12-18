# StockSim 桌面终端改造与验收

## A. 设计系统

本页按原始评测的顺序整理了 14 组任务。图表、资讯、章节和财经前瞻由子编号区分。代码里的「任务 06c」包含图表报道入口和账本切换，「任务 06d」专指表格列宽与收起明细。所有金额、证券、报道和日期均来自游戏内的模拟世界。

| 用途 | 色值 | 使用约定 |
|---|---|---|
| 画布、面板、浮层 | `#0D131C`、`#101823`、`#172330` | 用亮度和 6 px 间隙分组。浮层背后使用两层透明深色投影 |
| 悬停、选中、重点 | `#203142`、`#1C364C`、`#80C8ED` | 活动标签用深蓝底与亮蓝字。操作反馈不改变控件尺寸 |
| 正文、辅助信息 | `#DAE4EF`、`#9FB1C6` | 正文优先于时间、来源和说明。风险和截止提醒使用琥珀色 |
| 涨跌、平盘 | `#FF4D5A`、`#10B981`、`#9C9C9C` | 默认红涨绿跌。可从「更多 → 设置」反转。成交量跟随蜡烛方向 |
| 字体 | Noto Sans SC、JetBrains Mono Medium | 单位与中文使用思源黑体系列，价格、数量、时间和证券代码使用等宽数字。金额统一右对齐 |
| 尺寸 | 12–14 / 15–17 / 20–28 px | 分别用于刻度与表头、正文、标题及主报价。间距以 4、8、12、16、24 px 为主 |
| 控件 | 标签 28–34 px，确认 38–42 px | 常规弹窗操作宽 112–220 px，职业操作 128–224 px。保留 ATM 两侧各五个实体按键和灯条 |

### 图表实际占用

Windows 验证玩家在 1440 × 810 下读取 `PriceChart.worldBound` 与根节点尺寸。统计包含坐标与量柱，工具栏、新闻条、委托、账本均未计入。专业模式本次持仓一行。数据行数和窗口比例会影响结果。

| 布局 | 宽度占比 | 高度占比 | 整屏面积占比 | 如何切换 |
|---|---:|---:|---:|---|
| [简洁](screenshots/five.png) | 78.3% | 74.3% | 58.2% | 新安装默认，盘口与交易记录可分别打开 |
| [专业](screenshots/professional.png) | 49.0% | 63.3% | 31.0% | 图表工具栏点「专业」，四栏同时保留 |
| [专业收起明细](screenshots/compact.png) | 49.0% | 70.4% | 34.5% | 账本最右侧点「收起明细」。点击任一标签恢复 |
| [放大](screenshots/expand.png) | 98.5% | 77.8% | 76.6% | 点击「放大」。点击「还原」恢复侧栏 |

保留全部侧栏时，盘口和委托需要足够的输入和阅读宽度。要让图表独占七成以上整屏面积，请使用「放大」。缩放与切换布局保留未提交的数量。

![专业交易台](screenshots/professional.png)

## B. 各模块实现片段

### 01、02、03、14 · 公共基础

[Market.uss](../Assets/_Project/UI/Resources/Market.uss) 负责色板、数值、选择状态、投影和入场。UI Toolkit 在该项目中用两层绝对定位元素模拟软投影，避免依赖浏览器的 CSS 阴影滤镜。两层都忽略指针，定位不会参与父元素测量。[Desk.cs](../Assets/_Project/Scripts/Unity/UI/Desk.cs) 在页面切换、弹窗打开时安排入场，持续报价不会重播整页过渡。

```css
.screen .mono, .screen .num, .screen .number-input TextElement {
    -unity-font-definition: resource("TerminalMono");
    letter-spacing: 0;
}
.screen .num { -unity-text-align: middle-right; }
.screen .reveal { transition-property: opacity; transition-duration: 140ms; transition-timing-function: ease-out; }
.screen .reveal.arriving { opacity: 0.72; }
.screen .shade-core { left: 6px; top: 3px; right: 6px; bottom: 8px; background-color: rgba(3, 7, 12, 0.28); border-radius: 12px; }
.screen .panel-tabs .btn.is-on { color: var(--accent); background-color: var(--active); }
```

### 04、05 · 交易台、导航与委托

在 UI Builder 中打开 [TerminalDesk.uxml](../Assets/_Project/UI/Resources/TerminalDesk.uxml) 可编辑四栏。保留各节点的 name，[StockTerminal.cs](../Assets/_Project/Scripts/Unity/UI/StockTerminal.cs) 按名称绑定实时内容。[MarketView.cs](../Assets/_Project/Scripts/Unity/UI/MarketView.cs) 把目标放入导航，新手提示点开后浮在内容上方。数量输入与步进键同排。简洁模式先选方向再确认，专业模式直接显示三种方向。

```css
.topbar .stat { flex-basis: 0; min-width: 68px; flex-grow: 1; align-items: flex-end; padding: 0 4px; }
.screen .ticket .submit-big { flex-grow: 0; flex-basis: auto; height: 42px; margin: 12px 0 4px; font-size: 16px; background-color: #24587b; color: #e3f3ff; }
```

### 06a、06b、06c、06d · 日期、十字线、新闻和账本

[PriceChart.cs](../Assets/_Project/Scripts/Unity/Charts/PriceChart.cs) 使用游戏交易日历前后推算，周末跳过。夜班训练没有对应交易日期，题面使用序号。指针移动保留开高低收，悬停图顶的引线标记预览报道，点击读取对应原文。持仓、委托、成交和财报独立切换。

```csharp
return fullYear ? d.ToString() : d.Month.ToString("00") + "-" + d.Day.ToString("00");
```


```csharp
// [任务 06c] 每次展示一张表。空表只占一行，有数据时容纳至多四行再滚动。
void UpdateLedgerSize()
{
    int count = _ledgerIndex == 0 ? _held : _ledgerIndex == 2 ? _placed : _executed;
    // [任务 04/06d] 专业模式保留持仓和成交计数，允许只收起明细。
    int height = _ledgerCollapsed ? 36 : _ledgerIndex == 1 ? 202 : count <= 0 ? 84 : 80 + 32 * Mathf.Min(4, count);
    if (_ledger.style.height.value.value != height) _ledger.style.height = height;
}
```

[日 K](screenshots/daily.png) · [报道原文](screenshots/story-reader.png) · [绿涨红跌](screenshots/green.png)

### 07、08 · 银行大厅与独立 ATM

[BankIdentity.cs](../Assets/_Project/Scripts/Unity/UI/BankIdentity.cs) 从现有三张银行图集中裁出独立行徽。卡片可以点击图标、文字或入口。银行会话和存取款继续使用原账户系统。[BankBranch.cs](../Assets/_Project/Scripts/Unity/UI/BankBranch.cs) 让 PC 默认使用金额框，展开或折叠数字盘均保留输入。两侧实体键按原要求保留。

```css
.bank-page .bn-grid { flex-direction: row; flex-wrap: wrap; flex-shrink: 0; margin: 14px -6px; }
.bank-page .atm-keys { width: 16%; min-width: 150px; flex-shrink: 0; padding: 0 15px; }
.screen .bank-page Button.primary {
    min-height: 42px;
    min-width: 160px;
    max-width: 248px;
    align-self: flex-start;
    font-size: 16px;
    border-width: 0;
    color: #0c202f;
    background-color: #80c8ed;
}
```

[银行大厅](screenshots/bank.png) · [账户总览](screenshots/portal.png) · [直接键入](screenshots/deposit-pc.png) · [展开数字盘](screenshots/deposit.png) · [存款回执](screenshots/receipt.png)

### 09a、09b、09c · 调查、新闻、弹窗和岗位

[JournalPage.cs](../Assets/_Project/Scripts/Unity/UI/JournalPage.cs) 只统计公开材料。个人标注与正式结论独立。[NewsPage.cs](../Assets/_Project/Scripts/Unity/UI/NewsPage.cs) 用相同报道生成电子报和手机动态，手机显示消息时间、信号栏、头像及双方跟帖。值班、考试、帮助、借贷各自限制操作宽度。对账纠错与财经编辑可以逐页操作，底部确认区始终独立。

```css
.paper { padding: 24px 34px; background-color: #19232e; }
.phone-message.is-reply { flex-direction: row-reverse; }
```


```css
.shift-desk .duty-actions Button {
    height: 40px;
    min-width: 128px;
    max-width: 224px;
    margin: 0 0 0 10px;
    padding: 0 20px;
    font-size: 16px;
    flex-shrink: 0;
}
```

[纸报](screenshots/News.png) · [手机](screenshots/phone.png) · [夜班](screenshots/night.png) · [助理](screenshots/assistant.png) · [编辑](screenshots/editor.png) · [客户经理](screenshots/manager.png) · [考试](screenshots/exam.png) · [帮助](screenshots/Help.png) · [借款](screenshots/job6.png)

### 10a、10b · 年代和决定

[FrontDoor.cs](../Assets/_Project/Scripts/Unity/UI/FrontDoor.cs) 将 [ChapterCard.uxml](../Assets/_Project/UI/Resources/ChapterCard.uxml) 绑定到五个年代和二十个专题，菜单按实际数量生成。五张年代卡片有独立插画，二十个专题用各自的开篇和公司名单。恢复原仓库丢失的 15 个专题时保留了工作区已有的线索日期与发布安排。点「通关条件」查看引擎生成的门槛。[CampaignDesk.cs](../Assets/_Project/Scripts/Unity/UI/CampaignDesk.cs) 在剧情选择页优先显示抉择和后果，完整目标随时可以展开。

```css
.era-grid { flex-direction: row; flex-wrap: wrap; padding: 8px 0; }
```

![五个年代](screenshots/chapters.png)

[二十个专题](screenshots/themes.png) · [剧情抉择](screenshots/family-choice.png) · [展开全部目标](screenshots/full-goals.png) · [第九日结算](screenshots/family-end.png)

### 11、12 · 骑行、生涯与手记

[DeliveryArcade.cs](../Assets/_Project/Scripts/Unity/UI/DeliveryArcade.cs) 为街区、行驶方向、车辆和取送点分配不同颜色与形状。路口灯由车辆接近和占用状态驱动，暂停时保持原状态。取餐和送达分别使用旗帜与圆环。[CareerPage.Projects.cs](../Assets/_Project/Scripts/Unity/UI/CareerPage.Projects.cs) 将导师任务、回单与收入分账并排显示。手记把时间轴与材料正文分开排列。

```css
.arcade-hud-clock { color: #e7eff8; font-size: 22px; width: 92px; -unity-font-definition: resource("TerminalMono"); -unity-text-align: middle-center; }
.arcade-hud-v { color: #e7eff8; font-size: 17px; -unity-font-definition: resource("TerminalMono"); }
```


```css
.career-overview { flex-direction: row; align-items: flex-start; }
.career-main { flex-grow: 1; flex-basis: 0; }
.career-brief { width: 30%; padding: 16px; margin: 8px 0 0 16px; background-color: var(--panel); border-radius: 8px; }
```

[骑行](screenshots/delivery-arcade.png) · [生涯](screenshots/career.png) · [标注证据](screenshots/evidence-marked.png)

### 13a、13b、14 · 财经前瞻与动态反馈

[OutlookPage.cs](../Assets/_Project/Scripts/Unity/UI/OutlookPage.cs) 根据分类、公布日期和关键字筛选，卡片及详情共用日程进度。进度条显示已过交易日比例。页码可回车或点「跳转」，越界时限制在有效范围，非数字恢复当前页。盘口跳价给短暂底色，成交页签高亮 420 毫秒。

```csharp
int clamped = Mathf.Clamp(targetPage, 0, _totalPages - 1);
fill.style.width = Length.Percent(100f * elapsed / span);
```


```css
.screen .panel-tabs .btn.just-filled { background-color: #24584e; color: #a7ebd8; }
```

[日历与卡片](screenshots/Outlook.png) · [349 条记录跳到第 44 页](screenshots/page-44.png)

## C. 验收核对表

| 序号 | 原始任务 | 完成状态 | 修改说明 | 备注 |
|---|---|---|---|---|
| 01 | 减少嵌套细框，支持 UI Builder | 已完成 | 交易台和章节卡拆成 UXML。面板用色阶、留白和轻投影区分 | 动态报价、列表、图形与回调留在 C# |
| 02 | 取消白色高亮与灰色涨跌 | 已完成 | 同一背景和选中状态，红绿涨跌可反转 | 风险提醒独立用琥珀色 |
| 03 | 金融数字等宽对齐 | 已完成 | 盘口、坐标、数字输入、回单、余额、倒计时加载 JetBrains Mono | 中文说明及「万」「亿」用 Noto Sans SC |
| 04 | 精简顶栏，保障图表空间 | 已完成 | 导航嵌入任务，提示用浮层，报价统计均分剩余宽度 | 放大后图表覆盖 76.6% 屏幕 |
| 05 | 下单区分层 | 已完成 | 价格模式、倍数与方向分段，数量步进合并，确认与持仓独立 | 专业布局保留三种交易方向 |
| 06a | 日 K 改日期 | 已完成 | 月日刻度随缩放和平移重新定位，悬停显示完整日期 | 使用游戏内交易日历 |
| 06b | 十字线与开高低收 | 已完成 | 鼠标横纵坐标独立定位，价格标签避让 | 测试覆盖缩放与平移 |
| 06c | 新闻图标、引线与预览 | 已完成 | 同根 K 线的报道可单独命中，预览和行情读数共存 | 测试通过面板坐标发送点击 |
| 06d | 压缩三张空表，列对齐 | 已完成 | 分标签、计数、按行定高、收起明细和固定操作列 | 四行以上滚动 |
| 07 | 大厅行徽与卡片适配暗色 | 已完成 | 独立小行徽配中英文名称，无白色横幅 | 30 家银行入口测试 |
| 08 | 银行独立 ATM 与输入 | 已完成 | 保留每侧五键及灯条。键鼠输入默认开启，数字盘折叠 | 已测存取、转账、流水和账户复核 |
| 09a | 调查档案可读性 | 已完成 | 目录、当前证据、核验和标注区分开 | 未公开材料不提前展示 |
| 09b | 报纸、手机动态 | 已完成 | 暗色报头、来源、行情快照、信号栏、头像和气泡 | 原文和评论各自标明 |
| 09c | 小游戏与通用弹窗操作 | 已完成 | 四岗位与笔试使用固定底部操作区，借款双栏，帮助按钮收窄 | 修复独立对账弹窗反复布局 |
| 10a | 剧情选择有插画和年代感 | 已完成 | 五张年代图、二十个专题、开篇与实际通关条件 | 六格图集的第六幅用于生涯 |
| 10b | 剧情抉择减少目标干扰 | 已完成 | 场景优先，保留选择后果，完整目标可展开 | 截稿和待办持续可见 |
| 11 | 外卖城市、路线、车辆与信号 | 已完成 | 低饱和街区、行车灯、骑手、车道和路线标记 | 路口灯属于视觉提示 |
| 12 | 生涯与调查合理利用空间 | 已完成 | 导师、独立收入项目、调查时间轴和标记计数 | 记录与回单仍可查阅 |
| 13a | 前瞻分类、日历和进度 | 已完成 | 不同事件用图标和文字共同区分，按日筛选 | 进度表示日期，不推断结果 |
| 13b | 直接跳页 | 已完成 | 首末页、页码框、回车或按钮跳转 | 已实测末页与无效输入 |
| 14 | 动效与微交互 | 已完成 | 按钮悬停约 120 ms、页面入场 140 ms、盘口 180 ms、成交提示 420 ms | 动效不拦截点击 |

### 改动的对应范围

新增样式与布局代码旁的 `[任务 NN]` 注释适用于紧随其后的同组实现。二进制和数据文件按下表归类，保留其原有导入格式。

| 任务 | 文件和资源 | 范围 |
|---|---|---|
| 01–06、14 | `TerminalDesk.uxml`、`Market.uss`、`Desk`、`MarketView`、`MarketBrowse`、`MarketSession`、`StockTerminal`、`PriceChart`、`QuoteColors`、`TerminalPrefs` | 终端布局、颜色、点击与反馈 |
| 03 | `TerminalMono.ttf`、`OFL-TerminalMono.txt`、`WindowsRelease` | 等宽字体的导入与发行 |
| 07、08 | `Bank.uss`、`BankIdentity`、`BankPage`、`BankBranch` | 银行卡片、行徽、终端和输入 |
| 09、11 | `Press.uss`、`Shifts.uss`、`Delivery.uss`、`NewsPage`、`HelpPage`、`DutyDesk*`、`DeliveryArcade` | 报刊、操作区、岗位及街景 |
| 10、12 | `Campaign.uss`、`Career.uss`、`ChapterCard.uxml`、`Stories.png`、`FrontDoor`、`CampaignDesk`、`CareerPage*`、`JournalPage`、`scenarios.json` | 场景、关卡清单、证据与生涯分账 |
| 13 | `Outlook.uss`、`OutlookPage` | 进度、日历和页码 |
| 01–14 | 同名导入元数据、`Tests/PlayMode`、`docs/screenshots` | 保留资源引用、界面回归测试和截图 |

本次交付保留工作区已有的模拟规则、职业与成长配置、剧情日历、订单处理、日终复盘和相关编辑模式测试。它们是新版终端读取杠杆、章节条件和线索时间等数据所用的项目基础。与原工作区相比，本轮对场景数据的处理为补回 15 个专题，并把两个专题数量回归断言恢复到完整规模。

### 验证记录

- 使用 Unity 6000.5.8f1。正式构建按 [Tools/Release.ps1](../Tools/Release.ps1) 在独立项目副本执行。编辑模式 191 项，运行模式 29 项，均通过。已核对正式玩家的交易和配送自检。
- [图表测试](../Assets/_Project/Tests/PlayMode/ChartInteractionTests.cs) 覆盖日期、同柱消息、悬浮和真实鼠标命中。[桌面端交互测试](../Assets/_Project/Tests/PlayMode/TerminalPlayModeTests.cs) 覆盖模板、图表空间、草稿、全部银行入口、存取、前瞻跳页和对账五轮。
- [专题回归测试](../Assets/_Project/Tests/EditMode/CampaignRegressionTests.cs) 对每个专题分别提交两种判断，验证独立问题、事件涨跌组合、调查材料及 40 封分支来信。
- 验证玩家在单独的 Windows 副本中自动采集了 81 张图，包括 1280 × 720、1440 × 810、1920 × 1080、2560 × 1080、2560 × 1440 下的交易台。1929 章节的最后一项后果在第 9 日兑现，脚本完成了提前结算。另测一次 2017 调查，使用玩家时钟停在第 5 日公告之前。
- 仓库保留[代表性实机画面](screenshots/)。自动截图为运行时 UI 采集，不等同于全流程人工试玩。截图驱动只存在于验证副本，未编入正式玩家。实际行情与抽取的报道随存档和种子变化。

## D. 完整样式和 C# 布局说明

每张样式表均为完整可导入的 Unity USS。项目已接线，直接打开即可。复制到其他工作副本时，保留 `Assets/_Project/UI/Resources` 的文件名、层次、对应的 `.meta` 和引用资源。模块样式引用公共变量，加载顺序以 [MarketView.cs](../Assets/_Project/Scripts/Unity/UI/MarketView.cs) 和 [FrontDoor.cs](../Assets/_Project/Scripts/Unity/UI/FrontDoor.cs) 为准。

| 完整文件 | 用途 | 主要绑定点 |
|---|---|---|
| [Market.uss](../Assets/_Project/UI/Resources/Market.uss) | 基础、交易台与公共弹窗 | [MarketView](../Assets/_Project/Scripts/Unity/UI/MarketView.cs)、[StockTerminal](../Assets/_Project/Scripts/Unity/UI/StockTerminal.cs)、[MarketBrowse](../Assets/_Project/Scripts/Unity/UI/MarketBrowse.cs)、[Desk](../Assets/_Project/Scripts/Unity/UI/Desk.cs)、[HelpPage](../Assets/_Project/Scripts/Unity/UI/HelpPage.cs) |
| [Bank.uss](../Assets/_Project/UI/Resources/Bank.uss) | 大厅、ATM 与金额编辑 | [BankPage](../Assets/_Project/Scripts/Unity/UI/BankPage.cs)、[BankIdentity](../Assets/_Project/Scripts/Unity/UI/BankIdentity.cs)、[BankBranch](../Assets/_Project/Scripts/Unity/UI/BankBranch.cs) |
| [Campaign.uss](../Assets/_Project/UI/Resources/Campaign.uss) | 目标栏、场景和调查档案 | [FrontDoor](../Assets/_Project/Scripts/Unity/UI/FrontDoor.cs)、[CampaignDesk](../Assets/_Project/Scripts/Unity/UI/CampaignDesk.cs)、[JournalPage](../Assets/_Project/Scripts/Unity/UI/JournalPage.cs) |
| [Career.uss](../Assets/_Project/UI/Resources/Career.uss) | 生涯与借款 | [CareerPage](../Assets/_Project/Scripts/Unity/UI/CareerPage.cs)、[CareerPage.Projects](../Assets/_Project/Scripts/Unity/UI/CareerPage.Projects.cs) |
| [Delivery.uss](../Assets/_Project/UI/Resources/Delivery.uss) | 外卖街景和状态栏 | [DeliveryArcade](../Assets/_Project/Scripts/Unity/UI/DeliveryArcade.cs) |
| [Outlook.uss](../Assets/_Project/UI/Resources/Outlook.uss) | 前瞻指数、日程和分页 | [OutlookPage](../Assets/_Project/Scripts/Unity/UI/OutlookPage.cs) |
| [Press.uss](../Assets/_Project/UI/Resources/Press.uss) | 电子报与手机动态 | [NewsPage](../Assets/_Project/Scripts/Unity/UI/NewsPage.cs)、[MarketSession](../Assets/_Project/Scripts/Unity/UI/MarketSession.cs) |
| [Shifts.uss](../Assets/_Project/UI/Resources/Shifts.uss) | 职业小游戏和考试 | [DutyDesk](../Assets/_Project/Scripts/Unity/UI/DutyDesk.cs)、[DutyDesk.Station](../Assets/_Project/Scripts/Unity/UI/DutyDesk.Station.cs)、[DutyDesk.Audit](../Assets/_Project/Scripts/Unity/UI/DutyDesk.Audit.cs)、[DutyDesk.Editor](../Assets/_Project/Scripts/Unity/UI/DutyDesk.Editor.cs)、[DutyDesk.Night](../Assets/_Project/Scripts/Unity/UI/DutyDesk.Night.cs)、[DutyDesk.Service](../Assets/_Project/Scripts/Unity/UI/DutyDesk.Service.cs) |

1. **01 / 04 / 05** 静态区域顺序由 [TerminalDesk.uxml](../Assets/_Project/UI/Resources/TerminalDesk.uxml) 控制。保留 `desk-symbols`、`desk-chart`、`desk-tools`、`desk-indicators`、`desk-depth`、`desk-ticket` 六个挂接点。布局切换只修改可见性，不重建输入框。
2. **03** 数字列使用 `.num` 或 `.mono`，带「股」「元」「万」的混排文本单独保留中文字体。字体文件和授权见 [TerminalMono.ttf](../Assets/_Project/UI/Resources/TerminalMono.ttf)、[JetBrains Mono 授权](../Assets/_Project/UI/Resources/OFL-TerminalMono.txt) 与 [Noto 授权](../Assets/_Project/UI/Resources/OFL-NotoSansSC.txt)。[WindowsRelease.cs](../Assets/_Project/Scripts/Editor/WindowsRelease.cs) 会把两份授权放入发行包。
3. **06 / 13 / 14** 图表与前瞻卡片让装饰图层忽略指针，点击事件交给对应的按钮。报价更新应复用行对象。新增浮层使用 `Desk.Modal`，定位装饰层用绝对布局，避免触发反复测量。
4. **10 / 12** [ChapterCard.uxml](../Assets/_Project/UI/Resources/ChapterCard.uxml) 由 `Desk.Template` 实例化。[Stories.png](../Assets/_Project/UI/Resources/Stories.png) 是为游戏生成的 2 × 3 插画图集，按从左到右、从上到下依次为 1929、2009、2017、2000、2100 和生涯。按 ID 在 `Desk.Scene` 取样，不依赖列表排序。20 个行业专题保留文字和公司组合，未套用其他年代的图。
5. **07 / 08** 行徽使用仓库已有的 BankMarks0 至 BankMarks2 图集。品牌底色只占小块徽章，保留原银行业务和 ATM 大型按键。修改图集时同步核对行徽裁切坐标及入口拾取范围。

完整代码以以上链接指向的项目文件为准。Windows 发行包和可直接复制的界面源码包单独交付，避免把 Unity 缓存和验证程序提交到仓库。
