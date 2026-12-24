using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Sanguosha.Core.Generals;

namespace Sanguosha.Game;

/// <summary>
/// 三国杀OL风格「武将图鉴 / 武将预览」独立页面：
/// 支持按势力、扩展包、关键字筛选全部武将，查看完整立绘、勾玉、技能与觉醒派生技，
/// 试听技能台词，以及一键设为当前出战武将。
/// </summary>
public partial class Main
{
    private bool _showGeneralGallery;
    private PanelContainer _generalGalleryPanel = null!;
    private Button _galleryButton = null!;

    // 筛选状态
    private Kingdom? _galleryKingdomFilter;
    private GeneralPack? _galleryPackFilter;
    private string _gallerySearchText = string.Empty;
    private string _gallerySelectedId = "sunquan";
    private List<GeneralDefinition> _galleryFiltered = [];

    // 页面控件引用
    private Label _galleryCountLabel = null!;
    private LineEdit _gallerySearchEdit = null!;
    private Button _galleryBackButton = null!;
    private readonly Dictionary<string, Button> _galleryKingdomButtons = [];
    private readonly Dictionary<string, Button> _galleryPackButtons = [];
    private HFlowContainer _galleryGrid = null!;
    private ScrollContainer _galleryGridScroll = null!;
    private VBoxContainer _galleryDetailBox = null!;

    private PanelContainer BuildGeneralGalleryPanel()
    {
        var panel = new PanelContainer
        {
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        var panelStyle = MakePanelStyle(
            new Color(0.03f, 0.048f, 0.064f, 0.93f),
            new Color(0.58f, 0.47f, 0.26f, 0.9f));
        panelStyle.ContentMarginLeft = 20;
        panelStyle.ContentMarginRight = 20;
        panelStyle.ContentMarginTop = 14;
        panelStyle.ContentMarginBottom = 14;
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
        outerBox.AddThemeConstantOverride("separation", 10);
        panel.AddChild(outerBox);

        // 顶部标题与搜索行
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        outerBox.AddChild(headerRow);

        var title = new Label
        {
            Text = "武将图鉴 · 军争全武将预览",
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 23);
        title.AddThemeColorOverride("font_color", new Color(0.96f, 0.85f, 0.56f));
        title.AddThemeConstantOverride("outline_size", 3);
        title.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.01f));
        headerRow.AddChild(title);

