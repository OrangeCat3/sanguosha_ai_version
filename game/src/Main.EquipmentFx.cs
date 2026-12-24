using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;

namespace Sanguosha.Game;

/// <summary>
/// 普通装备 / 武器的安装与效果发动反馈：
/// - 安装：沿用 equip_weapon / equip_armor / horse 等分类音，叠加「装备牌落座 + 印章旋转收纳」动画；
/// - 发动：武器/防具真正触发时播放独立的 weapon_activate_* / armor_activate_* 音，并在拥有者座位
///   显示印章扩散、标题「玩家 · 装备名 · 效果」。木牛流马仍走 Main.TreasureFx.cs 的专属齿轮效果。
/// </summary>
public partial class Main
{
    private AudioStreamPlayer? _equipmentActivatePlayer;
    private readonly Dictionary<string, AudioStreamWav> _equipmentActivateClips = [];
    private readonly Dictionary<string, ulong> _lastEquipmentActivateAtMs = [];
    private readonly Dictionary<string, ulong> _lastEquipmentVoiceAtMs = [];

    // 装备效果发动时同时播报该装备专属语音的清单：
    // 覆盖所有防具与明确独立结算的武器（避开与出杀同时触发而与“杀”重音的连弩/青釭/方天/朱雀/丈八；安装时全部 23 件均播报专属语音）。
    private static readonly HashSet<string> EquipmentActivationVoiceIds = new(StringComparer.Ordinal)
    {
        "bagua",
        "renwang",
        "tengjia",
        "baiyin",
        "qinglong",
        "guanshi",
        "hanbing",
        "qilin",
        "guding",
        "cixiong",
    };

    private static readonly Dictionary<string, string> EquipmentActivationSoundFiles = new(StringComparer.Ordinal)
    {
        ["zhuge"] = "weapon_activate_fast.wav",
        ["cixiong"] = "weapon_activate_fast.wav",
        ["qinggang"] = "weapon_activate_fast.wav",
        ["qinglong"] = "weapon_activate_fast.wav",
        ["zhangba"] = "weapon_activate_heavy.wav",
        ["guanshi"] = "weapon_activate_heavy.wav",
        ["fangtian"] = "weapon_activate_heavy.wav",
        ["qilin"] = "weapon_activate_fast.wav",
        ["hanbing"] = "weapon_activate_fast.wav",
        ["zhuque"] = "weapon_activate_fast.wav",
        ["guding"] = "weapon_activate_heavy.wav",
        ["bagua"] = "armor_activate_guard.wav",
        ["renwang"] = "armor_activate_guard.wav",
        ["tengjia"] = "armor_activate_guard.wav",
        ["baiyin"] = "armor_activate_bless.wav",
    };

    // 每种装备在所属音色基础上做小幅音高区分（0.78–1.18），让不同武器的反馈不完全相同。
    private static readonly Dictionary<string, float> EquipmentActivationPitch = new(StringComparer.Ordinal)
    {
        ["zhuge"] = 1.18f,
        ["cixiong"] = 1.02f,
        ["qinggang"] = 1.12f,
        ["qinglong"] = 0.96f,
        ["zhangba"] = 0.88f,
        ["guanshi"] = 0.82f,
        ["fangtian"] = 0.78f,
        ["qilin"] = 1.06f,
        ["hanbing"] = 1.14f,
        ["zhuque"] = 1.08f,
        ["guding"] = 0.86f,
        ["bagua"] = 0.95f,
        ["renwang"] = 0.88f,
        ["tengjia"] = 0.82f,
        ["baiyin"] = 1.12f,
    };

    private static (string Glyph, Color Accent) EquipmentSealStyle(EquipSlot slot) => slot switch
    {
        EquipSlot.Weapon => ("武", new Color(1f, 0.68f, 0.28f)),
        EquipSlot.Armor => ("防", new Color(0.6f, 0.82f, 0.98f)),
        EquipSlot.OffensiveHorse or EquipSlot.DefensiveHorse => ("骑", new Color(0.62f, 0.9f, 0.56f)),
        EquipSlot.Treasure => ("宝", new Color(1f, 0.84f, 0.4f)),
        _ => ("装", new Color(0.86f, 0.72f, 0.4f)),
    };

