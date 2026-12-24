using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;

namespace Sanguosha.Game;

/// <summary>
/// 优化后的三国杀OL风格创建房间大厅、军争顶部信息栏，以及出牌/响应读条倒计时。
/// </summary>
public partial class Main
{
    private static readonly int[] TurnTimerPresets = [15, 20, 30];

    private bool _turnTimerEnabled = true;
    private int _turnTimerSeconds = 15;
    private int _activeTurnTimerSeconds;
    private double _decisionRemainingSeconds;
    private DecisionRequest? _timedDecisionRequest;

    // 顶部栏组件
    private PanelContainer _topBarPanel = null!;
    private HBoxContainer _topBarMenuGroup = null!;
    private HBoxContainer _topBarGameGroup = null!;
    private Label _topModeLabel = null!;
    private Label _topTurnLabel = null!;
    private Label _topActorLabel = null!;
    private Label _topAliveLabel = null!;
    private Label _topPilesLabel = null!;
    private PanelContainer _topTimerChip = null!;
    private Label _topTimerChipLabel = null!;
    private HBoxContainer _topIdentityRow = null!;
    private HBoxContainer _topPhaseRow = null!;

    // 创建房间界面组件
    private VBoxContainer _roomGeneralPreviewBox = null!;
    private HBoxContainer _roomIdentityPreviewRow = null!;
    private Button _timerEnableButton = null!;
    private Button _timerDisableButton = null!;
    private readonly Dictionary<int, Button> _timerPresetButtons = [];
    private Label _timerHintLabel = null!;
    private Button _hostCreateButton = null!;
    private Button _hostJoinButton = null!;
    private PanelContainer _roomSeatsCard = null!;
    private VBoxContainer _roomSeatsBox = null!;
    private Label _lanIpLabel = null!;
    private Label _lanIpAllLabel = null!;
    private string _lanPrimaryIp = "127.0.0.1";
    private string? _publicIpv4;
    private string? _publicIpLocation;
    private bool _publicIpLoading;
    private bool _publicIpFailed;
    private int _publicIpFetchGeneration;

    // 对局读条进度条
    private PanelContainer _turnTimerBarPanel = null!;
    private ColorRect _turnTimerFill = null!;
    private Label _turnTimerTextLabel = null!;

    private int ConfiguredTurnTimerSeconds => _turnTimerEnabled ? _turnTimerSeconds : 0;

    // ---------------------------------------------------------------------
    // 军争顶部栏（菜单态简洁标题 / 对局态完整军争局势栏）
    // ---------------------------------------------------------------------

    private PanelContainer BuildTopBar()
    {
        var bar = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, 42),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var barStyle = MakePanelStyle(
            new Color(0.025f, 0.04f, 0.052f, 0.92f),
            new Color(0.62f, 0.5f, 0.28f, 0.85f));
        barStyle.ContentMarginLeft = 14;
        barStyle.ContentMarginRight = 12;
        barStyle.ContentMarginTop = 4;
        barStyle.ContentMarginBottom = 4;
        barStyle.CornerRadiusTopLeft = 8;
        barStyle.CornerRadiusTopRight = 8;
        barStyle.CornerRadiusBottomLeft = 8;
        barStyle.CornerRadiusBottomRight = 8;
        bar.AddThemeStyleboxOverride("panel", barStyle);