        _galleryCountLabel = new Label
        {
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _galleryCountLabel.AddThemeFontSizeOverride("font_size", 14);
        _galleryCountLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.82f, 0.86f));
        headerRow.AddChild(_galleryCountLabel);

        _gallerySearchEdit = new LineEdit
        {
            PlaceholderText = "搜索武将名 / 技能名 / 效果关键字...",
            ClearButtonEnabled = true,
            CustomMinimumSize = new Vector2(280, 34),
        };
        StyleGallerySearchEdit(_gallerySearchEdit);
        _gallerySearchEdit.TextChanged += text =>
        {
            _gallerySearchText = text.Trim();
            RefreshGeneralGallery();
        };
        headerRow.AddChild(_gallerySearchEdit);

        var resetButton = new Button
        {
            Text = "重置筛选",
            CustomMinimumSize = new Vector2(92, 34),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomSecondaryButton(resetButton);
        resetButton.Pressed += ResetGeneralGalleryFilters;
        headerRow.AddChild(resetButton);

        _galleryBackButton = new Button
        {
            Text = "返回大厅",
            CustomMinimumSize = new Vector2(106, 34),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        StyleRoomPrimaryButton(_galleryBackButton);
        _galleryBackButton.AddThemeFontSizeOverride("font_size", 14);
        _galleryBackButton.Pressed += CloseGeneralGallery;
        headerRow.AddChild(_galleryBackButton);

        // 筛选条：势力 + 扩展包
        var filterCard = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var filterStyle = MakePanelStyle(
            new Color(0.042f, 0.064f, 0.086f, 0.88f),
            new Color(0.45f, 0.38f, 0.24f, 0.72f));
        filterStyle.ContentMarginLeft = 12;
        filterStyle.ContentMarginRight = 12;
        filterStyle.ContentMarginTop = 8;
        filterStyle.ContentMarginBottom = 8;
        filterStyle.CornerRadiusTopLeft = 8;
        filterStyle.CornerRadiusTopRight = 8;
        filterStyle.CornerRadiusBottomLeft = 8;
        filterStyle.CornerRadiusBottomRight = 8;
        filterCard.AddThemeStyleboxOverride("panel", filterStyle);
        outerBox.AddChild(filterCard);

        var filterRows = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        filterRows.AddThemeConstantOverride("separation", 18);
        filterCard.AddChild(filterRows);

        // 势力筛选
        var kingdomRow = new HBoxContainer();
        kingdomRow.AddThemeConstantOverride("separation", 6);
        filterRows.AddChild(kingdomRow);

        var kingdomTitle = new Label
        {
            Text = "势力",
            VerticalAlignment = VerticalAlignment.Center,
        };
        kingdomTitle.AddThemeFontSizeOverride("font_size", 13);
        kingdomTitle.AddThemeColorOverride("font_color", new Color(0.92f, 0.84f, 0.62f));
        kingdomRow.AddChild(kingdomTitle);

        AddGalleryKingdomFilterButton(kingdomRow, "all", $"全部({GeneralCatalog.All.Count})", null);
        foreach (var kingdom in new[] { Kingdom.Wei, Kingdom.Shu, Kingdom.Wu, Kingdom.Qun, Kingdom.God })
        {
            var count = GeneralCatalog.All.Count(g => g.Kingdom == kingdom);
            AddGalleryKingdomFilterButton(
                kingdomRow,
                kingdom.ToString(),
                $"{GeneralPreviewData.KingdomName(kingdom)}({count})",
                kingdom);
        }

        // 分隔线
        var sep = new ColorRect
        {
            Color = new Color(0.55f, 0.45f, 0.26f, 0.45f),
            CustomMinimumSize = new Vector2(1, 24),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        filterRows.AddChild(sep);

        // 扩展包筛选
        var packRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        packRow.AddThemeConstantOverride("separation", 6);
        filterRows.AddChild(packRow);

        var packTitle = new Label
        {
            Text = "扩展包",
            VerticalAlignment = VerticalAlignment.Center,
        };
        packTitle.AddThemeFontSizeOverride("font_size", 13);
        packTitle.AddThemeColorOverride("font_color", new Color(0.92f, 0.84f, 0.62f));
        packRow.AddChild(packTitle);

        AddGalleryPackFilterButton(packRow, "all", "全部", null);
        foreach (var pack in new[]
        {
            GeneralPack.Standard,
            GeneralPack.Wind,
            GeneralPack.Fire,
            GeneralPack.Forest,
            GeneralPack.Mountain,
            GeneralPack.Yjcm2011,
        })
        {
            var count = GeneralCatalog.All.Count(g => g.Pack == pack);
            AddGalleryPackFilterButton(
                packRow,
                pack.ToString(),
                $"{GeneralPreviewData.PackName(pack)}({count})",
                pack);
        }

        // 主体双栏：左武将网格墙（62%）+ 右武将详情（38%）
        var columns = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        columns.AddThemeConstantOverride("separation", 16);
        outerBox.AddChild(columns);

        var gridCard = BuildRoomSubCard(0.62f);
        columns.AddChild(gridCard);

        _galleryGridScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        gridCard.AddChild(_galleryGridScroll);

        _galleryGrid = new HFlowContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _galleryGrid.AddThemeConstantOverride("h_separation", 12);
        _galleryGrid.AddThemeConstantOverride("v_separation", 12);
        _galleryGridScroll.AddChild(_galleryGrid);

        var detailCard = BuildRoomSubCard(0.38f);
        columns.AddChild(detailCard);

        _galleryDetailBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _galleryDetailBox.AddThemeConstantOverride("separation", 10);
        detailCard.AddChild(_galleryDetailBox);

        return panel;
    }

    private void AddGalleryKingdomFilterButton(
        HBoxContainer parent,
        string key,
        string text,
        Kingdom? filterValue)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 28),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        button.Pressed += () =>
        {
            _galleryKingdomFilter = filterValue;
            RefreshGeneralGallery();
        };
        parent.AddChild(button);
        _galleryKingdomButtons[key] = button;
    }

    private void AddGalleryPackFilterButton(
        HBoxContainer parent,
        string key,
        string text,
        GeneralPack? filterValue)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 28),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        button.Pressed += () =>
        {
            _galleryPackFilter = filterValue;
            RefreshGeneralGallery();
        };
        parent.AddChild(button);
        _galleryPackButtons[key] = button;
    }

    private void OpenGeneralGallery(string? focusGeneralId = null)
    {
        HideGeneralPreview();
        _showGeneralGallery = true;
        var targetId = !string.IsNullOrWhiteSpace(focusGeneralId) ? focusGeneralId : _selectedGeneralId;
        if (GeneralCatalog.TryGet(targetId, out _))
        {
            _gallerySelectedId = targetId;
        }

        RefreshModeUi();
        RefreshGeneralGallery();
    }

    private void CloseGeneralGallery()
    {
        if (!_showGeneralGallery)
        {
            return;
        }

        _showGeneralGallery = false;
        // 在大厅模式下关闭图鉴时停止试听语音，避免返回房间后继续播放。
        if (_mode is UiMode.Menu or UiMode.HostLobby or UiMode.ClientConnecting &&
            _skillVoicePlayer is not null &&
            IsInstanceValid(_skillVoicePlayer))
        {
            _skillVoiceQueue.Clear();
            _skillVoicePlayer.Stop();
            _currentSkillVoiceName = null;
        }

        RefreshModeUi();
    }

    private void ToggleGeneralGallery()
    {
        if (_showGeneralGallery)
        {
            CloseGeneralGallery();
        }
        else
        {
            OpenGeneralGallery();
        }
    }

    private void ResetGeneralGalleryFilters()
    {
        _galleryKingdomFilter = null;
        _galleryPackFilter = null;
        _gallerySearchText = string.Empty;
        if (_gallerySearchEdit is not null && IsInstanceValid(_gallerySearchEdit))
        {
            _gallerySearchEdit.Text = string.Empty;
        }

        RefreshGeneralGallery();
    }

    private void RefreshGeneralGallery()
    {
        if (_generalGalleryPanel is null || !IsInstanceValid(_generalGalleryPanel))
        {
            return;
        }

        var inMatch = _mode is UiMode.Local or UiMode.HostGame or UiMode.ClientGame;
        if (_galleryBackButton is not null && IsInstanceValid(_galleryBackButton))
        {
            _galleryBackButton.Text = inMatch ? "返回对局" : "返回大厅";
        }

        RefreshGalleryFilterButtonStyles();

        _galleryFiltered = GeneralCatalog.All
            .Where(MatchesGalleryFilter)
            .ToList();

        _galleryCountLabel.Text = $"显示 {_galleryFiltered.Count} / {GeneralCatalog.All.Count} 名武将";

        if (_galleryFiltered.Count > 0 &&
            !_galleryFiltered.Any(g => g.Id == _gallerySelectedId))
        {
            _gallerySelectedId = _galleryFiltered[0].Id;
        }

        RenderGalleryGrid();
        RenderGalleryDetail();
    }

    private bool MatchesGalleryFilter(GeneralDefinition general)
    {
        if (_galleryKingdomFilter is not null && general.Kingdom != _galleryKingdomFilter.Value)
        {
            return false;
        }

        if (_galleryPackFilter is not null && general.Pack != _galleryPackFilter.Value)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_gallerySearchText))
        {
            return true;
        }

        var query = _gallerySearchText;
        if (general.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            general.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            GeneralPreviewData.KingdomName(general.Kingdom).Contains(query, StringComparison.OrdinalIgnoreCase) ||
            GeneralPreviewData.PackName(general.Pack).Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var skill in general.Skills.Concat(GeneralPreviewData.GetDerivedSkills(general)))
        {
            if (skill.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                GeneralPreviewData.Describe(skill).Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void RefreshGalleryFilterButtonStyles()
    {
        foreach (var (key, button) in _galleryKingdomButtons)
        {
            var isActive = key == "all"
                ? _galleryKingdomFilter is null
                : _galleryKingdomFilter?.ToString() == key;
            StyleGalleryFilterChip(button, isActive, ParseKingdomKey(key));
        }

        foreach (var (key, button) in _galleryPackButtons)
        {
            var isActive = key == "all"
                ? _galleryPackFilter is null
                : _galleryPackFilter?.ToString() == key;
            StyleGalleryFilterChip(button, isActive, kingdom: null);
        }
    }

    private static Kingdom? ParseKingdomKey(string key) => key switch
    {
        nameof(Kingdom.Wei) => Kingdom.Wei,
        nameof(Kingdom.Shu) => Kingdom.Shu,
        nameof(Kingdom.Wu) => Kingdom.Wu,
        nameof(Kingdom.Qun) => Kingdom.Qun,
        nameof(Kingdom.God) => Kingdom.God,
        _ => null,
    };

    private static void StyleGalleryFilterChip(Button button, bool active, Kingdom? kingdom)
    {
        StyleBoxFlat normal;
        if (active)
        {
            if (kingdom is not null)
            {
                var (kBg, kBorder, _) = KingdomColors(kingdom.Value);
                normal = MakePanelStyle(kBg, kBorder);
            }
            else
            {
                normal = MakePanelStyle(
                    new Color(0.54f, 0.36f, 0.1f, 0.96f),
                    new Color(0.98f, 0.84f, 0.44f, 1f));
            }
        }
        else
        {
            normal = MakePanelStyle(
                new Color(0.08f, 0.12f, 0.16f, 0.9f),
                new Color(0.38f, 0.35f, 0.26f, 0.72f));
        }

        normal.ContentMarginLeft = 9;
        normal.ContentMarginRight = 9;
        normal.ContentMarginTop = 3;
        normal.ContentMarginBottom = 3;
        normal.CornerRadiusTopLeft = 5;
        normal.CornerRadiusTopRight = 5;
        normal.CornerRadiusBottomLeft = 5;
        normal.CornerRadiusBottomRight = 5;
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BorderColor = new Color(1f, 0.88f, 0.52f, 1f);
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", hover);
        button.AddThemeFontSizeOverride("font_size", 12);
        button.AddThemeColorOverride(
            "font_color",
            active ? new Color(1f, 0.97f, 0.86f) : new Color(0.84f, 0.85f, 0.82f));
        button.AddThemeColorOverride("font_hover_color", Colors.White);
    }

    private static void StyleGallerySearchEdit(LineEdit edit)
    {
        var normal = MakePanelStyle(
            new Color(0.05f, 0.08f, 0.11f, 0.95f),
            new Color(0.52f, 0.44f, 0.26f, 0.85f));
        normal.ContentMarginLeft = 10;
        normal.ContentMarginRight = 8;
        normal.ContentMarginTop = 4;
        normal.ContentMarginBottom = 4;
        normal.CornerRadiusTopLeft = 6;
        normal.CornerRadiusTopRight = 6;
        normal.CornerRadiusBottomLeft = 6;
        normal.CornerRadiusBottomRight = 6;
        var focus = (StyleBoxFlat)normal.Duplicate();
        focus.BorderColor = new Color(0.98f, 0.82f, 0.42f, 1f);
        edit.AddThemeStyleboxOverride("normal", normal);
        edit.AddThemeStyleboxOverride("focus", focus);
        edit.AddThemeFontSizeOverride("font_size", 13);
        edit.AddThemeColorOverride("font_color", new Color(0.96f, 0.94f, 0.88f));
        edit.AddThemeColorOverride("font_placeholder_color", new Color(0.56f, 0.62f, 0.66f));
    }

    private void RenderGalleryGrid()
    {
        ClearChildren(_galleryGrid);

        if (_galleryFiltered.Count == 0)
        {
            var emptyBox = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 260),
                Alignment = BoxContainer.AlignmentMode.Center,
            };
            emptyBox.AddThemeConstantOverride("separation", 12);
            _galleryGrid.AddChild(emptyBox);

            var emptyLabel = new Label
            {
                Text = "没有找到符合条件的武将",
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            emptyLabel.AddThemeFontSizeOverride("font_size", 18);
            emptyLabel.AddThemeColorOverride("font_color", new Color(0.78f, 0.8f, 0.82f));
            emptyBox.AddChild(emptyLabel);

            var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            emptyBox.AddChild(btnRow);
            var clearBtn = new Button
            {
                Text = "清空筛选条件",
                CustomMinimumSize = new Vector2(140, 36),
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            };
            StyleRoomPrimaryButton(clearBtn);
            clearBtn.AddThemeFontSizeOverride("font_size", 14);
            clearBtn.Pressed += ResetGeneralGalleryFilters;
            btnRow.AddChild(clearBtn);
            return;
        }

        foreach (var general in _galleryFiltered)
        {
            _galleryGrid.AddChild(BuildGalleryGeneralCard(general));
        }
    }

    private Control BuildGalleryGeneralCard(GeneralDefinition general)
    {
        const float cardWidth = 172f;
        const float cardHeight = 232f;
        var isSelected = general.Id == _gallerySelectedId;
        var isCurrentActive = general.Id == _selectedGeneralId;
        var (_, kBorder, _) = KingdomColors(general.Kingdom);

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(cardWidth, cardHeight),
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            PivotOffset = new Vector2(cardWidth / 2f, cardHeight / 2f),
        };
        var borderColor = isSelected
            ? new Color(1f, 0.86f, 0.4f, 1f)
            : new Color(kBorder.R, kBorder.G, kBorder.B, 0.72f);
        var style = MakePanelStyle(
            isSelected ? new Color(0.18f, 0.14f, 0.06f, 0.98f) : new Color(0.03f, 0.045f, 0.06f, 0.95f),
            borderColor);
        style.BorderWidthLeft = isSelected ? 3 : 2;
        style.BorderWidthTop = isSelected ? 3 : 2;
        style.BorderWidthRight = isSelected ? 3 : 2;
        style.BorderWidthBottom = isSelected ? 3 : 2;
        style.ContentMarginLeft = 4;
        style.ContentMarginRight = 4;
        style.ContentMarginTop = 4;
        style.ContentMarginBottom = 4;
        style.CornerRadiusTopLeft = 8;
        style.CornerRadiusTopRight = 8;
        style.CornerRadiusBottomLeft = 8;
        style.CornerRadiusBottomRight = 8;
        card.AddThemeStyleboxOverride("panel", style);

        var canvas = new Control
        {
            CustomMinimumSize = new Vector2(cardWidth - 8, cardHeight - 8),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
        };
        card.AddChild(canvas);

        var portrait = GetPortrait(general.Id);
        if (portrait is not null)
        {
            var portraitRect = new TextureRect
            {
                Texture = portrait,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            portraitRect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            canvas.AddChild(portraitRect);
        }

        // 左上角势力印章
        var seal = BuildKingdomSeal(general.Kingdom, large: false);
        seal.Position = new Vector2(5, 5);
        canvas.AddChild(seal);

        // 右上角扩展包 / 出战徽章
        var topRightRow = new HBoxContainer
        {
            Position = new Vector2(34, 5),
            Size = new Vector2(cardWidth - 46, 22),
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        topRightRow.AddThemeConstantOverride("separation", 4);
        canvas.AddChild(topRightRow);

        if (isCurrentActive)
        {
            topRightRow.AddChild(BuildGalleryMiniTag(
                "出战",
                new Color(0.62f, 0.4f, 0.08f, 0.96f),
                new Color(1f, 0.88f, 0.48f, 1f),
                new Color(1f, 0.98f, 0.86f)));
        }

        var packName = GeneralPreviewData.PackName(general.Pack);
        if (!string.IsNullOrEmpty(packName))
        {
            topRightRow.AddChild(BuildGalleryMiniTag(
                packName,
                new Color(0.04f, 0.07f, 0.1f, 0.88f),
                new Color(0.65f, 0.56f, 0.34f, 0.85f),
                new Color(0.92f, 0.88f, 0.74f)));
        }

        // 底部深墨信息遮罩
        var footerBg = new ColorRect
        {
            Color = new Color(0.018f, 0.028f, 0.04f, 0.86f),
            Position = new Vector2(0, cardHeight - 66),
            Size = new Vector2(cardWidth - 8, 58),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        canvas.AddChild(footerBg);

        var footerBox = new VBoxContainer
        {
            Position = new Vector2(6, cardHeight - 64),
            Size = new Vector2(cardWidth - 20, 54),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        footerBox.AddThemeConstantOverride("separation", 2);
        canvas.AddChild(footerBox);

        var nameRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        footerBox.AddChild(nameRow);

        var nameLabel = new Label
        {
            Text = general.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 16);
        nameLabel.AddThemeColorOverride(
            "font_color",
            isSelected ? new Color(1f, 0.92f, 0.62f) : new Color(0.98f, 0.94f, 0.84f));
        nameRow.AddChild(nameLabel);

        var hpLabel = new Label
        {
            Text = $"{general.MaxHp}血",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        hpLabel.AddThemeFontSizeOverride("font_size", 12);
        hpLabel.AddThemeColorOverride("font_color", new Color(0.62f, 0.92f, 0.66f));
        nameRow.AddChild(hpLabel);

        var skillsPreview = new Label
        {
            Text = string.Join(" · ", general.Skills),
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        skillsPreview.AddThemeFontSizeOverride("font_size", 12);
        skillsPreview.AddThemeColorOverride("font_color", new Color(0.76f, 0.8f, 0.84f));
        footerBox.AddChild(skillsPreview);

        var capturedId = general.Id;
        card.MouseEntered += () => AnimateScale(card, 1.035f, 0.1);
        card.MouseExited += () => AnimateScale(card, 1f, 0.1);
        card.GuiInput += evt =>
        {
            if (evt is InputEventMouseButton mouseButton &&
                mouseButton.Pressed &&
                mouseButton.ButtonIndex == MouseButton.Left)
            {
                if (_gallerySelectedId != capturedId)
                {
                    _gallerySelectedId = capturedId;
                    RenderGalleryGrid();
                    RenderGalleryDetail();
                }
            }
        };

        return card;
    }

    private void RenderGalleryDetail()
    {
        ClearChildren(_galleryDetailBox);

        if (!GeneralCatalog.TryGet(_gallerySelectedId, out var general) || general is null)
        {
            var hint = new Label
            {
                Text = "请在左侧选择一名武将查看详情。",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            };
            hint.AddThemeFontSizeOverride("font_size", 16);
            hint.AddThemeColorOverride("font_color", new Color(0.74f, 0.78f, 0.82f));
            _galleryDetailBox.AddChild(hint);
            return;
        }

        // 上半部分：精装大立绘 + 基础信息 + 操作按钮
        var heroRow = new HBoxContainer();
        heroRow.AddThemeConstantOverride("separation", 14);
        _galleryDetailBox.AddChild(heroRow);

        var (_, kBorder, _) = KingdomColors(general.Kingdom);
        var portraitFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(180, 240),
        };
        var frameStyle = MakePanelStyle(new Color(0.025f, 0.038f, 0.052f, 0.96f), kBorder);
        frameStyle.BorderWidthLeft = 2;
        frameStyle.BorderWidthTop = 2;
        frameStyle.BorderWidthRight = 2;
        frameStyle.BorderWidthBottom = 2;
        frameStyle.ContentMarginLeft = 4;
        frameStyle.ContentMarginRight = 4;
        frameStyle.ContentMarginTop = 4;
        frameStyle.ContentMarginBottom = 4;
        frameStyle.CornerRadiusTopLeft = 8;
        frameStyle.CornerRadiusTopRight = 8;
        frameStyle.CornerRadiusBottomLeft = 8;
        frameStyle.CornerRadiusBottomRight = 8;
        portraitFrame.AddThemeStyleboxOverride("panel", frameStyle);
        heroRow.AddChild(portraitFrame);

        var portrait = GetPortrait(general.Id);
        if (portrait is not null)
        {
            portraitFrame.AddChild(new TextureRect
            {
                Texture = portrait,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                CustomMinimumSize = new Vector2(172, 232),
            });
        }

        var metaCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        metaCol.AddThemeConstantOverride("separation", 8);
        heroRow.AddChild(metaCol);

        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 8);
        metaCol.AddChild(nameRow);
        nameRow.AddChild(BuildKingdomSeal(general.Kingdom, large: true));

        var nameLabel = new Label
        {
            Text = general.Name,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 26);
        nameLabel.AddThemeColorOverride("font_color", new Color(1f, 0.93f, 0.72f));
        nameRow.AddChild(nameLabel);

        // 标签行：势力 / 扩展包 / 神将 / 技能数
        var tagRow = new HFlowContainer();
        tagRow.AddThemeConstantOverride("h_separation", 6);
        tagRow.AddThemeConstantOverride("v_separation", 4);
        metaCol.AddChild(tagRow);

        var packName = GeneralPreviewData.PackName(general.Pack);
        tagRow.AddChild(BuildGalleryMiniTag(
            $"势力：{GeneralPreviewData.KingdomName(general.Kingdom)}",
            new Color(0.08f, 0.13f, 0.18f, 0.95f),
            kBorder,
            new Color(0.94f, 0.94f, 0.9f)));
        tagRow.AddChild(BuildGalleryMiniTag(
            $"扩展包：{(string.IsNullOrEmpty(packName) ? "经典" : packName)}",
            new Color(0.08f, 0.12f, 0.16f, 0.95f),
            new Color(0.6f, 0.5f, 0.3f, 0.88f),
            new Color(0.92f, 0.88f, 0.76f)));
        if (general.IsGod)
        {
            tagRow.AddChild(BuildGalleryMiniTag(
                "神武将",
                new Color(0.32f, 0.14f, 0.42f, 0.95f),
                new Color(0.86f, 0.6f, 1f, 0.95f),
                new Color(0.98f, 0.92f, 1f)));
        }

        // 勾玉展示
        var hpBox = new HBoxContainer();
        hpBox.AddThemeConstantOverride("separation", 6);
        metaCol.AddChild(hpBox);

        var hpTitle = new Label
        {
            Text = $"体力上限 {general.MaxHp}",
            VerticalAlignment = VerticalAlignment.Center,
        };
        hpTitle.AddThemeFontSizeOverride("font_size", 14);
        hpTitle.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.84f));
        hpBox.AddChild(hpTitle);

        if (_magatamaFull is not null)
        {
            var gouyuRow = new HBoxContainer();
            gouyuRow.AddThemeConstantOverride("separation", 3);
            for (var i = 0; i < general.MaxHp; i++)
            {
                gouyuRow.AddChild(new TextureRect
                {
                    Texture = _magatamaFull,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    CustomMinimumSize = new Vector2(20, 20),
                });
            }

            hpBox.AddChild(gouyuRow);
        }

        var spacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        metaCol.AddChild(spacer);

        // 上一名 / 下一名 快捷翻页
        var currentIndex = _galleryFiltered.FindIndex(g => g.Id == general.Id);
        if (_galleryFiltered.Count > 1 && currentIndex >= 0)
        {
            var navRow = new HBoxContainer();
            navRow.AddThemeConstantOverride("separation", 8);
            metaCol.AddChild(navRow);

            var prevBtn = new Button
            {
                Text = "◀ 上一位",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 32),
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            };
            StyleRoomSecondaryButton(prevBtn);
            prevBtn.Pressed += () => StepGallerySelection(-1);
            navRow.AddChild(prevBtn);

            var indexLabel = new Label
            {
                Text = $"{currentIndex + 1}/{_galleryFiltered.Count}",
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                CustomMinimumSize = new Vector2(46, 0),
            };
            indexLabel.AddThemeFontSizeOverride("font_size", 12);
            indexLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.8f, 0.84f));
            navRow.AddChild(indexLabel);

            var nextBtn = new Button
            {
                Text = "下一位 ▶",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 32),
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            };
            StyleRoomSecondaryButton(nextBtn);
            nextBtn.Pressed += () => StepGallerySelection(1);
            navRow.AddChild(nextBtn);
        }

        // 设为出战武将主按钮
        var canSelectForMatch = _mode is UiMode.Menu or UiMode.HostLobby;
        var isAlreadySelected = _selectedGeneralId == general.Id;
        var selectBtn = new Button
        {
            Text = isAlreadySelected
                ? "✓ 当前已选出战武将"
                : canSelectForMatch
                    ? "设为出战武将"
                    : "对局中不可更换武将",
            Disabled = isAlreadySelected || !canSelectForMatch,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 38),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = isAlreadySelected || !canSelectForMatch
                ? Control.CursorShape.Arrow
                : Control.CursorShape.PointingHand,
        };
        StyleRoomPrimaryButton(selectBtn);
        selectBtn.AddThemeFontSizeOverride("font_size", 15);
        var capturedGeneral = general;
        selectBtn.Pressed += () => SelectGeneralFromGallery(capturedGeneral.Id);
        metaCol.AddChild(selectBtn);

        // 分割线
        _galleryDetailBox.AddChild(new ColorRect
        {
            Color = new Color(0.55f, 0.45f, 0.25f, 0.42f),
            CustomMinimumSize = new Vector2(0, 1),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        });

        // 技能详情区（可滚动）
        _galleryDetailBox.AddChild(BuildRoomSectionHeader($"武将技能（{general.Skills.Count}）"));

        var skillsScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _galleryDetailBox.AddChild(skillsScroll);

        var skillsBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        skillsBox.AddThemeConstantOverride("separation", 8);
        skillsScroll.AddChild(skillsBox);

        foreach (var skill in general.Skills)
        {
            skillsBox.AddChild(BuildGallerySkillCard(skill, isDerived: false));
        }

        var derivedSkills = GeneralPreviewData.GetDerivedSkills(general);
        if (derivedSkills.Count > 0)
        {
            var derivedHeader = new Label
            {
                Text = "觉醒 / 派生技能",
            };
            derivedHeader.AddThemeFontSizeOverride("font_size", 14);
            derivedHeader.AddThemeColorOverride("font_color", new Color(0.82f, 0.74f, 0.96f));
            skillsBox.AddChild(derivedHeader);

            foreach (var derived in derivedSkills)
            {
                skillsBox.AddChild(BuildGallerySkillCard(derived, isDerived: true));
            }
        }
    }

    private Control BuildGallerySkillCard(string skill, bool isDerived)
    {
        var card = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var style = MakePanelStyle(
            isDerived ? new Color(0.06f, 0.05f, 0.1f, 0.88f) : new Color(0.025f, 0.042f, 0.06f, 0.88f),
            isDerived ? new Color(0.55f, 0.42f, 0.74f, 0.72f) : new Color(0.46f, 0.39f, 0.25f, 0.72f));
        style.ContentMarginLeft = 12;
        style.ContentMarginRight = 12;
        style.ContentMarginTop = 8;
        style.ContentMarginBottom = 8;
        style.CornerRadiusTopLeft = 7;
        style.CornerRadiusTopRight = 7;
        style.CornerRadiusBottomLeft = 7;
        style.CornerRadiusBottomRight = 7;
        card.AddThemeStyleboxOverride("panel", style);

        var box = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        box.AddThemeConstantOverride("separation", 5);
        card.AddChild(box);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(headerRow);

        var skillTitle = new Label
        {
            Text = $"【{skill}】",
            VerticalAlignment = VerticalAlignment.Center,
        };
        skillTitle.AddThemeFontSizeOverride("font_size", 15);
        skillTitle.AddThemeColorOverride(
            "font_color",
            isDerived ? new Color(0.92f, 0.82f, 1f) : new Color(1f, 0.88f, 0.56f));
        headerRow.AddChild(skillTitle);

        foreach (var tag in GeneralPreviewData.GetSkillTags(skill))
        {
            var (tagBg, tagBorder, tagText) = SkillTagColors(tag);
            headerRow.AddChild(BuildGalleryMiniTag(tag, tagBg, tagBorder, tagText));
        }

        headerRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

        if (_skillVoiceClips.ContainsKey(skill))
        {
            var voiceBtn = new Button
            {
                Text = "♪ 试听台词",
                CustomMinimumSize = new Vector2(88, 24),
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            };
            StyleRoomSecondaryButton(voiceBtn);
            voiceBtn.AddThemeFontSizeOverride("font_size", 12);
            var capturedSkill = skill;
            voiceBtn.Pressed += () => PlaySkillVoice(capturedSkill, isHuman: true);
            headerRow.AddChild(voiceBtn);
        }

        var descLabel = new Label
        {
            Text = GeneralPreviewData.Describe(skill),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        descLabel.AddThemeFontSizeOverride("font_size", 13);
        descLabel.AddThemeColorOverride("font_color", new Color(0.89f, 0.9f, 0.86f));
        box.AddChild(descLabel);

        return card;
    }

    private static (Color Bg, Color Border, Color Text) SkillTagColors(string tag) => tag switch
    {
        "主公技" => (new Color(0.5f, 0.34f, 0.08f, 0.92f), new Color(0.98f, 0.82f, 0.36f, 0.95f), new Color(1f, 0.95f, 0.78f)),
        "锁定技" => (new Color(0.14f, 0.24f, 0.34f, 0.92f), new Color(0.5f, 0.74f, 0.92f, 0.9f), new Color(0.86f, 0.95f, 1f)),
        "限定技" => (new Color(0.46f, 0.14f, 0.14f, 0.92f), new Color(0.94f, 0.44f, 0.4f, 0.95f), new Color(1f, 0.88f, 0.86f)),
        "觉醒技" => (new Color(0.32f, 0.16f, 0.44f, 0.92f), new Color(0.82f, 0.56f, 0.98f, 0.95f), new Color(0.96f, 0.88f, 1f)),
        _ => (new Color(0.12f, 0.16f, 0.2f, 0.9f), new Color(0.55f, 0.5f, 0.38f, 0.85f), new Color(0.9f, 0.9f, 0.86f)),
    };

    private static PanelContainer BuildGalleryMiniTag(string text, Color bg, Color border, Color textColor)
    {
        var chip = new PanelContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var style = MakePanelStyle(bg, border);
        style.ContentMarginLeft = 6;
        style.ContentMarginRight = 6;
        style.ContentMarginTop = 1;
        style.ContentMarginBottom = 1;
        style.CornerRadiusTopLeft = 4;
        style.CornerRadiusTopRight = 4;
        style.CornerRadiusBottomLeft = 4;
        style.CornerRadiusBottomRight = 4;
        chip.AddThemeStyleboxOverride("panel", style);

        var label = new Label
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 11);
        label.AddThemeColorOverride("font_color", textColor);
        chip.AddChild(label);
        return chip;
    }

    private void StepGallerySelection(int delta)
    {
        if (_galleryFiltered.Count == 0)
        {
            return;
        }

        var index = _galleryFiltered.FindIndex(g => g.Id == _gallerySelectedId);
        if (index < 0)
        {
            index = 0;
        }
        else
        {
            index = (index + delta + _galleryFiltered.Count) % _galleryFiltered.Count;
        }

        _gallerySelectedId = _galleryFiltered[index].Id;
        RenderGalleryGrid();
        RenderGalleryDetail();
    }

    private void SelectGeneralFromGallery(string generalId)
    {
        if (!GeneralCatalog.TryGet(generalId, out _))
        {
            return;
        }

        _selectedGeneralId = generalId;
        var dropdownIndex = Array.IndexOf(_generalIds, generalId);
        if (dropdownIndex >= 0 && _generalSelect is not null && IsInstanceValid(_generalSelect))
        {
            _generalSelect.Selected = dropdownIndex;
        }

        RefreshRoomGeneralPreview();
        RefreshRoomSeatsPreview();
        RenderGalleryGrid();
        RenderGalleryDetail();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_showGeneralGallery || @event is not InputEventKey keyEvent || !keyEvent.Pressed || keyEvent.Echo)
        {
            return;
        }

        if (keyEvent.Keycode == Key.Escape)
        {
            CloseGeneralGallery();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_gallerySearchEdit is not null && IsInstanceValid(_gallerySearchEdit) && _gallerySearchEdit.HasFocus())
        {
            return;
        }

        if (keyEvent.Keycode == Key.Left)
        {
            StepGallerySelection(-1);
            GetViewport().SetInputAsHandled();
        }
        else if (keyEvent.Keycode == Key.Right)
        {
            StepGallerySelection(1);
            GetViewport().SetInputAsHandled();
        }
    }
}
