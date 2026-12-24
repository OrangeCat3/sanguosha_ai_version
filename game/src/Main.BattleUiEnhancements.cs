using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;
using Sanguosha.Core.Skills;

namespace Sanguosha.Game;

/// <summary>
/// 对战 UI 增强：左慈【化身】可视化预览（选技立绘卡片弹窗、己方/对手座位化身常驻入口、
/// 悬停/点击多张化身牌立绘与技能详情展示）。
/// </summary>
public partial class Main
{
    private bool TryRenderHuashenChoicePrompt(GameView view, ChooseOptionRequest option)
    {
        if (option.Options.Count == 0 ||
            !option.Options.All(candidate => candidate.Id.StartsWith("huashen:", StringComparison.Ordinal)))
        {
            return false;
        }

        ShowPromptPanel();
        _promptLabel.Text = option.Prompt;

        var subtitle = new Label
        {
            Text = "点击任意化身卡片立即切换生效技能，并同步变更为该武将的势力（悬停可细看完整效果）。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        subtitle.AddThemeFontSizeOverride("font_size", 13);
        subtitle.AddThemeColorOverride("font_color", new Color(0.68f, 0.94f, 0.9f));
        _promptOptions.AddChild(subtitle);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, Math.Min(360, Math.Max(148, ((option.Options.Count + 1) / 2) * 144))),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _promptOptions.AddChild(scroll);

        var grid = new GridContainer
        {
            Columns = option.Options.Count == 1 ? 1 : 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 10);
        scroll.AddChild(grid);

        var self = view.Players.FirstOrDefault(player => player.Id == _humanPlayerId);
        foreach (var decisionOption in option.Options)
        {
            var captured = decisionOption;
            var parts = captured.Id.Split(':', 3);
            var generalId = parts.Length >= 2 ? parts[1] : string.Empty;
            var skillName = parts.Length >= 3 ? parts[2] : captured.Label;
            var general = GeneralCatalog.TryGet(generalId, out var found) ? found : null;
            var isCurrent = self is not null &&
                            string.Equals(self.ActiveHuashenSkill, skillName, StringComparison.Ordinal) &&
                            (string.IsNullOrEmpty(self.ActiveHuashenGeneralName) ||
                             general is null ||
                             string.Equals(self.ActiveHuashenGeneralName, general.Name, StringComparison.Ordinal));

            grid.AddChild(BuildHuashenChoiceCard(captured, general, skillName, isCurrent));
        }

        if (option.AllowCancel)
        {
            var cancelRow = new HBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.End,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            var cancel = new Button
            {
                Text = "保持当前化身",
                CustomMinimumSize = new Vector2(148, 38),
            };
            StyleSkillButton(cancel);
            cancel.Pressed += () => ResolveDecision(PlayerDecision.Cancel());
            cancelRow.AddChild(cancel);
            _promptOptions.AddChild(cancelRow);
        }

        return true;
    }

    private Control BuildHuashenChoiceCard(
        DecisionOption option,
        GeneralDefinition? general,
        string skillName,
        bool isCurrent)
    {
        var borderDefault = isCurrent
            ? new Color(1f, 0.84f, 0.4f, 1f)
            : new Color(0.42f, 0.78f, 0.76f, 0.9f);
        var bgDefault = isCurrent
            ? new Color(0.16f, 0.13f, 0.06f, 0.98f)
            : new Color(0.05f, 0.09f, 0.11f, 0.96f);

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(364, 130),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        var normalStyle = MakePanelStyle(bgDefault, borderDefault);
        normalStyle.BorderWidthLeft = isCurrent ? 2 : 1;
        normalStyle.BorderWidthTop = isCurrent ? 2 : 1;
        normalStyle.BorderWidthRight = isCurrent ? 2 : 1;
        normalStyle.BorderWidthBottom = isCurrent ? 2 : 1;
        normalStyle.ContentMarginLeft = 10;
        normalStyle.ContentMarginRight = 10;
        normalStyle.ContentMarginTop = 8;
        normalStyle.ContentMarginBottom = 8;
        normalStyle.CornerRadiusTopLeft = 8;
        normalStyle.CornerRadiusTopRight = 8;
        normalStyle.CornerRadiusBottomLeft = 8;
        normalStyle.CornerRadiusBottomRight = 8;

        var hoverStyle = MakePanelStyle(
            new Color(0.17f, 0.14f, 0.075f, 0.99f),
            new Color(1f, 0.9f, 0.52f, 1f));
        hoverStyle.BorderWidthLeft = 2;
        hoverStyle.BorderWidthTop = 2;
        hoverStyle.BorderWidthRight = 2;
        hoverStyle.BorderWidthBottom = 2;
        hoverStyle.ContentMarginLeft = 10;
        hoverStyle.ContentMarginRight = 10;
        hoverStyle.ContentMarginTop = 8;
        hoverStyle.ContentMarginBottom = 8;
        hoverStyle.CornerRadiusTopLeft = 8;
        hoverStyle.CornerRadiusTopRight = 8;
        hoverStyle.CornerRadiusBottomLeft = 8;
        hoverStyle.CornerRadiusBottomRight = 8;

        card.AddThemeStyleboxOverride("panel", normalStyle);
        card.MouseEntered += () => card.AddThemeStyleboxOverride("panel", hoverStyle);
        card.MouseExited += () => card.AddThemeStyleboxOverride("panel", normalStyle);
        card.GuiInput += inputEvent =>
        {
            if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                PlaySkillVoice("化身", isHuman: true);
                ResolveDecision(PlayerDecision.Option(option.Id));
            }
        };