    private PanelContainer BuildEquipmentSeal(string glyph, Color accent, Vector2 size)
    {
        var seal = new PanelContainer
        {
            Position = -size / 2f,
            Size = size,
            PivotOffset = size / 2f,
            Scale = Vector2.One * 0.4f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var style = MakePanelStyle(new Color(0.055f, 0.038f, 0.022f, 0.94f), accent);
        style.BorderWidthLeft = 4;
        style.BorderWidthTop = 4;
        style.BorderWidthRight = 4;
        style.BorderWidthBottom = 4;
        style.CornerRadiusTopLeft = (int)(size.X / 2f);
        style.CornerRadiusTopRight = (int)(size.X / 2f);
        style.CornerRadiusBottomLeft = (int)(size.X / 2f);
        style.CornerRadiusBottomRight = (int)(size.X / 2f);
        style.ContentMarginLeft = 2;
        style.ContentMarginTop = 2;
        style.ContentMarginRight = 2;
        style.ContentMarginBottom = 2;
        seal.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Text = glyph,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", (int)(size.Y * 0.48f));
        label.AddThemeColorOverride("font_color", new Color(1f, 0.89f, 0.6f));
        label.AddThemeConstantOverride("outline_size", 6);
        label.AddThemeColorOverride("font_outline_color", new Color(0.025f, 0.015f, 0.008f, 0.96f));
        seal.AddChild(label);
        return seal;
    }

    /// <summary>普通装备安装动画：装备卡面落到座位上的「武/防/骑」印章里，印章旋转收纳。</summary>
    private void PlayEquipmentInstallEffect(int playerId, string definitionId)
    {
        if (_view is null ||
            _tableCardLayer is null ||
            !IsInstanceValid(_tableCardLayer) ||
            !CardCatalog.TryGet(definitionId, out var definition) ||
            definition is null ||
            definition.EquipSlot is not { } slot)
        {
            return;
        }

        var (glyph, accent) = EquipmentSealStyle(slot);
        var holder = new Control
        {
            Position = GetTreasureSeatCenter(playerId),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _tableCardLayer.AddChild(holder);

        var seal = BuildEquipmentSeal(glyph, accent, new Vector2(116f, 116f));
        holder.AddChild(seal);
        var cardVisual = BuildCardFace(new CardView
        {
            CardId = -1,
            DefinitionId = definition.Id,
            Name = definition.Name,
            Suit = -1,
            Rank = 0,
        });
        cardVisual.Position = new Vector2(-74f, -160f);
        cardVisual.Scale = Vector2.One * 0.62f;
        holder.AddChild(cardVisual);
        var caption = BuildTreasureCaption($"{definition.Name} · 已装备");
        holder.AddChild(caption);

        var tween = holder.CreateTween().SetParallel(true);
        tween.TweenProperty(cardVisual, "modulate:a", 1f, 0.08);
        tween.TweenProperty(cardVisual, "position", new Vector2(-74f, -102f), 0.22)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(cardVisual, "scale", Vector2.One * 0.30f, 0.28)
            .SetDelay(0.38)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(cardVisual, "modulate:a", 0f, 0.22)
            .SetDelay(0.42);
        tween.TweenProperty(seal, "modulate:a", 1f, 0.14);
        tween.TweenProperty(seal, "scale", Vector2.One * 1.10f, 0.32)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(seal, "rotation", Mathf.Tau * 0.6f, 0.82)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(seal, "scale", Vector2.One * 0.90f, 0.32)
            .SetDelay(0.36);
        tween.TweenProperty(seal, "modulate:a", 0f, 0.22)
            .SetDelay(0.82);
        tween.TweenProperty(caption, "modulate:a", 1f, 0.10);
        tween.TweenProperty(caption, "modulate:a", 0f, 0.22)
            .SetDelay(0.78);
        tween.Finished += () =>
        {
            if (IsInstanceValid(holder))
            {
                holder.QueueFree();
            }
        };
    }

    /// <summary>装备效果发动时在拥有者座位播放的印章扩散/光环动画（与安装的落牌动画不同）。</summary>
    private void PlayEquipmentActivateEffect(int playerId, string equipmentId, string actionLabel)
    {
        var view = _view;
        if (view is null ||
            _tableCardLayer is null ||
            !IsInstanceValid(_tableCardLayer) ||
            !CardCatalog.TryGet(equipmentId, out var definition) ||
            definition is null ||
            definition.EquipSlot is not { } slot)
        {
            return;
        }

        var (glyph, accent) = EquipmentSealStyle(slot);
        var holder = new Control
        {
            Position = GetTreasureSeatCenter(playerId),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _tableCardLayer.AddChild(holder);

        var ring = new Panel
        {
            Position = new Vector2(-48f, -48f),
            Size = new Vector2(96f, 96f),
            PivotOffset = new Vector2(48f, 48f),
            Scale = Vector2.One * 0.55f,
            Modulate = new Color(1f, 1f, 1f, 0.9f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var ringStyle = MakePanelStyle(new Color(0f, 0f, 0f, 0f), accent);
        ringStyle.BorderWidthLeft = 3;
        ringStyle.BorderWidthTop = 3;
        ringStyle.BorderWidthRight = 3;
        ringStyle.BorderWidthBottom = 3;
        ringStyle.CornerRadiusTopLeft = 48;
        ringStyle.CornerRadiusTopRight = 48;
        ringStyle.CornerRadiusBottomLeft = 48;
        ringStyle.CornerRadiusBottomRight = 48;
        ring.AddThemeStyleboxOverride("panel", ringStyle);
        holder.AddChild(ring);

        var seal = BuildEquipmentSeal(glyph, accent, new Vector2(90f, 90f));
        holder.AddChild(seal);
        var caption = BuildTreasureCaption(
            $"{ShortPlayerName(view, playerId)} · {definition.Name} · {actionLabel}",
            top: -86f);
        holder.AddChild(caption);

        var tween = holder.CreateTween().SetParallel(true);
        tween.TweenProperty(ring, "scale", Vector2.One * 1.75f, 0.42)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ring, "modulate:a", 0f, 0.42)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(seal, "modulate:a", 1f, 0.08);
        tween.TweenProperty(seal, "scale", Vector2.One * 1.14f, 0.20)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(seal, "scale", Vector2.One * 0.92f, 0.20)
            .SetDelay(0.22);
        tween.TweenProperty(seal, "modulate:a", 0f, 0.18)
            .SetDelay(0.42);
        tween.TweenProperty(caption, "modulate:a", 1f, 0.08);
        tween.TweenProperty(caption, "modulate:a", 0f, 0.20)
            .SetDelay(0.42);
        tween.Finished += () =>
        {
            if (IsInstanceValid(holder))
            {
                holder.QueueFree();
            }
        };
    }

    private void PlayEquipmentActivateSfx(string equipmentId)
    {
        if (!EquipmentActivationSoundFiles.TryGetValue(equipmentId, out var fileName))
        {
            return;
        }

        if (_equipmentActivatePlayer is null || !IsInstanceValid(_equipmentActivatePlayer))
        {
            _equipmentActivatePlayer = new AudioStreamPlayer { VolumeDb = -4f };
            AddChild(_equipmentActivatePlayer);
        }

        if (!_equipmentActivateClips.TryGetValue(fileName, out var clip))
        {
            clip = LoadWavAsset($"res://assets/sfx/{fileName}", fileName);
            if (clip is null)
            {
                return;
            }

            _equipmentActivateClips[fileName] = clip;
        }

        _equipmentActivatePlayer.PitchScale = EquipmentActivationPitch.TryGetValue(equipmentId, out var pitch)
            ? pitch
            : 1.0f;
        _equipmentActivatePlayer.Stream = clip;
        _equipmentActivatePlayer.Play();
    }

    /// <summary>统一的装备效果触发入口（音效 + 座位印章动画）；同件装备 250ms 内去重。</summary>
    private void TriggerEquipmentActivation(int playerId, string equipmentId, string actionLabel)
    {
        if (playerId < 0)
        {
            return;
        }

        var now = Time.GetTicksMsec();
        if (_lastEquipmentActivateAtMs.TryGetValue(equipmentId, out var previous) &&
            now >= previous &&
            now - previous < 250)
        {
            return;
        }

        _lastEquipmentActivateAtMs[equipmentId] = now;
        PlayEquipmentActivateSfx(equipmentId);
        if (EquipmentActivationVoiceIds.Contains(equipmentId) &&
            CardCatalog.TryGet(equipmentId, out var equipmentDef) &&
            equipmentDef is not null &&
            (!_lastEquipmentVoiceAtMs.TryGetValue(equipmentId, out var lastVoiceMs) ||
             now < lastVoiceMs ||
             now - lastVoiceMs >= 1200))
        {
            _lastEquipmentVoiceAtMs[equipmentId] = now;
            PlayVoiceForCard(equipmentDef.Name, isHuman: playerId == _humanPlayerId);
        }
        PlayEquipmentActivateEffect(playerId, equipmentId, actionLabel);
    }

    /// <summary>
    /// 无单独日志的武器效果：按「出杀者当前装备 + 本次使用的牌/目标」推断是否触发。
    /// 青龙偃月刀/贯石斧/寒冰剑/麒麟弓/古锭刀/丈八蛇矛(对方日志)另有显式日志解析；
    /// 这里覆盖诸葛连弩、雌雄双股剑、青釭剑、方天画戟、朱雀羽扇以及玩家自己用丈八蛇矛的当杀。
    /// </summary>
    private void TryPlayEquippedWeaponUseEffects(
        GameView view,
        int playerId,
        string cardName,
        string? variant,
        IReadOnlyList<int>? targetIds)
    {
        if (view is null || cardName is not ("杀" or "火杀" or "雷杀"))
        {
            return;
        }

        var actor = view.Players.FirstOrDefault(player => player.Id == playerId);
        if (actor is null)
        {
            return;
        }

        var weaponCard = actor.Equipment.FirstOrDefault(card => card.Slot == nameof(EquipSlot.Weapon));
        var weaponId = weaponCard?.DefinitionId;
        if (string.IsNullOrEmpty(weaponId))
        {
            return;
        }

        switch (weaponId)
        {
            case "zhuge":
                TriggerEquipmentActivation(playerId, weaponId, "连弩");
                break;
            case "cixiong":
                if (targetIds is { Count: > 0 } &&
                    targetIds.Any(targetId =>
                    {
                        var target = view.Players.FirstOrDefault(player => player.Id == targetId);
                        return target is not null &&
                               GeneralCatalog.IsFemale(actor.GeneralId) != GeneralCatalog.IsFemale(target.GeneralId);
                    }))
                {
                    TriggerEquipmentActivation(playerId, weaponId, "双刃");
                }

                break;
            case "qinggang":
                if (targetIds is { Count: > 0 } &&
                    targetIds.Any(targetId =>
                        view.Players.FirstOrDefault(player => player.Id == targetId)?
                            .Equipment.Any(card => card.Slot == nameof(EquipSlot.Armor)) == true))
                {
                    TriggerEquipmentActivation(playerId, weaponId, "破甲");
                }

                break;
            case "fangtian":
                if (targetIds is { Count: >= 2 })
                {
                    TriggerEquipmentActivation(playerId, weaponId, "横戟");
                }

                break;
            case "zhuque":
                if (variant == "fire" || cardName == "火杀")
                {
                    TriggerEquipmentActivation(playerId, weaponId, "扇火");
                }

                break;
            case "zhangba":
                if (variant == "zhangba")
                {
                    TriggerEquipmentActivation(playerId, weaponId, "矛击");
                }

                break;
        }
    }

    /// <summary>扫描新日志中的装备发动事件（八卦阵/仁王盾/藤甲/白银狮子/古锭刀/青龙偃月刀/贯石斧/寒冰剑/麒麟弓/丈八蛇矛）。</summary>
    private void TryHandleEquipmentActivationLog(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        int playerId;
        string equipmentId;
        string label;
        Match match;
        if ((match = Regex.Match(text, @"^Player (\d+) uses 八卦阵 judgment:")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "bagua";
            label = "判定";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+)'s 仁王盾 prevents ")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "renwang";
            label = "格挡";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+)'s 藤甲 prevents ")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "tengjia";
            label = "减伤";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+) loses 白银狮子 and recovers 1 HP\.")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "baiyin";
            label = "回复";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+)'s 古锭刀 increases damage ")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "guding";
            label = "增伤";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+) uses 青龙偃月刀 to play another ")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "qinglong";
            label = "追击";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+) discards 2 cards for 贯石斧;")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "guanshi";
            label = "强命";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+) uses 寒冰剑 to prevent damage ")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "hanbing";
            label = "寒冰";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+) uses 麒麟弓 to discard player ")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "qilin";
            label = "落马";
        }
        else if ((match = Regex.Match(text, @"^Player (\d+) (?:uses 丈八蛇矛|answers .*with .*丈八蛇矛.*)")).Success)
        {
            playerId = int.Parse(match.Groups[1].Value);
            equipmentId = "zhangba";
            label = "矛击";
        }
        else
        {
            return;
        }

        TriggerEquipmentActivation(playerId, equipmentId, label);
    }
}
