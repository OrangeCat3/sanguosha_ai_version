using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;

namespace Sanguosha.Game;

/// <summary>
/// 三国杀OL风格军争界面组件与辅助：
/// 势力印章、彩色身份铭牌与本地猜身份标记、实时座次距离与攻击范围、
/// 动态血量勾玉染色、顶部军争局势/阶段栏、装备简称与手牌角标、中文战报格式化。
/// </summary>
public partial class Main
{
    private readonly Dictionary<int, int> _guessedIdentities = [];

    private static readonly (GamePhase Phase, string ShortName, string FullName)[] TurnPhaseBadges =
    [
        (GamePhase.Prepare, "准", "准备阶段"),
        (GamePhase.Judgment, "判", "判定阶段"),
        (GamePhase.Draw, "摸", "摸牌阶段"),
        (GamePhase.Play, "出", "出牌阶段"),
        (GamePhase.Discard, "弃", "弃牌阶段"),
        (GamePhase.Finish, "结", "结束阶段"),
    ];

    private void ClearIdentityGuesses() => _guessedIdentities.Clear();

    // ---------------------------------------------------------------------
    // 顶部军争局势与阶段进度条辅助（由顶部栏复用）
    // ---------------------------------------------------------------------

    private static Control MakeHudDivider()
    {
        return new ColorRect
        {
            CustomMinimumSize = new Vector2(1, 16),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            Color = new Color(0.56f, 0.46f, 0.27f, 0.45f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    private void RenderTableHud(GameView view) => RenderTopGameBar(view);

    private static void RenderIdentitySummaryRow(HBoxContainer row, GameView view)
    {
        ClearChildren(row);
        var (lordTotal, loyalTotal, rebelTotal, renegadeTotal) = view.Players.Count >= 8
            ? (1, 2, 4, 1)
            : (1, 1, 2, 1);
        var deadLords = CountDeadIdentity(view, Identity.Lord);
        var deadLoyals = CountDeadIdentity(view, Identity.Loyalist);
        var deadRebels = CountDeadIdentity(view, Identity.Rebel);
        var deadRenegades = CountDeadIdentity(view, Identity.Renegade);

        row.AddChild(BuildIdentityCountChip(Identity.Lord, Math.Max(0, lordTotal - deadLords)));
        row.AddChild(BuildIdentityCountChip(Identity.Loyalist, Math.Max(0, loyalTotal - deadLoyals)));
        row.AddChild(BuildIdentityCountChip(Identity.Rebel, Math.Max(0, rebelTotal - deadRebels)));
        row.AddChild(BuildIdentityCountChip(Identity.Renegade, Math.Max(0, renegadeTotal - deadRenegades)));
    }

    private static void RenderPhaseProgressRow(HBoxContainer row, GameView view)
    {
        ClearChildren(row);
        var currentPhase = (GamePhase)view.Phase;
        var ended = view.Winner != (int)GameWinner.None;
        foreach (var (phase, shortName, fullName) in TurnPhaseBadges)
        {
            var active = !ended && currentPhase == phase;
            var chip = new PanelContainer
            {
                CustomMinimumSize = new Vector2(22, 20),
                TooltipText = fullName,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var chipStyle = MakePanelStyle(
                active ? new Color(0.68f, 0.48f, 0.14f, 0.96f) : new Color(0.06f, 0.08f, 0.1f, 0.65f),
                active ? new Color(1f, 0.87f, 0.46f, 1f) : new Color(0.35f, 0.32f, 0.25f, 0.65f));
            chipStyle.ContentMarginLeft = 3;
            chipStyle.ContentMarginRight = 3;
            chipStyle.ContentMarginTop = 0;
            chipStyle.ContentMarginBottom = 0;
            chipStyle.CornerRadiusTopLeft = 4;
            chipStyle.CornerRadiusTopRight = 4;
            chipStyle.CornerRadiusBottomLeft = 4;
            chipStyle.CornerRadiusBottomRight = 4;
            chip.AddThemeStyleboxOverride("panel", chipStyle);

            var label = new Label
            {
                Text = shortName,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            label.AddThemeFontSizeOverride("font_size", 11);
            label.AddThemeColorOverride(
                "font_color",
                active ? new Color(1f, 0.97f, 0.84f) : new Color(0.62f, 0.6f, 0.54f));
            chip.AddChild(label);
            row.AddChild(chip);
        }
    }

    private static int CountDeadIdentity(GameView view, Identity identity)
    {
        var name = identity.ToString();
        return view.Players.Count(player =>
            !player.Alive && string.Equals(player.Identity, name, StringComparison.Ordinal));
    }

    private static Control BuildIdentityCountChip(Identity identity, int remaining)
    {
        var (bg, border, textColor) = IdentityColors(identity);
        var depleted = remaining <= 0;
        var chip = new PanelContainer
        {
            TooltipText = $"剩余未知/存活 {IdentityName(identity)}：{remaining}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var style = MakePanelStyle(
            depleted ? new Color(0.08f, 0.08f, 0.09f, 0.55f) : bg with { A = 0.85f },
            depleted ? new Color(0.32f, 0.32f, 0.32f, 0.55f) : border);
        style.ContentMarginLeft = 5;
        style.ContentMarginRight = 5;
        style.ContentMarginTop = 0;
        style.ContentMarginBottom = 0;
        style.CornerRadiusTopLeft = 4;
        style.CornerRadiusTopRight = 4;
        style.CornerRadiusBottomLeft = 4;
        style.CornerRadiusBottomRight = 4;
        chip.AddThemeStyleboxOverride("panel", style);

        var label = new Label
        {
            Text = $"{IdentityShortName(identity)}{remaining}",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 11);
        label.AddThemeColorOverride(
            "font_color",
            depleted ? new Color(0.5f, 0.5f, 0.5f) : textColor);
        chip.AddChild(label);
        return chip;
    }

    // ---------------------------------------------------------------------
    // 势力色、势力印章、身份铭牌（支持未知身份点击猜测标记）
    // ---------------------------------------------------------------------

    private static (Color Background, Color Border, Color Text) KingdomColors(Kingdom kingdom) => kingdom switch
    {
        Kingdom.Wei => (new Color(0.11f, 0.25f, 0.48f, 0.96f), new Color(0.45f, 0.72f, 1f, 0.95f), new Color(0.92f, 0.96f, 1f)),
        Kingdom.Shu => (new Color(0.52f, 0.14f, 0.11f, 0.96f), new Color(0.96f, 0.52f, 0.38f, 0.95f), new Color(1f, 0.93f, 0.88f)),
        Kingdom.Wu => (new Color(0.11f, 0.38f, 0.22f, 0.96f), new Color(0.44f, 0.86f, 0.56f, 0.95f), new Color(0.9f, 1f, 0.92f)),
        Kingdom.Qun => (new Color(0.36f, 0.31f, 0.18f, 0.96f), new Color(0.84f, 0.74f, 0.46f, 0.95f), new Color(1f, 0.96f, 0.84f)),
        Kingdom.God => (new Color(0.34f, 0.16f, 0.44f, 0.96f), new Color(0.95f, 0.76f, 0.36f, 0.98f), new Color(1f, 0.93f, 0.68f)),
        _ => (new Color(0.18f, 0.2f, 0.24f, 0.92f), new Color(0.6f, 0.6f, 0.6f, 0.9f), Colors.White),
    };

    private static (Color Background, Color Border, Color Text) IdentityColors(Identity? identity) => identity switch
    {
        Identity.Lord => (new Color(0.62f, 0.14f, 0.11f, 0.96f), new Color(1f, 0.78f, 0.36f, 0.98f), new Color(1f, 0.93f, 0.72f)),
        Identity.Loyalist => (new Color(0.56f, 0.39f, 0.08f, 0.96f), new Color(0.98f, 0.82f, 0.38f, 0.96f), new Color(1f, 0.96f, 0.8f)),
        Identity.Rebel => (new Color(0.12f, 0.42f, 0.22f, 0.96f), new Color(0.48f, 0.9f, 0.58f, 0.95f), new Color(0.9f, 1f, 0.92f)),
        Identity.Renegade => (new Color(0.14f, 0.28f, 0.52f, 0.96f), new Color(0.52f, 0.76f, 1f, 0.95f), new Color(0.9f, 0.96f, 1f)),
        _ => (new Color(0.16f, 0.18f, 0.2f, 0.88f), new Color(0.5f, 0.45f, 0.34f, 0.85f), new Color(0.82f, 0.78f, 0.68f)),
    };

    private static string IdentityShortName(Identity identity) => identity switch
    {
        Identity.Lord => "主",
        Identity.Loyalist => "忠",
        Identity.Rebel => "反",
        Identity.Renegade => "内",
        _ => "？",
    };

    private static Control BuildKingdomSeal(Kingdom kingdom, bool large)
    {
        var (bg, border, textColor) = KingdomColors(kingdom);
        var seal = new PanelContainer
        {
            CustomMinimumSize = large ? new Vector2(24, 24) : new Vector2(19, 19),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var style = MakePanelStyle(bg, border);
        style.BorderWidthLeft = 1;
        style.BorderWidthTop = 1;
        style.BorderWidthRight = 1;
        style.BorderWidthBottom = 1;
        style.ContentMarginLeft = 2;
        style.ContentMarginRight = 2;
        style.ContentMarginTop = 0;
        style.ContentMarginBottom = 0;
        style.CornerRadiusTopLeft = 4;
        style.CornerRadiusTopRight = 4;
        style.CornerRadiusBottomLeft = 4;
        style.CornerRadiusBottomRight = 4;
        seal.AddThemeStyleboxOverride("panel", style);

        var label = new Label
        {
            Text = GeneralPreviewData.KingdomName(kingdom),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", large ? 13 : 11);
        label.AddThemeColorOverride("font_color", textColor);
        label.AddThemeConstantOverride("outline_size", 2);
        label.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.02f, 0.02f, 0.9f));
        seal.AddChild(label);
        return seal;
    }

    private Control BuildIdentityBadge(PlayerView player, bool fullName)
    {
        if (player.Identity is not null && Enum.TryParse<Identity>(player.Identity, out var known))
        {
            var (bg, border, textColor) = IdentityColors(known);
            var badge = new PanelContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var style = MakePanelStyle(bg, border);
            style.ContentMarginLeft = fullName ? 7 : 5;
            style.ContentMarginRight = fullName ? 7 : 5;
            style.ContentMarginTop = 0;
            style.ContentMarginBottom = 0;
            style.CornerRadiusTopLeft = 4;
            style.CornerRadiusTopRight = 4;
            style.CornerRadiusBottomLeft = 4;
            style.CornerRadiusBottomRight = 4;
            badge.AddThemeStyleboxOverride("panel", style);

            var label = new Label
            {
                Text = fullName ? IdentityName(known) : IdentityShortName(known),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            // 对手面板的身份铭牌同步用 12 号字（原 11），配合放大的座位更醒目。
            label.AddThemeFontSizeOverride("font_size", fullName ? 13 : 12);
            label.AddThemeColorOverride("font_color", textColor);
            badge.AddChild(label);
            return badge;
        }

        // 未知身份：参考三国杀OL，点击可循环标记猜测身份（？→ 忠? → 反? → 内?）
        var guess = _guessedIdentities.GetValueOrDefault(player.Id, 0);
        Identity? guessedIdentity = guess switch
        {
            1 => Identity.Loyalist,
            2 => Identity.Rebel,
            3 => Identity.Renegade,
            _ => null,
        };
        var (gBg, gBorder, gText) = IdentityColors(guessedIdentity);
        var guessText = guessedIdentity is { } gi ? $"{IdentityShortName(gi)}?" : "？";
        var button = new Button
        {
            Text = guessText,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = "点击标记猜测身份（忠 / 反 / 内）",
            CustomMinimumSize = new Vector2(26, 19),
        };
        var normalStyle = MakePanelStyle(gBg with { A = guessedIdentity is null ? 0.8f : 0.72f }, gBorder);
        normalStyle.ContentMarginLeft = 4;
        normalStyle.ContentMarginRight = 4;
        normalStyle.ContentMarginTop = 0;
        normalStyle.ContentMarginBottom = 0;
        normalStyle.CornerRadiusTopLeft = 4;
        normalStyle.CornerRadiusTopRight = 4;
        normalStyle.CornerRadiusBottomLeft = 4;
        normalStyle.CornerRadiusBottomRight = 4;
        var hoverStyle = (StyleBoxFlat)normalStyle.Duplicate();
        hoverStyle.BorderColor = new Color(1f, 0.86f, 0.48f, 1f);
        button.AddThemeStyleboxOverride("normal", normalStyle);
        button.AddThemeStyleboxOverride("hover", hoverStyle);
        button.AddThemeStyleboxOverride("pressed", hoverStyle);
        button.AddThemeFontSizeOverride("font_size", 12);
        button.AddThemeColorOverride("font_color", gText);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        var capturedId = player.Id;
        button.Pressed += () =>
        {
            _guessedIdentities[capturedId] = (_guessedIdentities.GetValueOrDefault(capturedId, 0) + 1) % 4;
            Render();
        };
        return button;
    }

    // ---------------------------------------------------------------------
    // 勾玉动态血量染色（健康翠绿 / 半血琥珀 / 1血朱红）
    // ---------------------------------------------------------------------

    private static Color HpMagatamaTint(PlayerView player, bool filled)
    {
        if (!filled)
        {
            return new Color(0.75f, 0.75f, 0.75f, 0.42f);
        }

        if (player.Hp <= 1)
        {
            return new Color(1.3f, 0.36f, 0.3f, 1f);
        }

        if (player.MaxHp > 0 && player.Hp * 2 <= player.MaxHp)
        {
            return new Color(1.18f, 0.78f, 0.28f, 1f);
        }

        return new Color(1f, 1f, 1f, 1f);
    }

    // ---------------------------------------------------------------------
    // 军争实时距离、攻击范围与手牌上限计算（纯视图层计算）
    // ---------------------------------------------------------------------

    private static int ComputeViewAttackRange(PlayerView player)
    {
        var weapon = player.Equipment.FirstOrDefault(card => card.Slot == "Weapon");
        if (weapon is null)
        {
            return 1;
        }

        return Math.Max(1, CardCatalog.Get(weapon.DefinitionId).WeaponRange);
    }

    private static int ComputeViewDistance(GameView view, PlayerView from, PlayerView to)
    {
        if (from.Id == to.Id)
        {
            return 0;
        }

        var alive = view.Players
            .Where(player => player.Alive)
            .OrderBy(player => player.Id)
            .ToList();
        var fromIdx = alive.FindIndex(player => player.Id == from.Id);
        var toIdx = alive.FindIndex(player => player.Id == to.Id);
        if (fromIdx < 0 || toIdx < 0)
        {
            return 0;
        }

        var clockwise = (toIdx - fromIdx + alive.Count) % alive.Count;
        var dist = Math.Min(clockwise, alive.Count - clockwise);

        if (from.Equipment.Any(card => card.Slot == "OffensiveHorse"))
        {
            dist--;
        }

        if (to.Equipment.Any(card => card.Slot == "DefensiveHorse"))
        {
            dist++;
        }

        IReadOnlyList<string> fromSkills = from.Skills.Count > 0
            ? from.Skills
            : GeneralCatalog.TryGet(from.GeneralId, out var fromDef) && fromDef is not null
                ? fromDef.Skills
                : Array.Empty<string>();
        IReadOnlyList<string> toSkills = to.Skills.Count > 0
            ? to.Skills
            : GeneralCatalog.TryGet(to.GeneralId, out var toDef) && toDef is not null
                ? toDef.Skills
                : Array.Empty<string>();

        if (fromSkills.Contains("马术"))
        {
            dist--;
        }

        if (toSkills.Contains("飞影"))
        {
            dist++;
        }

        return Math.Max(1, dist);
    }

    private static int ComputeEstimatedHandLimit(GameView view, PlayerView player)
    {
        var limit = player.BuquCount > 0
            ? Math.Max(1, player.BuquCount)
            : Math.Max(0, player.Hp);
        IReadOnlyList<string> activeSkills = player.Skills.Count > 0
            ? player.Skills
            : GeneralCatalog.TryGet(player.GeneralId, out var def) && def is not null
                ? def.Skills
                : Array.Empty<string>();
        if (activeSkills.Contains("绝境"))
        {
            limit += 2;
        }

        if (player.IsLord && activeSkills.Contains("血裔"))
        {
            var otherQun = view.Players.Count(other =>
                other.Alive && other.Id != player.Id && (Kingdom)other.Kingdom == Kingdom.Qun);
            limit += otherQun * 2;
        }

        return limit;
    }

    private static Control? BuildPlayerMarksOverlay(PlayerView player, bool self)
    {
        var badges = new List<(string Text, Color Bg, Color Border, Color TextColor)>();
        if (player.RenMarks > 0)
        {
            badges.Add(($"忍×{player.RenMarks}", new Color(0.24f, 0.14f, 0.42f, 0.92f), new Color(0.74f, 0.56f, 0.98f), new Color(0.95f, 0.9f, 1f)));
        }

        if (player.RageMarks > 0)
        {
            badges.Add(($"怒×{player.RageMarks}", new Color(0.48f, 0.1f, 0.08f, 0.92f), new Color(0.98f, 0.46f, 0.34f), new Color(1f, 0.9f, 0.84f)));
        }

        if (player.StarCount > 0)
        {
            badges.Add(($"星×{player.StarCount}", new Color(0.12f, 0.24f, 0.46f, 0.92f), new Color(0.56f, 0.8f, 1f), new Color(0.9f, 0.96f, 1f)));
        }

        if (player.TianCount > 0)
        {
            badges.Add(($"田×{player.TianCount}", new Color(0.38f, 0.28f, 0.1f, 0.92f), new Color(0.92f, 0.74f, 0.36f), new Color(1f, 0.95f, 0.82f)));
        }

        if (player.BuquCount > 0)
        {
            badges.Add(($"创×{player.BuquCount}", new Color(0.44f, 0.12f, 0.22f, 0.92f), new Color(0.94f, 0.46f, 0.58f), new Color(1f, 0.88f, 0.92f)));
        }

        if (player.HuashenCount > 0)
        {
            badges.Add(($"化×{player.HuashenCount}", new Color(0.1f, 0.3f, 0.34f, 0.94f), new Color(0.48f, 0.88f, 0.84f), new Color(0.88f, 1f, 0.98f)));
        }

        if (player.MengyanMarks > 0)
        {
            badges.Add(($"魇×{player.MengyanMarks}", new Color(0.3f, 0.08f, 0.12f, 0.92f), new Color(0.88f, 0.32f, 0.36f), new Color(1f, 0.86f, 0.86f)));
        }

        if (player.IsKuangfeng)
        {
            badges.Add(("狂风", new Color(0.52f, 0.22f, 0.06f, 0.92f), new Color(1f, 0.64f, 0.3f), new Color(1f, 0.92f, 0.8f)));
        }

        if (player.IsDawu)
        {
            badges.Add(("大雾", new Color(0.14f, 0.32f, 0.36f, 0.92f), new Color(0.58f, 0.88f, 0.94f), new Color(0.88f, 0.98f, 1f)));
        }

        if (badges.Count == 0)
        {
            return null;
        }

        var stack = new VBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = self ? -54 : -46,
            OffsetRight = -3,
            OffsetTop = 3,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        stack.AddThemeConstantOverride("separation", 2);

        foreach (var (text, bg, border, textColor) in badges)
        {
            var pill = new PanelContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var style = MakePanelStyle(bg, border);
            style.ContentMarginLeft = 4;
            style.ContentMarginRight = 4;
            style.ContentMarginTop = 0;
            style.ContentMarginBottom = 0;
            style.CornerRadiusTopLeft = 3;
            style.CornerRadiusTopRight = 3;
            style.CornerRadiusBottomLeft = 3;
            style.CornerRadiusBottomRight = 3;
            pill.AddThemeStyleboxOverride("panel", style);

            var label = new Label
            {
                Text = text,
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            label.AddThemeFontSizeOverride("font_size", self ? 10 : 9);
            label.AddThemeColorOverride("font_color", textColor);
            pill.AddChild(label);
            stack.AddChild(pill);
        }

        return stack;
    }

    // ---------------------------------------------------------------------
    // 装备简称与手牌角标
    // ---------------------------------------------------------------------

    private static string ShortEquipName(CardView card) => card.DefinitionId switch
    {
        "zhuge" => "连弩",
        "qinggang" => "青釭",
        "cixiong" => "雌雄",
        "hanbing" => "寒冰",
        "guding" => "古锭",
        "qinglong" => "青龙",
        "zhangba" => "丈八",
        "guanshi" => "贯石",
        "fangtian" => "方天",
        "zhuque" => "朱雀",
        "qilin" => "麒麟",
        "bagua" => "八卦",
        "renwang" => "仁王",
        "tengjia" => "藤甲",
        "baiyin" => "白银",
        "chitu" or "dayuan" or "zixing" => "-1马",
        "dilu" or "jueying" or "zhuahuangfeidian" or "hualiu" => "+1马",
        "muniu" => "木牛",
        _ => card.Name.Length <= 2 ? card.Name : card.Name[..2],
    };

    private static string ShortJudgmentName(CardView card) => card.DefinitionId switch
    {
        "lebu" => "乐",
        "bingliang" => "兵",
        "shandian" => "电",
        _ => card.Name.Length > 0 ? card.Name[..1] : "判",
    };

    private static string FormatSelfEquipDisplay(CardView card)
    {
        var prefix = card.Suit is >= 0 and <= 3 && card.Rank is >= 1 and <= 13
            ? $"{SuitSymbol((Suit)card.Suit)}{RankName(card.Rank)} "
            : string.Empty;
        var def = CardCatalog.Get(card.DefinitionId);
        return def.EquipSlot switch
        {
            EquipSlot.Weapon when def.WeaponRange > 0 => $"{prefix}{card.Name}({def.WeaponRange})",
            EquipSlot.OffensiveHorse => $"{prefix}{card.Name}(-1)",
            EquipSlot.DefensiveHorse => $"{prefix}{card.Name}(+1)",
            _ => $"{prefix}{card.Name}",
        };
    }

    private static (string Text, Color Bg, Color TextColor)? CardCornerTag(CardView card)
    {
        if (string.IsNullOrEmpty(card.DefinitionId))
        {
            return null;
        }

        if (card.DefinitionId == "huosha")
        {
            return ("火", new Color(0.62f, 0.16f, 0.08f, 0.92f), new Color(1f, 0.88f, 0.65f));
        }

        if (card.DefinitionId == "leisha")
        {
            return ("雷", new Color(0.24f, 0.18f, 0.56f, 0.92f), new Color(0.86f, 0.92f, 1f));
        }

        var def = CardCatalog.Get(card.DefinitionId);
        return def.Category switch
        {
            CardCategory.Equipment => def.EquipSlot switch
            {
                EquipSlot.Weapon => ($"距{Math.Max(1, def.WeaponRange)}", new Color(0.45f, 0.28f, 0.08f, 0.92f), new Color(1f, 0.9f, 0.66f)),
                EquipSlot.Armor => ("防", new Color(0.14f, 0.34f, 0.42f, 0.92f), new Color(0.85f, 0.97f, 1f)),
                EquipSlot.OffensiveHorse => ("-1", new Color(0.46f, 0.18f, 0.16f, 0.92f), new Color(1f, 0.88f, 0.82f)),
                EquipSlot.DefensiveHorse => ("+1", new Color(0.14f, 0.38f, 0.22f, 0.92f), new Color(0.86f, 1f, 0.9f)),
                EquipSlot.Treasure => ("宝", new Color(0.42f, 0.22f, 0.48f, 0.92f), new Color(0.98f, 0.9f, 1f)),
                _ => null,
            },
            CardCategory.DelayedTrick => ("延", new Color(0.46f, 0.14f, 0.36f, 0.92f), new Color(1f, 0.86f, 0.96f)),
            _ => null,
        };
    }

    // ---------------------------------------------------------------------
    // 出牌阶段可用手牌集合（用于 OL 风格不可用牌压暗）
    // ---------------------------------------------------------------------

    private HashSet<int>? ComputePlayableHandCardIds(GameView view)
    {
        if (_pendingRequest is not PlayPhaseRequest play || play.PlayerId != _humanPlayerId)
        {
            return null;
        }

        var playable = new HashSet<int>();
        foreach (var option in play.Options)
        {
            if (option.Kind != PlayOptionKind.UseCard)
            {
                continue;
            }

            if (option.CardId is { } mainId)
            {
                playable.Add(mainId);
            }

            foreach (var extraId in option.ExtraCardIds)
            {
                playable.Add(extraId);
            }
        }

        return playable;
    }

    // ---------------------------------------------------------------------
    // 中文战报格式化（仅影响右侧牌局记录显示，不改变内核日志解析）
    // ---------------------------------------------------------------------

    private static string TranslateEngineLogToChinese(string display)
    {
        var turnMatch = Regex.Match(display, @"^Turn (\d+) starts: (.+?)\.$");
        if (turnMatch.Success)
        {
            return $"━━ 第 {turnMatch.Groups[1].Value} 回合 · {turnMatch.Groups[2].Value} ━━";
        }

        var phaseMatch = Regex.Match(display, @"^(.+?): (Prepare|Judgment|Draw|Play|Discard|Finish) phase\.$");
        if (phaseMatch.Success)
        {
            var phaseCn = phaseMatch.Groups[2].Value switch
            {
                "Prepare" => "准备阶段",
                "Judgment" => "判定阶段",
                "Draw" => "摸牌阶段",
                "Play" => "出牌阶段",
                "Discard" => "弃牌阶段",
                "Finish" => "结束阶段",
                _ => phaseMatch.Groups[2].Value,
            };
            return $"· {phaseMatch.Groups[1].Value} 进入{phaseCn}";
        }

        var equipMatch = Regex.Match(display, @"^(.+?) equips \[(.+?)\] in (\w+)\.$");
        if (equipMatch.Success)
        {
            return $"{equipMatch.Groups[1].Value} 装备了【{equipMatch.Groups[2].Value}】";
        }

        var useOnMatch = Regex.Match(display, @"^(.+?) uses \[(.+?)\] on (.+?)\.$");
        if (useOnMatch.Success)
        {
            return $"{useOnMatch.Groups[1].Value} 对 {useOnMatch.Groups[3].Value} 使用【{useOnMatch.Groups[2].Value}】";
        }

        var useMatch = Regex.Match(display, @"^(.+?) uses \[(.+?)\]\.$");
        if (useMatch.Success)
        {
            return $"{useMatch.Groups[1].Value} 使用了【{useMatch.Groups[2].Value}】";
        }

        var useAndDrawMatch = Regex.Match(display, @"^(.+?) uses \[(.+?)\] and draws (\d+) card(s)?\.$");
        if (useAndDrawMatch.Success)
        {
            return $"{useAndDrawMatch.Groups[1].Value} 发动【{useAndDrawMatch.Groups[2].Value}】摸了 {useAndDrawMatch.Groups[3].Value} 张牌";
        }

        var triggerDrawMatch = Regex.Match(display, @"^(.+?) triggers \[(.+?)\] \(\+(\d+) draw\)\.$");
        if (triggerDrawMatch.Success)
        {
            return $"{triggerDrawMatch.Groups[1].Value} 发动【{triggerDrawMatch.Groups[2].Value}】额外摸 {triggerDrawMatch.Groups[3].Value} 张牌";
        }

        var respondMatch = Regex.Match(display, @"^(.+?) responds with \[(.+?)\] x(\d+) to (.+?)'s \[(.+?)\]\.$");
        if (respondMatch.Success)
        {
            return $"{respondMatch.Groups[1].Value} 打出 {respondMatch.Groups[3].Value} 张【{respondMatch.Groups[2].Value}】响应 {respondMatch.Groups[4].Value} 的【{respondMatch.Groups[5].Value}】";
        }

        var recastMatch = Regex.Match(display, @"^(.+?) recasts \[(.+?)\] and draws (\d+)\.$");
        if (recastMatch.Success)
        {
            return $"{recastMatch.Groups[1].Value} 重铸【{recastMatch.Groups[2].Value}】并摸 {recastMatch.Groups[3].Value} 张牌";
        }

        // 开局手气卡：Player 0 uses a luck card (2 left) and redraws 4 cards.
        var luckMatch = Regex.Match(display, @"^(.+?) uses a luck card \((\d+) left\) and redraws (\d+) cards\.$");
        if (luckMatch.Success)
        {
            return $"· {luckMatch.Groups[1].Value} 使用了【手气卡】重摸 {luckMatch.Groups[3].Value} 张起始手牌（剩余 {luckMatch.Groups[2].Value} 张）";
        }

        var damageMatch = Regex.Match(display, @"^(.+?) deals (\d+) (Normal|Fire|Thunder) damage to (.+?); HP now (-?\d+)\.$");
        if (damageMatch.Success)
        {
            var elem = damageMatch.Groups[3].Value switch
            {
                "Fire" => "火焰",
                "Thunder" => "雷电",
                _ => string.Empty,
            };
            return $"{damageMatch.Groups[1].Value} 对 {damageMatch.Groups[4].Value} 造成 {damageMatch.Groups[2].Value} 点{elem}伤害（体力 {damageMatch.Groups[5].Value}）";
        }

        var drawMatch = Regex.Match(display, @"^(.+?) draws (\d+) card(s)?\.$");
        if (drawMatch.Success)
        {
            return $"{drawMatch.Groups[1].Value} 摸了 {drawMatch.Groups[2].Value} 张牌";
        }

        var discardMatch = Regex.Match(display, @"^(.+?) discards (\d+) card(s)?\.$");
        if (discardMatch.Success)
        {
            return $"{discardMatch.Groups[1].Value} 弃置了 {discardMatch.Groups[2].Value} 张牌";
        }

        var recoverMatch = Regex.Match(display, @"^(.+?) recovers (\d+) HP; HP now (\d+)\.$");
        if (recoverMatch.Success)
        {
            return $"{recoverMatch.Groups[1].Value} 回复 {recoverMatch.Groups[2].Value} 点体力（体力 {recoverMatch.Groups[3].Value}）";
        }

        var loseHpMatch = Regex.Match(display, @"^(.+?) loses (\d+) HP; HP now (-?\d+)\.$");
        if (loseHpMatch.Success)
        {
            return $"{loseHpMatch.Groups[1].Value} 失去 {loseHpMatch.Groups[2].Value} 点体力（体力 {loseHpMatch.Groups[3].Value}）";
        }

        var placeMatch = Regex.Match(display, @"^(.+?) places \[(.+?)\] in (.+?)'s judgment area\.$");
        if (placeMatch.Success)
        {
            return $"{placeMatch.Groups[1].Value} 将【{placeMatch.Groups[2].Value}】置入 {placeMatch.Groups[3].Value} 的判定区";
        }

        var judgesMatch = Regex.Match(display, @"^(.+?) judges \[(.+?)\]: \[(.+?)\] (Spade|Heart|Club|Diamond) (\d+)\.$");
        if (judgesMatch.Success)
        {
            var suit = judgesMatch.Groups[4].Value switch
            {
                "Spade" => "♠",
                "Heart" => "♥",
                "Club" => "♣",
                "Diamond" => "♦",
                _ => string.Empty,
            };
            var rank = int.TryParse(judgesMatch.Groups[5].Value, out var r) ? RankName(r) : judgesMatch.Groups[5].Value;
            return $"{judgesMatch.Groups[1].Value} 判定【{judgesMatch.Groups[2].Value}】：{suit}{rank}【{judgesMatch.Groups[3].Value}】";
        }

        var lightningMoveMatch = Regex.Match(display, @"^Lightning moves to (.+?)'s judgment area\.$");
        if (lightningMoveMatch.Success)
        {
            return $"【闪电】移动至 {lightningMoveMatch.Groups[1].Value} 的判定区";
        }

        var guixinObtainMatch = Regex.Match(display, @"^(.+?) uses \[(.+?)\] to obtain card \d+ from (.+?)\.$");
        if (guixinObtainMatch.Success)
        {
            return $"{guixinObtainMatch.Groups[1].Value} 发动【{guixinObtainMatch.Groups[2].Value}】获得了 {guixinObtainMatch.Groups[3].Value} 的 1 张牌";
        }

        var huashenStartMatch = Regex.Match(
            display,
            @"^(.+?) uses \[化身\] at game start, gains (\d+) huashen card\(s\) \((.+?)\), and activates \[(.+?)\]\.$");
        if (huashenStartMatch.Success)
        {
            return $"{huashenStartMatch.Groups[1].Value} 发动【化身】，获得 {huashenStartMatch.Groups[2].Value} 张化身牌（{huashenStartMatch.Groups[3].Value}），激活【{huashenStartMatch.Groups[4].Value}】";
        }

        var huashenSwitchMatch = Regex.Match(
            display,
            @"^(.+?) uses \[化身\] to switch skill from \[(.+?)\] to \[(.+?)\] \((.+?)\)\.$");
        if (huashenSwitchMatch.Success)
        {
            return $"{huashenSwitchMatch.Groups[1].Value} 发动【化身】，将化身技能从【{huashenSwitchMatch.Groups[2].Value}】切换为 {huashenSwitchMatch.Groups[4].Value}·【{huashenSwitchMatch.Groups[3].Value}】";
        }

        var xinshengMatch = Regex.Match(
            display,
            @"^(.+?) uses \[新生\] and gains huashen card \[(.+?)\] \((.+?)\)\.$");
        if (xinshengMatch.Success)
        {
            return $"{xinshengMatch.Groups[1].Value} 发动【新生】，获得化身牌【{xinshengMatch.Groups[2].Value}】（{xinshengMatch.Groups[3].Value}）";
        }

        var flipDownMatch = Regex.Match(display, @"^(.+?) flips face down\.$");
        if (flipDownMatch.Success)
        {
            return $"{flipDownMatch.Groups[1].Value} 将武将牌翻面（背面朝上）";
        }

        var flipUpMatch = Regex.Match(display, @"^(.+?) flips face up\.$");
        if (flipUpMatch.Success)
        {
            return $"{flipUpMatch.Groups[1].Value} 将武将牌翻回正面";
        }

        var replaceJudgeMatch = Regex.Match(
            display,
            @"^(.+?) uses \[(鬼道|鬼才|极略·鬼才)\](?: \(.*?\))? and replaces judgment card \d+ with \[(.+?)\] (Spade|Heart|Club|Diamond) (\d+) \(\d+\)( and obtains \d+)?\.$");
        if (replaceJudgeMatch.Success)
        {
            var suit = replaceJudgeMatch.Groups[4].Value switch
            {
                "Spade" => "♠",
                "Heart" => "♥",
                "Club" => "♣",
                "Diamond" => "♦",
                _ => string.Empty,
            };
            var rank = int.TryParse(replaceJudgeMatch.Groups[5].Value, out var r) ? RankName(r) : replaceJudgeMatch.Groups[5].Value;
            var obtainSuffix = replaceJudgeMatch.Groups[6].Success ? "，并获得原判定牌" : string.Empty;
            return $"{replaceJudgeMatch.Groups[1].Value} 发动【{replaceJudgeMatch.Groups[2].Value}】，打出 {suit}{rank}【{replaceJudgeMatch.Groups[3].Value}】替换判定牌{obtainSuffix}";
        }

        var leijiJudgeMatch = Regex.Match(
            display,
            @"^(.+?) uses \[雷击\]: (.+?) judges (Spade|Heart|Club|Diamond) (\d+)\.$");
        if (leijiJudgeMatch.Success)
        {
            var suit = leijiJudgeMatch.Groups[3].Value switch
            {
                "Spade" => "♠",
                "Heart" => "♥",
                "Club" => "♣",
                "Diamond" => "♦",
                _ => string.Empty,
            };
            var rank = int.TryParse(leijiJudgeMatch.Groups[4].Value, out var r) ? RankName(r) : leijiJudgeMatch.Groups[4].Value;
            var hitText = leijiJudgeMatch.Groups[3].Value == "Spade" ? "（⚡天雷命中！）" : "（未命中）";
            return $"{leijiJudgeMatch.Groups[1].Value} 发动【雷击】，{leijiJudgeMatch.Groups[2].Value} 判定 {suit}{rank}{hitText}";
        }

        var judgeMatch = Regex.Match(display, @"^(.+?) reveals judgment card \[(.+?)\] (Spade|Heart|Club|Diamond) (\d+)\.$");
        if (judgeMatch.Success)
        {
            var suit = judgeMatch.Groups[3].Value switch
            {
                "Spade" => "♠",
                "Heart" => "♥",
                "Club" => "♣",
                "Diamond" => "♦",
                _ => string.Empty,
            };
            var rank = int.TryParse(judgeMatch.Groups[4].Value, out var r) ? RankName(r) : judgeMatch.Groups[4].Value;
            return $"{judgeMatch.Groups[1].Value} 判定牌：{suit}{rank}【{judgeMatch.Groups[2].Value}】";
        }

        var diedMatch = Regex.Match(display, @"^(.+?) dies\.$");
        if (diedMatch.Success)
        {
            return $"☠ {diedMatch.Groups[1].Value} 阵亡！";
        }

        var preventMatch = Regex.Match(display, @"^(.+?) 的 (.+?) prevents the normal \[(.+?)\]\.$");
        if (preventMatch.Success)
        {
            return $"{preventMatch.Groups[1].Value} 的【{preventMatch.Groups[2].Value}】抵消了普通【{preventMatch.Groups[3].Value}】";
        }

        return display
            .Replace("[", "【")
            .Replace("]", "】");
    }
}