        var row = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        row.AddThemeConstantOverride("separation", 10);
        card.AddChild(row);

        row.AddChild(BuildHuashenPortraitThumb(general, new Vector2(74, 98), isCurrent));

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        info.AddThemeConstantOverride("separation", 4);
        row.AddChild(info);

        var titleRow = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        titleRow.AddThemeConstantOverride("separation", 6);
        info.AddChild(titleRow);

        var generalLabel = new Label
        {
            Text = general?.Name ?? "未知武将",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        generalLabel.AddThemeFontSizeOverride("font_size", 16);
        generalLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.88f, 0.62f));
        titleRow.AddChild(generalLabel);

        var skillLabel = new Label
        {
            Text = $"【{skillName}】",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        skillLabel.AddThemeFontSizeOverride("font_size", 16);
        skillLabel.AddThemeColorOverride("font_color", new Color(0.56f, 0.96f, 0.92f));
        titleRow.AddChild(skillLabel);

        if (isCurrent)
        {
            var badge = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var badgeStyle = MakePanelStyle(
                new Color(0.32f, 0.22f, 0.05f, 0.96f),
                new Color(1f, 0.84f, 0.42f, 1f));
            badgeStyle.ContentMarginLeft = 6;
            badgeStyle.ContentMarginRight = 6;
            badgeStyle.ContentMarginTop = 1;
            badgeStyle.ContentMarginBottom = 1;
            badgeStyle.CornerRadiusTopLeft = 4;
            badgeStyle.CornerRadiusTopRight = 4;
            badgeStyle.CornerRadiusBottomLeft = 4;
            badgeStyle.CornerRadiusBottomRight = 4;
            badge.AddThemeStyleboxOverride("panel", badgeStyle);
            var badgeText = new Label
            {
                Text = "当前",
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            badgeText.AddThemeFontSizeOverride("font_size", 11);
            badgeText.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.72f));
            badge.AddChild(badgeText);
            titleRow.AddChild(badge);
        }

        var tags = GeneralPreviewData.GetSkillTags(skillName);
        if (tags.Count > 0)
        {
            var tagLabel = new Label
            {
                Text = string.Join(" · ", tags),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            tagLabel.AddThemeFontSizeOverride("font_size", 11);
            tagLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.78f, 0.46f));
            info.AddChild(tagLabel);
        }

        var desc = new Label
        {
            Text = GeneralPreviewData.Describe(skillName),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        desc.AddThemeFontSizeOverride("font_size", 13);
        desc.AddThemeColorOverride("font_color", new Color(0.92f, 0.89f, 0.8f));
        info.AddChild(desc);

        return card;
    }

    private Control BuildHuashenPortraitThumb(GeneralDefinition? general, Vector2 size, bool highlighted)
    {
        var border = highlighted
            ? new Color(1f, 0.84f, 0.42f, 1f)
            : general is not null
                ? KingdomColors(general.Kingdom).Border
                : new Color(0.45f, 0.78f, 0.76f, 0.9f);
        var frame = new PanelContainer
        {
            CustomMinimumSize = size,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var frameStyle = MakePanelStyle(new Color(0.02f, 0.03f, 0.04f, 0.96f), border);
        frameStyle.BorderWidthLeft = highlighted ? 2 : 1;
        frameStyle.BorderWidthTop = highlighted ? 2 : 1;
        frameStyle.BorderWidthRight = highlighted ? 2 : 1;
        frameStyle.BorderWidthBottom = highlighted ? 2 : 1;
        frameStyle.ContentMarginLeft = 1;
        frameStyle.ContentMarginRight = 1;
        frameStyle.ContentMarginTop = 1;
        frameStyle.ContentMarginBottom = 1;
        frameStyle.CornerRadiusTopLeft = 5;
        frameStyle.CornerRadiusTopRight = 5;
        frameStyle.CornerRadiusBottomLeft = 5;
        frameStyle.CornerRadiusBottomRight = 5;
        frame.AddThemeStyleboxOverride("panel", frameStyle);

        var texture = general is not null ? GetPortrait(general.Id) : null;
        if (texture is not null)
        {
            frame.AddChild(new TextureRect
            {
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        else
        {
            var fallback = new Label
            {
                Text = general?.Name ?? "化",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            fallback.AddThemeFontSizeOverride("font_size", 16);
            fallback.AddThemeColorOverride("font_color", new Color(0.75f, 0.95f, 0.92f));
            frame.AddChild(fallback);
        }

        if (general is not null)
        {
            var overlay = new Control
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            frame.AddChild(overlay);
            overlay.AddChild(BuildKingdomSeal(general.Kingdom, large: false));
        }

        return frame;
    }

    /// <summary>在己方或对手座位面板内渲染可悬停/点击的左慈【化身】常驻预览条。</summary>
    private Button BuildHuashenInlineStrip(PlayerView player, bool self)
    {
        var activeName = string.IsNullOrEmpty(player.ActiveHuashenGeneralName)
            ? "未激活"
            : $"{player.ActiveHuashenGeneralName}·{player.ActiveHuashenSkill}";
        var button = new Button
        {
            Text = self
                ? $"化身({player.HuashenCount})：{activeName}"
                : $"化({player.HuashenCount})·{activeName}",
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, self ? 24 : 20),
            TooltipText = "悬停或点击查看左慈化身武将牌预览",
        };
        var normal = MakePanelStyle(
            new Color(0.06f, 0.19f, 0.22f, 0.96f),
            new Color(0.45f, 0.86f, 0.82f, 0.95f));
        var hover = MakePanelStyle(
            new Color(0.1f, 0.28f, 0.32f, 0.99f),
            new Color(0.75f, 0.98f, 0.95f, 1f));
        foreach (var style in new[] { normal, hover })
        {
            style.ContentMarginLeft = self ? 6 : 4;
            style.ContentMarginRight = self ? 6 : 4;
            style.ContentMarginTop = 1;
            style.ContentMarginBottom = 1;
            style.CornerRadiusTopLeft = 4;
            style.CornerRadiusTopRight = 4;
            style.CornerRadiusBottomLeft = 4;
            style.CornerRadiusBottomRight = 4;
        }

        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", hover);
        button.AddThemeStyleboxOverride("focus", hover);
        button.AddThemeFontSizeOverride("font_size", self ? 12 : 11);
        button.AddThemeColorOverride("font_color", new Color(0.84f, 0.99f, 0.96f));
        button.AddThemeColorOverride("font_hover_color", new Color(1f, 1f, 0.92f));
        button.MouseEntered += () => ShowHuashenPreview(player.Id);
        button.MouseExited += ScheduleHideGeneralPreview;
        button.Pressed += () => ShowHuashenPreview(player.Id);
        return button;
    }

    /// <summary>独立弹窗：展示左慈当前生效化身及（本人可见的）全部化身武将牌立绘与可选技能。</summary>
    private void ShowHuashenPreview(int playerId)
    {
        if (_generalPreview is null || _view is null)
        {
            return;
        }

        var player = _view.Players.FirstOrDefault(candidate => candidate.Id == playerId);
        if (player is null || player.HuashenCount <= 0)
        {
            return;
        }

        _generalPreviewSerial++;
        _generalPreviewPlayerId = playerId;
        ClearChildren(_generalPreview);
        _generalPreview.CustomMinimumSize = new Vector2(420, 0);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        _generalPreview.AddChild(box);

        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(titleRow);

        var title = new Label
        {
            Text = $"{player.GeneralName} · 化身预览",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", 21);
        title.AddThemeColorOverride("font_color", new Color(0.68f, 0.97f, 0.93f));
        title.AddThemeConstantOverride("outline_size", 3);
        title.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.015f, 0.01f, 0.95f));
        titleRow.AddChild(title);

        var countLabel = new Label
        {
            Text = $"共 {player.HuashenCount} 张化身牌",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        countLabel.AddThemeFontSizeOverride("font_size", 13);
        countLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.84f, 0.56f));
        titleRow.AddChild(countLabel);

        box.AddChild(BuildPreviewDivider());
        box.AddChild(BuildHuashenPreviewSection(player));

        _generalPreview.Visible = true;
        _generalPreview.ResetSize();
        PositionGeneralPreview();
        Callable.From(PositionGeneralPreview).CallDeferred();
    }

    /// <summary>构建可复用的左慈化身立绘卡片区（用于化身预览、头像预览与【化身】技能预览）。</summary>
    private Control BuildHuashenPreviewSection(PlayerView player)
    {
        var section = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        section.AddThemeConstantOverride("separation", 8);

        var isSelf = _view is not null && player.Id == _humanPlayerId && _view.HuashenGenerals.Count > 0;
        if (isSelf && _view is not null)
        {
            var flow = new HFlowContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            flow.AddThemeConstantOverride("h_separation", 8);
            flow.AddThemeConstantOverride("v_separation", 8);
            section.AddChild(flow);

            foreach (var generalId in _view.HuashenGenerals)
            {
                var general = GeneralCatalog.TryGet(generalId, out var found) ? found : null;
                var isActiveGeneral = general is not null &&
                                      string.Equals(general.Name, player.ActiveHuashenGeneralName, StringComparison.Ordinal);
                var eligibleSkills = general is not null
                    ? HuashenSkillPool.GetEligibleSkills(general)
                    : [];

                var card = new PanelContainer
                {
                    CustomMinimumSize = new Vector2(184, 0),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                var cardStyle = MakePanelStyle(
                    isActiveGeneral ? new Color(0.16f, 0.13f, 0.055f, 0.96f) : new Color(0.05f, 0.085f, 0.1f, 0.94f),
                    isActiveGeneral ? new Color(1f, 0.84f, 0.42f, 1f) : new Color(0.42f, 0.78f, 0.76f, 0.85f));
                cardStyle.ContentMarginLeft = 6;
                cardStyle.ContentMarginRight = 6;
                cardStyle.ContentMarginTop = 6;
                cardStyle.ContentMarginBottom = 6;
                cardStyle.CornerRadiusTopLeft = 6;
                cardStyle.CornerRadiusTopRight = 6;
                cardStyle.CornerRadiusBottomLeft = 6;
                cardStyle.CornerRadiusBottomRight = 6;
                card.AddThemeStyleboxOverride("panel", cardStyle);

                var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                row.AddThemeConstantOverride("separation", 7);
                card.AddChild(row);
                row.AddChild(BuildHuashenPortraitThumb(general, new Vector2(54, 72), isActiveGeneral));

                var textCol = new VBoxContainer
                {
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                textCol.AddThemeConstantOverride("separation", 2);
                row.AddChild(textCol);

                var nameLbl = new Label
                {
                    Text = isActiveGeneral ? $"{general?.Name ?? generalId} ★" : (general?.Name ?? generalId),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                nameLbl.AddThemeFontSizeOverride("font_size", 14);
                nameLbl.AddThemeColorOverride(
                    "font_color",
                    isActiveGeneral ? new Color(1f, 0.9f, 0.56f) : new Color(0.92f, 0.95f, 0.92f));
                textCol.AddChild(nameLbl);

                var skillsLbl = new Label
                {
                    Text = eligibleSkills.Count > 0
                        ? string.Join("\n", eligibleSkills.Select(s =>
                            string.Equals(s, player.ActiveHuashenSkill, StringComparison.Ordinal) ? $"▶【{s}】" : $"【{s}】"))
                        : "无可用技能",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                skillsLbl.AddThemeFontSizeOverride("font_size", 12);
                skillsLbl.AddThemeColorOverride("font_color", new Color(0.68f, 0.96f, 0.92f));
                textCol.AddChild(skillsLbl);

                flow.AddChild(card);
            }
        }
        else if (!string.IsNullOrEmpty(player.ActiveHuashenGeneralName))
        {
            var activeGeneral = GeneralCatalog.All.FirstOrDefault(g =>
                string.Equals(g.Name, player.ActiveHuashenGeneralName, StringComparison.Ordinal));
            var activeRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            activeRow.AddThemeConstantOverride("separation", 10);
            section.AddChild(activeRow);
            activeRow.AddChild(BuildHuashenPortraitThumb(activeGeneral, new Vector2(68, 90), highlighted: true));

            var info = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            info.AddThemeConstantOverride("separation", 4);
            activeRow.AddChild(info);

            var activeTitle = new Label
            {
                Text = $"当前化身：{player.ActiveHuashenGeneralName} · 【{player.ActiveHuashenSkill}】",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            activeTitle.AddThemeFontSizeOverride("font_size", 15);
            activeTitle.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.56f));
            info.AddChild(activeTitle);

            var hiddenNote = new Label
            {
                Text = $"其余 {Math.Max(0, player.HuashenCount - 1)} 张化身牌为暗置状态。",
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            hiddenNote.AddThemeFontSizeOverride("font_size", 12);
            hiddenNote.AddThemeColorOverride("font_color", new Color(0.7f, 0.84f, 0.84f));
            info.AddChild(hiddenNote);
        }

        if (!string.IsNullOrEmpty(player.ActiveHuashenSkill))
        {
            var activeDesc = new Label
            {
                Text = $"当前生效【{player.ActiveHuashenSkill}】：{GeneralPreviewData.Describe(player.ActiveHuashenSkill)}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(370, 0),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            activeDesc.AddThemeFontSizeOverride("font_size", 14);
            activeDesc.AddThemeColorOverride("font_color", new Color(0.95f, 0.91f, 0.8f));
            section.AddChild(activeDesc);
        }

        return section;
    }
}