        var row = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Begin,
        };
        row.AddThemeConstantOverride("separation", 12);
        bar.AddChild(row);

        // 菜单态分组
        _topBarMenuGroup = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _topBarMenuGroup.AddThemeConstantOverride("separation", 12);
        row.AddChild(_topBarMenuGroup);

        var title = new Label
        {
            Text = "三国杀 · 军争篇",
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", new Color(0.95f, 0.84f, 0.56f));
        title.AddThemeConstantOverride("outline_size", 4);
        title.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.025f, 0.01f));
        _topBarMenuGroup.AddChild(title);

        _statusLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 15);
        _statusLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.82f, 0.74f));
        _topBarMenuGroup.AddChild(_statusLabel);

        // 对局态分组（军争顶部信息栏）
        _topBarGameGroup = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Visible = false,
        };
        _topBarGameGroup.AddThemeConstantOverride("separation", 10);
        row.AddChild(_topBarGameGroup);

        var modeChip = BuildTopChip(
            new Color(0.45f, 0.31f, 0.09f, 0.92f),
            new Color(0.92f, 0.75f, 0.38f, 0.95f),
            out _topModeLabel,
            13,
            new Color(1f, 0.94f, 0.76f));
        _topBarGameGroup.AddChild(modeChip);

        var turnChip = BuildTopChip(
            new Color(0.15f, 0.22f, 0.32f, 0.92f),
            new Color(0.55f, 0.72f, 0.94f, 0.88f),
            out _topTurnLabel,
            14,
            new Color(0.97f, 0.92f, 0.74f));
        _topBarGameGroup.AddChild(turnChip);

        _topActorLabel = new Label
        {
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            CustomMinimumSize = new Vector2(150, 0),
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        _topActorLabel.AddThemeFontSizeOverride("font_size", 14);
        _topActorLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.9f, 0.74f));
        _topBarGameGroup.AddChild(_topActorLabel);

        _topPhaseRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        _topPhaseRow.AddThemeConstantOverride("separation", 3);
        _topBarGameGroup.AddChild(_topPhaseRow);

        _topBarGameGroup.AddChild(MakeHudDivider());

        _topAliveLabel = new Label
        {
            VerticalAlignment = VerticalAlignment.Center,
        };
        _topAliveLabel.AddThemeFontSizeOverride("font_size", 13);
        _topAliveLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.86f, 0.78f));
        _topBarGameGroup.AddChild(_topAliveLabel);

        _topIdentityRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        _topIdentityRow.AddThemeConstantOverride("separation", 4);
        _topBarGameGroup.AddChild(_topIdentityRow);

        _topBarGameGroup.AddChild(MakeHudDivider());

        _topPilesLabel = new Label
        {
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _topPilesLabel.AddThemeFontSizeOverride("font_size", 13);
        _topPilesLabel.AddThemeColorOverride("font_color", new Color(0.82f, 0.88f, 0.92f));
        _topBarGameGroup.AddChild(_topPilesLabel);

        _topTimerChip = BuildTopChip(
            new Color(0.08f, 0.14f, 0.18f, 0.92f),
            new Color(0.55f, 0.48f, 0.3f, 0.85f),
            out _topTimerChipLabel,
            13,
            new Color(0.92f, 0.88f, 0.72f));
        _topBarGameGroup.AddChild(_topTimerChip);

        // 右侧武将图鉴按钮（菜单与对局态均可随时查看全部武将与技能）
        _galleryButton = new Button
        {
            Text = "武将图鉴",
            CustomMinimumSize = new Vector2(96, 30),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomSecondaryButton(_galleryButton);
        _galleryButton.Pressed += ToggleGeneralGallery;
        row.AddChild(_galleryButton);

        // 右侧主菜单按钮
        _menuButton = new Button
        {
            Text = "主菜单",
            CustomMinimumSize = new Vector2(88, 30),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomSecondaryButton(_menuButton);
        _menuButton.Pressed += EnterMenu;
        row.AddChild(_menuButton);

        _topBarPanel = bar;
        return bar;
    }

    private static PanelContainer BuildTopChip(
        Color bg,
        Color border,
        out Label textLabel,
        int fontSize,
        Color textColor)
    {
        var chip = new PanelContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        var style = MakePanelStyle(bg, border);
        style.ContentMarginLeft = 9;
        style.ContentMarginRight = 9;
        style.ContentMarginTop = 2;
        style.ContentMarginBottom = 2;
        style.CornerRadiusTopLeft = 5;
        style.CornerRadiusTopRight = 5;
        style.CornerRadiusBottomLeft = 5;
        style.CornerRadiusBottomRight = 5;
        chip.AddThemeStyleboxOverride("panel", style);

        textLabel = new Label
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        textLabel.AddThemeFontSizeOverride("font_size", fontSize);
        textLabel.AddThemeColorOverride("font_color", textColor);
        chip.AddChild(textLabel);
        return chip;
    }

    private void RefreshTopBarMode(bool showMenu)
    {
        _topBarMenuGroup.Visible = showMenu;
        _topBarGameGroup.Visible = !showMenu;
        _menuButton.Text = showMenu ? "返回主菜单" : "退出对局";
        if (_galleryButton is not null && IsInstanceValid(_galleryButton))
        {
            _galleryButton.Text = _showGeneralGallery
                ? (showMenu ? "返回大厅" : "返回对局")
                : "武将图鉴";
            if (_showGeneralGallery)
            {
                StyleRoomPrimaryButton(_galleryButton);
                _galleryButton.AddThemeFontSizeOverride("font_size", 14);
            }
            else
            {
                StyleRoomSecondaryButton(_galleryButton);
            }
        }
    }

    private void RenderTopGameBar(GameView view)
    {
        var aliveCount = view.Players.Count(player => player.Alive);
        _topModeLabel.Text = view.Players.Count >= 8 ? "八人军争" : "五人军争";
        _topTurnLabel.Text = $"第 {view.TurnNumber} 回合";

        if (view.Winner != (int)GameWinner.None)
        {
            _topActorLabel.Text = "本局结束 · " + WinnerText((GameWinner)view.Winner);
            _topActorLabel.AddThemeColorOverride("font_color", new Color(1f, 0.84f, 0.42f));
        }
        else
        {
            _topActorLabel.Text = $"当前：{PlayerName(view, view.CurrentPlayerId)}";
            _topActorLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.9f, 0.74f));
        }

        _topAliveLabel.Text = $"存活 {aliveCount}/{view.Players.Count}";
        _topPilesLabel.Text = $"牌堆 {view.DrawPileCount} · 弃牌 {view.DiscardPileCount}";

        RenderIdentitySummaryRow(_topIdentityRow, view);
        RenderPhaseProgressRow(_topPhaseRow, view);
        UpdateTopTimerChip();
    }

    private void UpdateTopTimerChip()
    {
        if (_topTimerChip is null || !IsInstanceValid(_topTimerChip))
        {
            return;
        }

        if (_activeTurnTimerSeconds <= 0)
        {
            _topTimerChipLabel.Text = "无读条";
            var style = MakePanelStyle(
                new Color(0.1f, 0.13f, 0.16f, 0.85f),
                new Color(0.42f, 0.42f, 0.42f, 0.75f));
            style.ContentMarginLeft = 9;
            style.ContentMarginRight = 9;
            style.ContentMarginTop = 2;
            style.ContentMarginBottom = 2;
            style.CornerRadiusTopLeft = 5;
            style.CornerRadiusTopRight = 5;
            style.CornerRadiusBottomLeft = 5;
            style.CornerRadiusBottomRight = 5;
            _topTimerChip.AddThemeStyleboxOverride("panel", style);
            _topTimerChipLabel.AddThemeColorOverride("font_color", new Color(0.75f, 0.78f, 0.82f));
            return;
        }

        var counting = _pendingRequest is not null && _timedDecisionRequest is not null;
        if (counting)
        {
            var seconds = Math.Max(0, (int)Math.Ceiling(_decisionRemainingSeconds));
            var urgent = _decisionRemainingSeconds <= 5.0;
            _topTimerChipLabel.Text = $"读条 {seconds}s";
            var style = MakePanelStyle(
                urgent ? new Color(0.58f, 0.13f, 0.1f, 0.96f) : new Color(0.48f, 0.34f, 0.08f, 0.94f),
                urgent ? new Color(1f, 0.48f, 0.38f, 1f) : new Color(1f, 0.84f, 0.42f, 0.96f));
            style.ContentMarginLeft = 9;
            style.ContentMarginRight = 9;
            style.ContentMarginTop = 2;
            style.ContentMarginBottom = 2;
            style.CornerRadiusTopLeft = 5;
            style.CornerRadiusTopRight = 5;
            style.CornerRadiusBottomLeft = 5;
            style.CornerRadiusBottomRight = 5;
            _topTimerChip.AddThemeStyleboxOverride("panel", style);
            _topTimerChipLabel.AddThemeColorOverride(
                "font_color",
                urgent ? new Color(1f, 0.93f, 0.9f) : new Color(1f, 0.96f, 0.82f));
        }
        else
        {
            _topTimerChipLabel.Text = $"读条 {_activeTurnTimerSeconds}s";
            var style = MakePanelStyle(
                new Color(0.08f, 0.16f, 0.2f, 0.9f),
                new Color(0.42f, 0.68f, 0.74f, 0.82f));
            style.ContentMarginLeft = 9;
            style.ContentMarginRight = 9;
            style.ContentMarginTop = 2;
            style.ContentMarginBottom = 2;
            style.CornerRadiusTopLeft = 5;
            style.CornerRadiusTopRight = 5;
            style.CornerRadiusBottomLeft = 5;
            style.CornerRadiusBottomRight = 5;
            _topTimerChip.AddThemeStyleboxOverride("panel", style);
            _topTimerChipLabel.AddThemeColorOverride("font_color", new Color(0.82f, 0.95f, 0.96f));
        }
    }

    // ---------------------------------------------------------------------
    // 优化后的创建房间 / 备战大厅界面
    // ---------------------------------------------------------------------

    private PanelContainer BuildCreateRoomPanel()
    {
        var panel = new PanelContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var panelStyle = MakePanelStyle(
            new Color(0.03f, 0.048f, 0.064f, 0.9f),
            new Color(0.58f, 0.47f, 0.26f, 0.88f));
        panelStyle.ContentMarginLeft = 22;
        panelStyle.ContentMarginRight = 22;
        panelStyle.ContentMarginTop = 18;
        panelStyle.ContentMarginBottom = 18;
        panelStyle.CornerRadiusTopLeft = 12;
        panelStyle.CornerRadiusTopRight = 12;
        panelStyle.CornerRadiusBottomLeft = 12;
        panelStyle.CornerRadiusBottomRight = 12;
        panel.AddThemeStyleboxOverride("panel", panelStyle);

        var outerBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        outerBox.AddThemeConstantOverride("separation", 14);
        panel.AddChild(outerBox);

        // 顶部标题栏
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        outerBox.AddChild(headerRow);

        var roomTitle = new Label { Text = "创建房间 · 军争备战厅" };
        roomTitle.AddThemeFontSizeOverride("font_size", 24);
        roomTitle.AddThemeColorOverride("font_color", new Color(0.96f, 0.85f, 0.56f));
        roomTitle.AddThemeConstantOverride("outline_size", 3);
        roomTitle.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.01f));
        headerRow.AddChild(roomTitle);

        var roomSubtitle = new Label
        {
            Text = "经典军争身份局 · 支持单机人机演练与局域网 / 外网多人联机",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        roomSubtitle.AddThemeFontSizeOverride("font_size", 14);
        roomSubtitle.AddThemeColorOverride("font_color", new Color(0.74f, 0.78f, 0.82f));
        headerRow.AddChild(roomSubtitle);

        // 主体双栏
        var columns = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        columns.AddThemeConstantOverride("separation", 18);
        outerBox.AddChild(columns);

        // === 左栏：武将选择、技能预览与青铜虎符 ===
        var leftCard = BuildRoomSubCard(0.43f);
        columns.AddChild(leftCard);

        var leftBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        leftBox.AddThemeConstantOverride("separation", 10);
        leftCard.AddChild(leftBox);

        var generalHeaderRow = new HBoxContainer();
        generalHeaderRow.AddThemeConstantOverride("separation", 8);
        leftBox.AddChild(generalHeaderRow);
        var generalHeader = BuildRoomSectionHeader("点将台 · 选择你的武将");
        generalHeader.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        generalHeaderRow.AddChild(generalHeader);

        var openGalleryBtn = new Button
        {
            Text = $"全部武将图鉴（{GeneralCatalog.All.Count}）▸",
            CustomMinimumSize = new Vector2(0, 28),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomSecondaryButton(openGalleryBtn);
        openGalleryBtn.AddThemeFontSizeOverride("font_size", 12);
        openGalleryBtn.Pressed += () => OpenGeneralGallery(_selectedGeneralId);
        generalHeaderRow.AddChild(openGalleryBtn);

        _generalIds = GeneralCatalog.All.Select(general => general.Id).ToArray();
        _generalSelect = new OptionButton
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 38),
        };
        foreach (var general in GeneralCatalog.All)
        {
            var pack = GeneralPreviewData.PackName(general.Pack);
            var tag = string.IsNullOrEmpty(pack)
                ? GeneralPreviewData.KingdomName(general.Kingdom)
                : $"{GeneralPreviewData.KingdomName(general.Kingdom)}·{pack}";
            _generalSelect.AddItem($"【{tag}】{general.Name}（{general.MaxHp}血）");
        }

        _generalSelect.Selected = Math.Max(0, Array.IndexOf(_generalIds, _selectedGeneralId));
        StyleSelect(_generalSelect);
        _generalSelect.ItemSelected += index =>
        {
            if ((int)index >= 0 && (int)index < _generalIds.Length)
            {
                _selectedGeneralId = _generalIds[(int)index];
                RefreshRoomGeneralPreview();
                RefreshRoomSeatsPreview();
            }
        };
        leftBox.AddChild(_generalSelect);

        _roomGeneralPreviewBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _roomGeneralPreviewBox.AddThemeConstantOverride("separation", 8);
        leftBox.AddChild(_roomGeneralPreviewBox);

        _tallyPreview = BuildTallyPreview();
        if (_tallyPreview is not null)
        {
            if (_tallyPreview.GetChildCount() > 0 && _tallyPreview.GetChild(0) is SubViewportContainer svc)
            {
                svc.CustomMinimumSize = new Vector2(0, 155);
            }

            leftBox.AddChild(_tallyPreview);
        }

        // === 右栏：房间规则、单机开局、局域网联机 ===
        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.57f,
        };
        rightCol.AddThemeConstantOverride("separation", 12);
        columns.AddChild(rightCol);

        // 卡片 1：房间规则配置
        var rulesCard = BuildRoomSubCard(1f, expandVertical: false);
        rightCol.AddChild(rulesCard);

        var rulesBox = new VBoxContainer();
        rulesBox.AddThemeConstantOverride("separation", 10);
        rulesCard.AddChild(rulesBox);

        rulesBox.AddChild(BuildRoomSectionHeader("房间规则"));

        // 对局人数
        var countRow = new HBoxContainer();
        countRow.AddThemeConstantOverride("separation", 10);
        rulesBox.AddChild(countRow);

        var countLabel = new Label
        {
            Text = "对局人数",
            CustomMinimumSize = new Vector2(88, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        countLabel.AddThemeColorOverride("font_color", new Color(0.9f, 0.86f, 0.75f));
        countRow.AddChild(countLabel);

        _playerCountSelect = new OptionButton
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 36),
        };
        _playerCountSelect.AddItem("5 人军争身份局");
        _playerCountSelect.AddItem("8 人军争身份局");
        _playerCountSelect.Selected = _playerCount >= 8 ? 1 : 0;
        StyleSelect(_playerCountSelect);
        _playerCountSelect.ItemSelected += index =>
        {
            _playerCount = (int)index == 1 ? 8 : 5;
            RefreshRoomIdentityPreview();
            RefreshRoomSeatsPreview();
        };
        countRow.AddChild(_playerCountSelect);

        _roomIdentityPreviewRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.End,
        };
        _roomIdentityPreviewRow.AddThemeConstantOverride("separation", 5);
        countRow.AddChild(_roomIdentityPreviewRow);

        // 读条时间选项（新增）
        var timerRow = new HBoxContainer();
        timerRow.AddThemeConstantOverride("separation", 8);
        rulesBox.AddChild(timerRow);

        var timerLabel = new Label
        {
            Text = "读条时间",
            CustomMinimumSize = new Vector2(88, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        timerLabel.AddThemeColorOverride("font_color", new Color(0.9f, 0.86f, 0.75f));
        timerRow.AddChild(timerLabel);

        _timerEnableButton = new Button
        {
            Text = "开启读条",
            CustomMinimumSize = new Vector2(102, 34),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        _timerEnableButton.Pressed += () =>
        {
            _turnTimerEnabled = true;
            RefreshTurnTimerUi();
        };
        timerRow.AddChild(_timerEnableButton);

        _timerDisableButton = new Button
        {
            Text = "无读条（不限时）",
            CustomMinimumSize = new Vector2(146, 34),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        _timerDisableButton.Pressed += () =>
        {
            _turnTimerEnabled = false;
            RefreshTurnTimerUi();
        };
        timerRow.AddChild(_timerDisableButton);

        timerRow.AddChild(MakeHudDivider());

        _timerPresetButtons.Clear();
        foreach (var seconds in TurnTimerPresets)
        {
            var capturedSeconds = seconds;
            var presetBtn = new Button
            {
                Text = $"{seconds}秒",
                CustomMinimumSize = new Vector2(64, 34),
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            };
            presetBtn.Pressed += () =>
            {
                _turnTimerEnabled = true;
                _turnTimerSeconds = capturedSeconds;
                RefreshTurnTimerUi();
            };
            timerRow.AddChild(presetBtn);
            _timerPresetButtons[seconds] = presetBtn;
        }

        _timerHintLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _timerHintLabel.AddThemeFontSizeOverride("font_size", 13);
        _timerHintLabel.AddThemeColorOverride("font_color", new Color(0.72f, 0.78f, 0.82f));
        rulesBox.AddChild(_timerHintLabel);

        // 卡片 2：单机演练
        var localCard = BuildRoomSubCard(1f, expandVertical: false);
        rightCol.AddChild(localCard);

        var localBox = new VBoxContainer();
        localBox.AddThemeConstantOverride("separation", 8);
        localCard.AddChild(localBox);

        localBox.AddChild(BuildRoomSectionHeader("单机演练"));

        var localButton = new Button
        {
            Text = "单机开局（你 + 电脑·随机武将）",
            CustomMinimumSize = new Vector2(0, 44),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomPrimaryButton(localButton);
        localButton.Pressed += StartLocalGame;
        localBox.AddChild(localButton);

        // 卡片 3：局域网联机房间
        var netCard = BuildRoomSubCard(1f, expandVertical: true);
        rightCol.AddChild(netCard);

        var netBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        netBox.AddThemeConstantOverride("separation", 10);
        netCard.AddChild(netBox);

        netBox.AddChild(BuildRoomSectionHeader("联机房间（外网 / 局域网）"));

        // 外网 IP 信息栏：异步探测公网出口 IP，并保留本机局域网 IP 作为同局域网联机兜底。
        var lanIpCard = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var lanIpStyle = MakePanelStyle(
            new Color(0.025f, 0.07f, 0.06f, 0.94f),
            new Color(0.86f, 0.7f, 0.36f, 0.94f));
        lanIpStyle.ContentMarginLeft = 10;
        lanIpStyle.ContentMarginRight = 8;
        lanIpStyle.ContentMarginTop = 6;
        lanIpStyle.ContentMarginBottom = 6;
        lanIpStyle.CornerRadiusTopLeft = 6;
        lanIpStyle.CornerRadiusTopRight = 6;
        lanIpStyle.CornerRadiusBottomLeft = 6;
        lanIpStyle.CornerRadiusBottomRight = 6;
        lanIpCard.AddThemeStyleboxOverride("panel", lanIpStyle);
        netBox.AddChild(lanIpCard);

        var lanIpRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        lanIpRow.AddThemeConstantOverride("separation", 8);
        lanIpCard.AddChild(lanIpRow);

        var lanIpTextBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        lanIpTextBox.AddThemeConstantOverride("separation", 1);
        lanIpRow.AddChild(lanIpTextBox);

        _lanIpLabel = new Label
        {
            Text = "外网 IP：检测中…",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        _lanIpLabel.AddThemeFontSizeOverride("font_size", 14);
        _lanIpLabel.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.52f));
        _lanIpLabel.AddThemeConstantOverride("outline_size", 3);
        _lanIpLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.03f, 0.01f));
        lanIpTextBox.AddChild(_lanIpLabel);

        _lanIpAllLabel = new Label
        {
            Visible = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        _lanIpAllLabel.AddThemeFontSizeOverride("font_size", 11);
        _lanIpAllLabel.AddThemeColorOverride("font_color", new Color(0.62f, 0.94f, 0.72f));
        lanIpTextBox.AddChild(_lanIpAllLabel);
        RefreshLanIpDisplay();

        var fillLocalIpButton = new Button
        {
            Text = "填入外网IP",
            CustomMinimumSize = new Vector2(0, 32),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = "把房间地址的主机部分替换为检测到的外网 IP；外网联机需在路由器把房间端口转发到本机局域网 IP。",
        };
        StyleRoomSecondaryButton(fillLocalIpButton);
        fillLocalIpButton.AddThemeFontSizeOverride("font_size", 13);
        fillLocalIpButton.Pressed += () =>
        {
            var ip = GetShareIpv4();
            var usingPublic = !string.IsNullOrEmpty(_publicIpv4);
            var port = TryParsePort(_addressEdit.Text, out var currentPort) ? currentPort : 7777;
            _addressEdit.Text = $"{ip}:{port}";
            _menuStatusLabel.Text = usingPublic
                ? $"已填入外网地址：{ip}:{port}（外网联机需在路由器把 {port}/TCP 转发到本机 {_lanPrimaryIp}）"
                : $"外网 IP 尚未获取，已填入局域网地址：{ip}:{port}";
        };
        lanIpRow.AddChild(fillLocalIpButton);

        var copyAddressButton = new Button
        {
            Text = "复制联机地址",
            CustomMinimumSize = new Vector2(0, 32),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = "复制「外网 IP:端口」；同一局域网的玩家可改填局域网 IP:端口。外网加入需主机在路由器端口转发。",
        };
        StyleRoomSecondaryButton(copyAddressButton);
        copyAddressButton.AddThemeFontSizeOverride("font_size", 13);
        copyAddressButton.Pressed += () =>
        {
            var ip = GetShareIpv4();
            var port = _lobby?.Port ?? (TryParsePort(_addressEdit.Text, out var editPort) ? editPort : 7777);
            var address = $"{ip}:{port}";
            DisplayServer.ClipboardSet(address);
            _menuStatusLabel.Text =
                $"已复制联机地址：{address}（外网联机需端口转发；同一局域网可用 {_lanPrimaryIp}:{port}）。";
        };
        lanIpRow.AddChild(copyAddressButton);

        var refreshIpButton = new Button
        {
            Text = "刷新IP",
            CustomMinimumSize = new Vector2(0, 32),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = "重新检测外网 IP 与局域网 IP。",
        };
        StyleRoomSecondaryButton(refreshIpButton);
        refreshIpButton.AddThemeFontSizeOverride("font_size", 13);
        refreshIpButton.Pressed += () =>
        {
            RefreshLanIpDisplay(announceStatus: true);
        };
        lanIpRow.AddChild(refreshIpButton);

        var joinRow = new HBoxContainer();
        joinRow.AddThemeConstantOverride("separation", 8);
        netBox.AddChild(joinRow);

        var addressLabel = new Label
        {
            Text = "房间地址",
            CustomMinimumSize = new Vector2(78, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        addressLabel.AddThemeColorOverride("font_color", new Color(0.9f, 0.86f, 0.75f));
        joinRow.AddChild(addressLabel);

        _addressEdit = new LineEdit
        {
            Text = $"{GetShareIpv4()}:7777",
            PlaceholderText = "输入 主机外网IP或局域网IP:端口（例如 1.2.3.4:7777）",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(220, 36),
        };
        joinRow.AddChild(_addressEdit);

        _hostCreateButton = new Button
        {
            Text = "创建房间",
            CustomMinimumSize = new Vector2(106, 36),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomPrimaryButton(_hostCreateButton);
        _hostCreateButton.Pressed += OnCreateHostPressed;
        joinRow.AddChild(_hostCreateButton);

        _hostJoinButton = new Button
        {
            Text = "加入房间",
            CustomMinimumSize = new Vector2(106, 36),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomSecondaryButton(_hostJoinButton);
        _hostJoinButton.Pressed += OnJoinHostPressed;
        joinRow.AddChild(_hostJoinButton);

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 8);
        netBox.AddChild(actionRow);

        _startHostButton = new Button
        {
            Text = "开始联机对局",
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 40),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomPrimaryButton(_startHostButton);
        _startHostButton.Pressed += OnStartHostGamePressed;
        actionRow.AddChild(_startHostButton);

        _reconnectButton = new Button
        {
            Text = "重连上一局",
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 38),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomSecondaryButton(_reconnectButton);
        _reconnectButton.Pressed += OnReconnectPressed;
        actionRow.AddChild(_reconnectButton);

        // 席位预览（建房大厅时显示）
        _roomSeatsCard = new PanelContainer
        {
            Visible = false,
        };
        var seatsStyle = MakePanelStyle(
            new Color(0.02f, 0.032f, 0.044f, 0.85f),
            new Color(0.45f, 0.38f, 0.24f, 0.72f));
        seatsStyle.ContentMarginLeft = 10;
        seatsStyle.ContentMarginRight = 10;
        seatsStyle.ContentMarginTop = 8;
        seatsStyle.ContentMarginBottom = 8;
        _roomSeatsCard.AddThemeStyleboxOverride("panel", seatsStyle);
        netBox.AddChild(_roomSeatsCard);

        _roomSeatsBox = new VBoxContainer();
        _roomSeatsBox.AddThemeConstantOverride("separation", 4);
        _roomSeatsCard.AddChild(_roomSeatsBox);

        // 状态提示箱
        var statusCard = new PanelContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        var statusStyle = MakePanelStyle(
            new Color(0.02f, 0.03f, 0.042f, 0.78f),
            new Color(0.36f, 0.34f, 0.28f, 0.65f));
        statusStyle.ContentMarginLeft = 12;
        statusStyle.ContentMarginRight = 12;
        statusStyle.ContentMarginTop = 10;
        statusStyle.ContentMarginBottom = 10;
        statusCard.AddThemeStyleboxOverride("panel", statusStyle);
        netBox.AddChild(statusCard);

        _menuStatusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _menuStatusLabel.AddThemeFontSizeOverride("font_size", 14);
        _menuStatusLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.86f, 0.88f));
        statusCard.AddChild(_menuStatusLabel);

        RefreshRoomGeneralPreview();
        RefreshRoomIdentityPreview();
        RefreshTurnTimerUi();

        return panel;
    }

    // ---------------------------------------------------------------------
    // 外网 IP 探测 + 本机局域网 IPv4 兜底（创建房间时显示真实可分享地址）
    // ---------------------------------------------------------------------

    private static readonly HttpClient PublicIpHttpClient = CreatePublicIpHttpClient();
    private static readonly (string Url, bool Json)[] PublicIpEndpoints =
    [
        // 国内回显服务优先：直连、快速，不受浏览器系统代理出口影响；
        // 后续国际服务作为出国/国内服务不可用时的回退。
        ("https://myip.ipip.net/json", true),
        ("https://ip.3322.net", false),
        ("https://ipv4.ddnspod.com", false),
        ("https://api.ipify.org", false),
        ("https://ipv4.icanhazip.com", false),
        ("https://ifconfig.me/ip", false),
        ("https://ipinfo.io/ip", false),
    ];

    private static HttpClient CreatePublicIpHttpClient()
    {
        // 不走系统 HTTP 代理：要显示的是游戏对外 TCP 监听实际使用的公网出口 IP，
        // 而不是浏览器代理 / VPN 软件的 HTTP 代理出口。
        var handler = new HttpClientHandler { UseProxy = false };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SanguoshaDesktop/1.0");
        return client;
    }

    private static readonly string[] VirtualAdapterNameHints =
    [
        "Loopback",
        "WSL",
        "Hyper-V",
        "vEthernet",
        "VirtualBox",
        "VMware",
        "Virtual",
        "TAP-Windows",
        "WireGuard",
        "Tailscale",
        "ZeroTier",
        "Docker",
        "VPN",
    ];

    /// <summary>
    /// 检测本机可用的局域网 IPv4 地址：优先拥有 IPv4 网关的物理无线 / 以太网卡，
    /// 明显虚拟或隧道类描述的网卡降级为次选；网卡枚举无结果时用 UDP 路由探测兜底；
    /// 完全离线时回退 ["127.0.0.1"]。返回结果已按优先级排序并去重。
    /// </summary>
    public static IReadOnlyList<string> DetectLocalLanIpv4Addresses()
    {
        var candidates = new List<(string Address, int Rank, int Order)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var order = 0;

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (nic.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }

                    if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    {
                        continue;
                    }

                    var properties = nic.GetIPProperties();
                    var hasIpv4Gateway = properties.GatewayAddresses.Any(gateway =>
                        gateway.Address.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(gateway.Address)
                        && !gateway.Address.Equals(IPAddress.Any));

                    var identity = $"{nic.Name} {nic.Description}";
                    var isVirtual = VirtualAdapterNameHints.Any(hint =>
                        identity.Contains(hint, StringComparison.OrdinalIgnoreCase));
                    var isPreferredPhysicalType = nic.NetworkInterfaceType
                        is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet;

                    var rank = 0;
                    if (isVirtual)
                    {
                        rank += 200; // 明显虚拟 / 隧道类描述：排在物理网卡之后作为次选
                    }
                    else if (!isPreferredPhysicalType)
                    {
                        rank += 20; // 其他物理类型（如 PPP、蜂窝网卡）次于标准无线 / 以太网
                    }

                    if (!hasIpv4Gateway)
                    {
                        rank += 10; // 同级别内有 IPv4 默认网关的网卡优先
                    }

                    foreach (var unicast in properties.UnicastAddresses)
                    {
                        var address = unicast.Address;
                        if (address.AddressFamily != AddressFamily.InterNetwork)
                        {
                            continue;
                        }

                        var text = address.ToString();
                        if (IsLoopbackOrApipa(text))
                        {
                            continue;
                        }

                        if (seen.Add(text))
                        {
                            candidates.Add((text, rank, order++));
                        }
                    }
                }
                catch (Exception)
                {
                    // 个别网卡可能在枚举期间失效或权限不足，跳过并继续检测其余网卡。
                }
            }
        }
        catch (Exception)
        {
            // 平台不支持网络接口枚举时静默走 UDP 兜底。
        }

        if (candidates.Count == 0)
        {
            // 兜底：借助 UDP 路由选择探测本机出站网卡地址；UDP Connect 不发送数据，离线时静默失败。
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect("8.8.8.8", 65530);
                if (socket.LocalEndPoint is IPEndPoint localEndPoint &&
                    localEndPoint.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    var text = localEndPoint.Address.ToString();
                    if (!IsLoopbackOrApipa(text) && seen.Add(text))
                    {
                        candidates.Add((text, 0, order++));
                    }
                }
            }
            catch (Exception)
            {
                // 离线或网络不可达：忽略并回退到 127.0.0.1。
            }
        }

        if (candidates.Count == 0)
        {
            return new[] { "127.0.0.1" };
        }

        return candidates
            .OrderBy(candidate => candidate.Rank)
            .ThenBy(candidate => candidate.Order)
            .Select(candidate => candidate.Address)
            .ToList();
    }

    private static bool IsLoopbackOrApipa(string ipv4)
    {
        return ipv4.StartsWith("127.", StringComparison.Ordinal)
            || ipv4.StartsWith("169.254.", StringComparison.Ordinal)
            || ipv4 == "0.0.0.0";
    }

    /// <summary>返回优先级最高的本机局域网 IPv4；完全离线时为 127.0.0.1。</summary>
    public static string GetPrimaryLanIpv4()
    {
        var addresses = DetectLocalLanIpv4Addresses();
        return addresses.Count > 0 ? addresses[0] : "127.0.0.1";
    }

    /// <summary>优先返回已探测到的外网 IPv4；未获取/获取失败时回退到本机局域网 IPv4。</summary>
    internal string GetShareIpv4() =>
        !string.IsNullOrEmpty(_publicIpv4) ? _publicIpv4 : GetPrimaryLanIpv4();

    /// <summary>可分享的联机地址（外网 IP:端口，失败时局域网 IP:端口），供建房成功文案等调用。</summary>
    internal string FormatHostShareAddress(int port)
    {
        return $"{GetShareIpv4()}:{port}";
    }

    /// <summary>刷新创建房间面板中的 IP 展示：同步更新局域网 IP 兜底，异步探测外网出口 IP。</summary>
    private void RefreshLanIpDisplay(bool announceStatus = false)
    {
        var previousShareIp = GetShareIpv4();
        var addresses = DetectLocalLanIpv4Addresses();
        var primary = addresses.Count > 0 ? addresses[0] : "127.0.0.1";
        _lanPrimaryIp = primary;
        _publicIpv4 = null;
        _publicIpLocation = null;
        _publicIpLoading = true;
        _publicIpFailed = false;
        var generation = ++_publicIpFetchGeneration;
        UpdateLanIpLabels(addresses, primary);
        UpdatePublicIpLabel();
        if (announceStatus && _menuStatusLabel is not null && IsInstanceValid(_menuStatusLabel))
        {
            _menuStatusLabel.Text = "正在刷新外网 IP…";
        }

        _ = Task.Run(async () =>
        {
            var result = await FetchPublicIpv4Async().ConfigureAwait(false);
            Callable.From(() => ApplyPublicIpResult(result, previousShareIp, generation, announceStatus))
                .CallDeferred();
        });
    }

    private void UpdateLanIpLabels(IReadOnlyList<string> addresses, string primary)
    {
        if (_lanIpAllLabel is null || !IsInstanceValid(_lanIpAllLabel))
        {
            return;
        }

        if (primary == "127.0.0.1")
        {
            _lanIpAllLabel.Text = "局域网 IP：未检测到可用网卡";
        }
        else
        {
            _lanIpAllLabel.Text = addresses.Count > 1
                ? $"局域网 IP：{string.Join(" / ", addresses)}"
                : $"局域网 IP：{primary}";
        }

        _lanIpAllLabel.Visible = true;
        _lanIpAllLabel.TooltipText = "同一局域网内的玩家可直接用这个 IP 联机；外网玩家需要主机在路由器端口转发到该局域网 IP。";
    }

    private void UpdatePublicIpLabel()
    {
        if (_lanIpLabel is null || !IsInstanceValid(_lanIpLabel))
        {
            return;
        }

        var localText = _lanPrimaryIp == "127.0.0.1" ? "未检测到局域网网卡" : $"局域网 IP：{_lanPrimaryIp}";
        if (_publicIpLoading)
        {
            _lanIpLabel.Text = "外网 IP：检测中…";
            _lanIpLabel.TooltipText = $"{localText}\n正在通过公共 IP 回显服务检测外网出口…";
            return;
        }

        if (_publicIpFailed || string.IsNullOrEmpty(_publicIpv4))
        {
            _lanIpLabel.Text = "外网 IP：获取失败（暂用局域网）";
            _lanIpLabel.TooltipText = $"{localText}\n外网 IP 回显服务不可用；局域网联机不受影响。点击「刷新IP」可重试。";
            return;
        }

        var location = string.IsNullOrWhiteSpace(_publicIpLocation) ? string.Empty : $"（{_publicIpLocation}）";
        _lanIpLabel.Text = $"外网 IP：{_publicIpv4}";
        _lanIpLabel.TooltipText =
            $"外网 IP：{_publicIpv4}{location}\n{localText}\n" +
            "外网玩家加入前，需要在路由器把房间端口（默认 7777/TCP）转发到本机局域网 IP。";
    }

    private void ApplyPublicIpResult(
        (string? Address, string? Location) result,
        string previousShareIp,
        int generation,
        bool announceStatus)
    {
        if (!IsInsideTree() || generation != _publicIpFetchGeneration)
        {
            return;
        }

        _publicIpLoading = false;
        _publicIpv4 = result.Address;
        _publicIpLocation = result.Location;
        _publicIpFailed = string.IsNullOrEmpty(_publicIpv4);
        UpdatePublicIpLabel();

        if (_mode == UiMode.Menu &&
            _addressEdit is not null &&
            IsInstanceValid(_addressEdit) &&
            TryParseAddress(_addressEdit.Text, out var host, out var port) &&
            host == previousShareIp)
        {
            var replacement = _publicIpv4 ?? _lanPrimaryIp;
            if (!string.IsNullOrEmpty(replacement) && replacement != host)
            {
                _addressEdit.Text = $"{replacement}:{port}";
            }
        }

        if (announceStatus && _menuStatusLabel is not null && IsInstanceValid(_menuStatusLabel))
        {
            var local = _lanPrimaryIp == "127.0.0.1" ? "未检测到局域网网卡" : $"局域网 IP：{_lanPrimaryIp}";
            _menuStatusLabel.Text = _publicIpv4 is not null
                ? $"已刷新外网 IP：{_publicIpv4}{(_publicIpLocation is { Length: > 0 } ? $"（{_publicIpLocation}）" : string.Empty)}"
                : $"外网 IP 获取失败，已回退 {local}";
        }
    }

    private static async Task<(string? Address, string? Location)> FetchPublicIpv4Async()
    {
        using var overall = new CancellationTokenSource(TimeSpan.FromSeconds(9));
        foreach (var (url, json) in PublicIpEndpoints)
        {
            try
            {
                using var perRequest = CancellationTokenSource.CreateLinkedTokenSource(overall.Token);
                perRequest.CancelAfter(TimeSpan.FromMilliseconds(2600));
                using var response = await PublicIpHttpClient
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, perRequest.Token)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    continue;
                }

                var body = await response.Content.ReadAsStringAsync(perRequest.Token).ConfigureAwait(false);
                var parsed = ParsePublicIpResponse(body, json);
                if (!string.IsNullOrEmpty(parsed.Address) && !IsPrivateOrReservedIpv4(parsed.Address))
                {
                    return parsed;
                }
            }
            catch (Exception)
            {
                // 单个回显服务超时/不可达就尝试下一个；全部失败时回退局域网 IP。
            }
        }

        return (null, null);
    }

    private static (string? Address, string? Location) ParsePublicIpResponse(string body, bool json)
    {
        if (json)
        {
            var ipMatch = Regex.Match(body, @"""ip""\s*:\s*""(?<ip>[^""]+)""");
            var locMatch = Regex.Match(body, @"""location""\s*:\s*\[(?<loc>[^\]]*)\]");
            string? location = null;
            if (locMatch.Success)
            {
                location = string.Join(
                    " ",
                    Regex.Matches(locMatch.Groups["loc"].Value, @"""([^""]*)""")
                        .Select(match => match.Groups[1].Value)
                        .Where(part => !string.IsNullOrWhiteSpace(part)));
            }

            return (
                ipMatch.Success ? ipMatch.Groups["ip"].Value.Trim() : null,
                string.IsNullOrEmpty(location) ? null : location);
        }

        var trimmed = body.Trim();
        if (trimmed.Length <= 64 &&
            IPAddress.TryParse(trimmed, out var direct) &&
            direct.AddressFamily == AddressFamily.InterNetwork)
        {
            return (trimmed, null);
        }

        if (body.Length <= 400)
        {
            var match = Regex.Match(body, @"\b(?:\d{1,3}\.){3}\d{1,3}\b");
            if (match.Success)
            {
                return (match.Value, null);
            }
        }

        return (null, null);
    }

    private static bool IsPrivateOrReservedIpv4(string ipv4)
    {
        if (!IPAddress.TryParse(ipv4, out var address) ||
            address.AddressFamily != AddressFamily.InterNetwork)
        {
            return true;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] == 0 ||
               bytes[0] == 10 ||
               bytes[0] == 127 ||
               (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) ||
               (bytes[0] == 169 && bytes[1] == 254) ||
               (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168) ||
               bytes[0] >= 224;
    }

    private static PanelContainer BuildRoomSubCard(float stretchRatio, bool expandVertical = true)
    {
        var card = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = expandVertical ? Control.SizeFlags.ExpandFill : Control.SizeFlags.ShrinkBegin,
            SizeFlagsStretchRatio = stretchRatio,
        };
        var style = MakePanelStyle(
            new Color(0.045f, 0.068f, 0.09f, 0.86f),
            new Color(0.48f, 0.4f, 0.24f, 0.78f));
        style.ContentMarginLeft = 14;
        style.ContentMarginRight = 14;
        style.ContentMarginTop = 12;
        style.ContentMarginBottom = 12;
        style.CornerRadiusTopLeft = 9;
        style.CornerRadiusTopRight = 9;
        style.CornerRadiusBottomLeft = 9;
        style.CornerRadiusBottomRight = 9;
        card.AddThemeStyleboxOverride("panel", style);
        return card;
    }

    private static Control BuildRoomSectionHeader(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 16);
        label.AddThemeColorOverride("font_color", new Color(0.95f, 0.84f, 0.56f));
        return label;
    }

    private static void StyleRoomPrimaryButton(Button button)
    {
        var normal = MakePanelStyle(
            new Color(0.56f, 0.37f, 0.1f, 0.96f),
            new Color(0.96f, 0.8f, 0.42f, 0.96f));
        normal.ContentMarginLeft = 14;
        normal.ContentMarginRight = 14;
        normal.ContentMarginTop = 6;
        normal.ContentMarginBottom = 6;
        normal.CornerRadiusTopLeft = 6;
        normal.CornerRadiusTopRight = 6;
        normal.CornerRadiusBottomLeft = 6;
        normal.CornerRadiusBottomRight = 6;
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(0.68f, 0.46f, 0.14f, 1f);
        hover.BorderColor = new Color(1f, 0.9f, 0.56f, 1f);
        var disabled = MakePanelStyle(
            new Color(0.16f, 0.17f, 0.19f, 0.72f),
            new Color(0.35f, 0.34f, 0.3f, 0.65f));
        disabled.ContentMarginLeft = 14;
        disabled.ContentMarginRight = 14;
        disabled.ContentMarginTop = 6;
        disabled.ContentMarginBottom = 6;
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", hover);
        button.AddThemeStyleboxOverride("disabled", disabled);
        button.AddThemeFontSizeOverride("font_size", 16);
        button.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.84f));
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_disabled_color", new Color(0.56f, 0.56f, 0.56f));
    }

    private static void StyleRoomSecondaryButton(Button button)
    {
        var normal = MakePanelStyle(
            new Color(0.1f, 0.15f, 0.21f, 0.92f),
            new Color(0.52f, 0.46f, 0.32f, 0.82f));
        normal.ContentMarginLeft = 12;
        normal.ContentMarginRight = 12;
        normal.ContentMarginTop = 5;
        normal.ContentMarginBottom = 5;
        normal.CornerRadiusTopLeft = 6;
        normal.CornerRadiusTopRight = 6;
        normal.CornerRadiusBottomLeft = 6;
        normal.CornerRadiusBottomRight = 6;
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(0.16f, 0.24f, 0.32f, 0.98f);
        hover.BorderColor = new Color(0.92f, 0.78f, 0.44f, 0.96f);
        var disabled = MakePanelStyle(
            new Color(0.09f, 0.1f, 0.12f, 0.65f),
            new Color(0.3f, 0.3f, 0.3f, 0.55f));
        disabled.ContentMarginLeft = 12;
        disabled.ContentMarginRight = 12;
        disabled.ContentMarginTop = 5;
        disabled.ContentMarginBottom = 5;
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", hover);
        button.AddThemeStyleboxOverride("disabled", disabled);
        button.AddThemeFontSizeOverride("font_size", 14);
        button.AddThemeColorOverride("font_color", new Color(0.92f, 0.9f, 0.84f));
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_disabled_color", new Color(0.52f, 0.52f, 0.52f));
    }

    private static void StyleRoomToggleButton(Button button, bool active, bool enabled)
    {
        button.Disabled = !enabled;
        if (active && enabled)
        {
            StyleRoomPrimaryButton(button);
            button.AddThemeFontSizeOverride("font_size", 14);
        }
        else
        {
            StyleRoomSecondaryButton(button);
        }
    }

    private void RefreshRoomGeneralPreview()
    {
        if (_roomGeneralPreviewBox is null || !IsInstanceValid(_roomGeneralPreviewBox))
        {
            return;
        }

        ClearChildren(_roomGeneralPreviewBox);
        if (!GeneralCatalog.TryGet(_selectedGeneralId, out var general) || general is null)
        {
            return;
        }

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 12);
        _roomGeneralPreviewBox.AddChild(topRow);

        var portraitFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(106, 128),
        };
        var (_, kBorder, _) = KingdomColors(general.Kingdom);
        var frameStyle = MakePanelStyle(new Color(0.03f, 0.04f, 0.05f, 0.95f), kBorder);
        frameStyle.ContentMarginLeft = 3;
        frameStyle.ContentMarginRight = 3;
        frameStyle.ContentMarginTop = 3;
        frameStyle.ContentMarginBottom = 3;
        portraitFrame.AddThemeStyleboxOverride("panel", frameStyle);
        topRow.AddChild(portraitFrame);

        var portrait = GetPortrait(general.Id);
        if (portrait is not null)
        {
            portraitFrame.AddChild(new TextureRect
            {
                Texture = portrait,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                CustomMinimumSize = new Vector2(100, 122),
            });
        }

        var infoCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        infoCol.AddThemeConstantOverride("separation", 6);
        topRow.AddChild(infoCol);

        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 8);
        infoCol.AddChild(nameRow);
        nameRow.AddChild(BuildKingdomSeal(general.Kingdom, large: true));

        var nameLabel = new Label
        {
            Text = general.Name,
            VerticalAlignment = VerticalAlignment.Center,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 22);
        nameLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.92f, 0.74f));
        nameRow.AddChild(nameLabel);

        var packName = GeneralPreviewData.PackName(general.Pack);
        var metaLabel = new Label
        {
            Text = $"体力上限：{general.MaxHp}  ·  扩展包：{(string.IsNullOrEmpty(packName) ? "经典" : packName)}",
        };
        metaLabel.AddThemeFontSizeOverride("font_size", 13);
        metaLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.8f, 0.84f));
        infoCol.AddChild(metaLabel);

        // 勾玉展示
        if (_magatamaFull is not null)
        {
            var hpRow = new HBoxContainer();
            hpRow.AddThemeConstantOverride("separation", 3);
            for (var i = 0; i < general.MaxHp; i++)
            {
                hpRow.AddChild(new TextureRect
                {
                    Texture = _magatamaFull,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    CustomMinimumSize = new Vector2(18, 18),
                });
            }

            infoCol.AddChild(hpRow);
        }

        // 技能列表（可滚动，防止多技能溢出）
        var skillsScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 140),
        };
        _roomGeneralPreviewBox.AddChild(skillsScroll);

        var skillsBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        skillsBox.AddThemeConstantOverride("separation", 6);
        skillsScroll.AddChild(skillsBox);

        foreach (var skill in general.Skills)
        {
            var skillPanel = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            var skillStyle = MakePanelStyle(
                new Color(0.025f, 0.04f, 0.055f, 0.82f),
                new Color(0.38f, 0.34f, 0.24f, 0.65f));
            skillStyle.ContentMarginLeft = 10;
            skillStyle.ContentMarginRight = 10;
            skillStyle.ContentMarginTop = 6;
            skillStyle.ContentMarginBottom = 6;
            skillPanel.AddThemeStyleboxOverride("panel", skillStyle);

            var skillLabel = new Label
            {
                Text = $"【{skill}】{GeneralPreviewData.Describe(skill)}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            skillLabel.AddThemeFontSizeOverride("font_size", 13);
            skillLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.88f, 0.84f));
            skillPanel.AddChild(skillLabel);
            skillsBox.AddChild(skillPanel);
        }
    }

    private void RefreshRoomIdentityPreview()
    {
        if (_roomIdentityPreviewRow is null || !IsInstanceValid(_roomIdentityPreviewRow))
        {
            return;
        }

        ClearChildren(_roomIdentityPreviewRow);
        var (lord, loyal, rebel, renegade) = _playerCount >= 8 ? (1, 2, 4, 1) : (1, 1, 2, 1);
        _roomIdentityPreviewRow.AddChild(BuildIdentityCountChip(Identity.Lord, lord));
        _roomIdentityPreviewRow.AddChild(BuildIdentityCountChip(Identity.Loyalist, loyal));
        _roomIdentityPreviewRow.AddChild(BuildIdentityCountChip(Identity.Rebel, rebel));
        _roomIdentityPreviewRow.AddChild(BuildIdentityCountChip(Identity.Renegade, renegade));
    }

    private void RefreshTurnTimerUi()
    {
        if (_timerEnableButton is null || !IsInstanceValid(_timerEnableButton))
        {
            return;
        }

        var canEdit = _mode == UiMode.Menu;
        StyleRoomToggleButton(_timerEnableButton, _turnTimerEnabled, canEdit);
        StyleRoomToggleButton(_timerDisableButton, !_turnTimerEnabled, canEdit);
        foreach (var (seconds, btn) in _timerPresetButtons)
        {
            StyleRoomToggleButton(btn, _turnTimerEnabled && _turnTimerSeconds == seconds, canEdit && _turnTimerEnabled);
        }

        _timerHintLabel.Text = _turnTimerEnabled
            ? $"已开启 {_turnTimerSeconds} 秒读条：每次出牌或响应限时 {_turnTimerSeconds} 秒，超时将自动结束出牌或放弃可选响应（联机时同步至所有加入玩家）。"
            : "已关闭读条（不限时）：出牌与响应无时间限制，适合休闲思考与教学体验。";
    }

    private void RefreshRoomSeatsPreview()
    {
        if (_roomSeatsCard is null || !IsInstanceValid(_roomSeatsCard))
        {
            return;
        }

        var showSeats = _mode == UiMode.HostLobby && _lobby is not null;
        _roomSeatsCard.Visible = showSeats;
        if (!showSeats)
        {
            return;
        }

        ClearChildren(_roomSeatsBox);
        var hostGeneralName = GeneralCatalog.TryGet(_selectedGeneralId, out var g) && g is not null
            ? g.Name
            : _selectedGeneralId;
        var header = new Label
        {
            Text = $"房间席位（{_lobbyNames.Count + 1}/{_playerCount} 人类 · 读条：{(ConfiguredTurnTimerSeconds > 0 ? $"{ConfiguredTurnTimerSeconds}秒" : "不限时")}）",
        };
        header.AddThemeFontSizeOverride("font_size", 13);
        header.AddThemeColorOverride("font_color", new Color(0.95f, 0.84f, 0.56f));
        _roomSeatsBox.AddChild(header);

        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 4);
        _roomSeatsBox.AddChild(flow);

        flow.AddChild(BuildSeatPreviewChip($"1号 房主·{hostGeneralName}", occupied: true));
        for (var seat = 1; seat < _playerCount; seat++)
        {
            var joined = seat - 1 < _lobbyNames.Count;
            var text = joined
                ? $"{seat + 1}号 {_lobbyNames[seat - 1]}"
                : $"{seat + 1}号 空位（开局电脑随机补齐）";
            flow.AddChild(BuildSeatPreviewChip(text, occupied: joined));
        }
    }

    private static Control BuildSeatPreviewChip(string text, bool occupied)
    {
        var chip = new PanelContainer();
        var style = MakePanelStyle(
            occupied ? new Color(0.12f, 0.28f, 0.2f, 0.9f) : new Color(0.08f, 0.1f, 0.13f, 0.78f),
            occupied ? new Color(0.45f, 0.82f, 0.56f, 0.85f) : new Color(0.36f, 0.36f, 0.36f, 0.65f));
        style.ContentMarginLeft = 8;
        style.ContentMarginRight = 8;
        style.ContentMarginTop = 2;
        style.ContentMarginBottom = 2;
        chip.AddThemeStyleboxOverride("panel", style);

        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 12);
        label.AddThemeColorOverride(
            "font_color",
            occupied ? new Color(0.9f, 1f, 0.92f) : new Color(0.68f, 0.7f, 0.74f));
        chip.AddChild(label);
        return chip;
    }

    // ---------------------------------------------------------------------
    // 对局内读条进度条与超时自动处理
    // ---------------------------------------------------------------------

    private PanelContainer BuildTurnTimerBar()
    {
        var panel = new PanelContainer
        {
            Position = new Vector2(272, 524),
            Size = new Vector2(952, 22),
            Visible = false,
            ZIndex = 12,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var style = MakePanelStyle(
            new Color(0.025f, 0.04f, 0.05f, 0.92f),
            new Color(0.75f, 0.6f, 0.3f, 0.9f));
        style.ContentMarginLeft = 8;
        style.ContentMarginRight = 8;
        style.ContentMarginTop = 2;
        style.ContentMarginBottom = 2;
        style.CornerRadiusTopLeft = 6;
        style.CornerRadiusTopRight = 6;
        style.CornerRadiusBottomLeft = 6;
        style.CornerRadiusBottomRight = 6;
        panel.AddThemeStyleboxOverride("panel", style);

        var row = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        row.AddThemeConstantOverride("separation", 10);
        panel.AddChild(row);

        var track = new Control
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        row.AddChild(track);

        var trackBg = new ColorRect
        {
            Color = new Color(0.12f, 0.14f, 0.17f, 0.85f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        trackBg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        track.AddChild(trackBg);

        _turnTimerFill = new ColorRect
        {
            Color = new Color(0.92f, 0.72f, 0.24f, 0.95f),
            AnchorLeft = 0f,
            AnchorTop = 0.15f,
            AnchorRight = 1f,
            AnchorBottom = 0.85f,
            OffsetLeft = 0,
            OffsetTop = 0,
            OffsetRight = 0,
            OffsetBottom = 0,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        track.AddChild(_turnTimerFill);

        _turnTimerTextLabel = new Label
        {
            Text = "15s",
            CustomMinimumSize = new Vector2(76, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _turnTimerTextLabel.AddThemeFontSizeOverride("font_size", 12);
        _turnTimerTextLabel.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.68f));
        row.AddChild(_turnTimerTextLabel);

        _turnTimerBarPanel = panel;
        return panel;
    }

    private void BeginDecisionTimer(DecisionRequest request)
    {
        if (_activeTurnTimerSeconds <= 0)
        {
            ClearDecisionTimer();
            return;
        }

        _timedDecisionRequest = request;
        _decisionRemainingSeconds = _activeTurnTimerSeconds;
        UpdateTurnTimerBarVisuals();
        UpdateTopTimerChip();
    }

    private void ClearDecisionTimer()
    {
        _timedDecisionRequest = null;
        _decisionRemainingSeconds = 0;
        if (_turnTimerBarPanel is not null && IsInstanceValid(_turnTimerBarPanel))
        {
            _turnTimerBarPanel.Visible = false;
        }

        UpdateTopTimerChip();
    }

    private void TickDecisionTimer(double delta)
    {
        if (_activeTurnTimerSeconds <= 0 ||
            _pendingRequest is null ||
            _pendingDecision is null)
        {
            if (_timedDecisionRequest is not null)
            {
                ClearDecisionTimer();
            }

            return;
        }

        if (!ReferenceEquals(_timedDecisionRequest, _pendingRequest))
        {
            BeginDecisionTimer(_pendingRequest);
            return;
        }

        _decisionRemainingSeconds -= delta;
        if (_decisionRemainingSeconds <= 0)
        {
            var timedOutRequest = _pendingRequest;
            ClearDecisionTimer();
            ResolveDecision(BuildTimeoutDecision(timedOutRequest));
            return;
        }

        UpdateTurnTimerBarVisuals();
        UpdateTopTimerChip();
    }

    private void UpdateTurnTimerBarVisuals()
    {
        if (_turnTimerBarPanel is null || !IsInstanceValid(_turnTimerBarPanel))
        {
            return;
        }

        var active = _activeTurnTimerSeconds > 0 && _pendingRequest is not null && _timedDecisionRequest is not null;
        _turnTimerBarPanel.Visible = active;
        if (!active)
        {
            return;
        }

        var ratio = Math.Clamp((float)(_decisionRemainingSeconds / _activeTurnTimerSeconds), 0f, 1f);
        _turnTimerFill.AnchorRight = ratio;

        if (_decisionRemainingSeconds <= 5.0)
        {
            _turnTimerFill.Color = new Color(0.95f, 0.28f, 0.22f, 0.98f);
            _turnTimerTextLabel.AddThemeColorOverride("font_color", new Color(1f, 0.52f, 0.44f));
        }
        else if (ratio <= 0.45f)
        {
            _turnTimerFill.Color = new Color(0.96f, 0.6f, 0.18f, 0.96f);
            _turnTimerTextLabel.AddThemeColorOverride("font_color", new Color(1f, 0.84f, 0.46f));
        }
        else
        {
            _turnTimerFill.Color = new Color(0.9f, 0.74f, 0.28f, 0.95f);
            _turnTimerTextLabel.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.72f));
        }

        var displaySec = Math.Max(0, (int)Math.Ceiling(_decisionRemainingSeconds));
        _turnTimerTextLabel.Text = $"剩余 {displaySec}s";
    }

    /// <summary>
    /// 读条超时时的安全默认决策：出牌阶段自动结束出牌，可选响应自动取消，必选弃牌自动选取前 MinCount 张。
    /// </summary>
    internal static PlayerDecision BuildTimeoutDecision(DecisionRequest request)
    {
        switch (request)
        {
            case PlayPhaseRequest play:
            {
                var end = play.Options.FirstOrDefault(option => option.Kind == PlayOptionKind.EndPhase)
                    ?? play.Options[0];
                return PlayerDecision.Option(end.Id);
            }

            case ChooseCardsRequest choose:
            {
                if (choose.AllowCancel && choose.MinCount == 0)
                {
                    return PlayerDecision.Cancel();
                }

                var picked = choose.CandidateCardIds.Take(Math.Max(0, choose.MinCount)).ToArray();
                return PlayerDecision.Cards(picked);
            }

            case ChooseOptionRequest option:
            {
                // 手气卡 / 换牌类询问超时时，优先安全保留当前手牌，避免超时误换牌。
                if (option.Options.Any(candidate => candidate.Id == "keep_hand"))
                {
                    return PlayerDecision.Option("keep_hand");
                }

                if (option.AllowCancel)
                {
                    var decline = option.Options.FirstOrDefault(candidate =>
                        candidate.Id is "no" or "cancel" or "skip");
                    return decline is not null
                        ? PlayerDecision.Option(decline.Id)
                        : PlayerDecision.Cancel();
                }

                if (option.Options.Count == 0)
                {
                    return PlayerDecision.Cancel();
                }

                var fallback = option.Options.FirstOrDefault(candidate =>
                    candidate.Id is "no" or "cancel" or "skip") ?? option.Options[0];
                return PlayerDecision.Option(fallback.Id);
            }

            case ChooseTargetCardRequest targetCard:
            {
                return targetCard.Options.Count > 0
                    ? PlayerDecision.Option(targetCard.Options[0].Id)
                    : PlayerDecision.Cancel();
            }

            default:
                return PlayerDecision.Cancel();
        }
    }
}
