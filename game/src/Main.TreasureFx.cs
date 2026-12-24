using System;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using Sanguosha.Core.Net;

namespace Sanguosha.Game;

/// <summary>
/// 宝物装备【木牛流马】的专属安装 / 发动音效与动画。
/// 安装音由 _equipClips[EquipSlot.Treasure] → equip_treasure.wav 提供；
/// 发动音由 treasure_activate.wav 独立播放器提供；动画统一挂在 _tableCardLayer（不拦截鼠标）。
/// </summary>
public partial class Main
{
    private AudioStreamPlayer? _treasureActivatePlayer;
    private AudioStreamWav? _treasureActivateClip;
    private bool _treasureActivateClipLoaded;
    private Texture2D? _treasureGearTexture;
    private bool _treasureGearLoaded;
    private ulong _lastTreasureActivateSfxMs;

    private Texture2D? GetTreasureGearTexture()
    {
        if (!_treasureGearLoaded)
        {
            _treasureGearLoaded = true;
            _treasureGearTexture = LoadUiTexture("treasure_gear.png");
        }

        return _treasureGearTexture;
    }

    /// <summary>发动木牛流马时播放的齿轮绞盘+机关啪嗒+宝物闪光音（不是安装音）。</summary>
    private void PlayTreasureActivateSfx()
    {
        if (_treasureActivatePlayer is null || !IsInstanceValid(_treasureActivatePlayer))
        {
            _treasureActivatePlayer = new AudioStreamPlayer { VolumeDb = -4f };
            AddChild(_treasureActivatePlayer);
        }

        if (!_treasureActivateClipLoaded)
        {
            _treasureActivateClipLoaded = true;
            _treasureActivateClip = LoadWavAsset(
                "res://assets/sfx/treasure_activate.wav",
                "treasure_activate.wav");
        }

        if (_treasureActivateClip is null)
        {
            return;
        }

        var now = Time.GetTicksMsec();
        if (_lastTreasureActivateSfxMs != 0 &&
            now >= _lastTreasureActivateSfxMs &&
            now - _lastTreasureActivateSfxMs < 250)
        {
            return;
        }

        _lastTreasureActivateSfxMs = now;
        _treasureActivatePlayer.Stream = _treasureActivateClip;
        _treasureActivatePlayer.Play();
    }

    /// <summary>读取新日志里的木牛流马「储牌 / 连同扣置牌移动」事件，播放发动音与动画。</summary>
    private void TryHandleTreasureLog(string text)
    {
        var view = _view;
        if (view is null ||
            _tableCardLayer is null ||
            !IsInstanceValid(_tableCardLayer) ||
            string.IsNullOrEmpty(text))
        {
            return;
        }

        var tuck = Regex.Match(
            text,
            @"^Player (\d+) tucks card (\d+) under \[木牛流马\] \((\d+) tucked\)\.$");
        if (tuck.Success &&
            int.TryParse(tuck.Groups[1].Value, out var playerId) &&
            int.TryParse(tuck.Groups[2].Value, out var cardId) &&
            int.TryParse(tuck.Groups[3].Value, out var tuckedCount))
        {
            CardView? card = null;
            if (view.KnownCards.TryGetValue(cardId, out var known))
            {
                card = known;
            }
            else
            {
                card = view.Hand.FirstOrDefault(candidate => candidate.CardId == cardId);
            }

            PlayTreasureActivateSfx();
            PlayVoiceForCard("木牛流马", isHuman: playerId == _humanPlayerId);
            PlayTreasureTuckEffect(playerId, card, tuckedCount);
            return;
        }

        var move = Regex.Match(
            text,
            @"^Player (\d+) moves \[木牛流马\] \(with (\d+) tucked card\(s\)\) to player (\d+)\.$");
        if (move.Success &&
            int.TryParse(move.Groups[1].Value, out var sourceId) &&
            int.TryParse(move.Groups[2].Value, out var carriedCount) &&
            int.TryParse(move.Groups[3].Value, out var targetId))
        {
            PlayTreasureMoveEffect(sourceId, targetId, carriedCount);
        }
    }

    private TextureRect? BuildTreasureGearVisual(Vector2 size)
    {
        var texture = GetTreasureGearTexture();
        if (texture is null)
        {
            return null;
        }

        return new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Position = -size / 2f,
            Size = size,
            PivotOffset = size / 2f,
            Scale = Vector2.One * 0.4f,
            Modulate = new Color(1f, 0.93f, 0.78f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    private static Label BuildTreasureCaption(string text, float top = -122f)
    {
        var label = new Label
        {
            Text = text,
            Position = new Vector2(-150f, top),
            Size = new Vector2(300f, 24f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.58f));
        label.AddThemeConstantOverride("outline_size", 6);
        label.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.015f, 0.01f, 0.96f));
        return label;
    }

    private Vector2 GetTreasureSeatCenter(int playerId)
    {
        if (_seatPanels.TryGetValue(playerId, out var seat) && IsInstanceValid(seat))
        {
            return seat.Position + seat.Size * 0.5f;
        }

        return new Vector2(618f, 360f);
    }

    /// <summary>安装动画：木牛流马卡面落到座位上，齿轮旋转、收紧并收纳进座位，标题「已装备」。</summary>
    private void PlayTreasureInstallEffect(int playerId)
    {
        if (_view is null || _tableCardLayer is null || !IsInstanceValid(_tableCardLayer))
        {
            return;
        }

        var center = GetTreasureSeatCenter(playerId);
        var holder = new Control
        {
            Position = center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _tableCardLayer.AddChild(holder);

        var gear = BuildTreasureGearVisual(new Vector2(118f, 118f));
        if (gear is not null)
        {
            holder.AddChild(gear);
        }

        var cardVisual = BuildCardFace(new CardView
        {
            CardId = -1,
            DefinitionId = "muniu",
            Name = "木牛流马",
            Suit = -1,
            Rank = 0,
        });
        cardVisual.Position = new Vector2(-74f, -160f);
        cardVisual.Scale = Vector2.One * 0.62f;
        holder.AddChild(cardVisual);
        var caption = BuildTreasureCaption("木牛流马 · 已装备");
        holder.AddChild(caption);

        var tween = holder.CreateTween().SetParallel(true);
        tween.TweenProperty(cardVisual, "modulate:a", 1f, 0.08);
        tween.TweenProperty(cardVisual, "position", new Vector2(-74f, -102f), 0.22)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(cardVisual, "scale", Vector2.One * 0.30f, 0.28)
            .SetDelay(0.40)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(cardVisual, "modulate:a", 0f, 0.22)
            .SetDelay(0.44);
        if (gear is not null)
        {
            tween.TweenProperty(gear, "modulate:a", 1f, 0.14);
            tween.TweenProperty(gear, "scale", Vector2.One * 1.10f, 0.32)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(gear, "rotation", Mathf.Tau * 1.25f, 0.86)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(gear, "scale", Vector2.One * 0.92f, 0.34)
                .SetDelay(0.36);
            tween.TweenProperty(gear, "modulate:a", 0f, 0.22)
                .SetDelay(0.82);
        }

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

    private void PlayTreasureTuckEffect(int playerId, int cardId, int tuckedCount)
    {
        var view = _view;
        if (view is null)
        {
            return;
        }

        CardView? card = null;
        if (view.KnownCards.TryGetValue(cardId, out var known))
        {
            card = known;
        }
        else
        {
            card = view.Hand.FirstOrDefault(candidate => candidate.CardId == cardId);
        }

        PlayTreasureTuckEffect(playerId, card, tuckedCount);
    }

    /// <summary>发动动画：手牌飞入座位上的木牛流马，齿轮旋转并吞入卡牌，标题「储牌」。</summary>
    private void PlayTreasureTuckEffect(int playerId, CardView? card, int tuckedCount)
    {
        var view = _view;
        if (view is null || _tableCardLayer is null || !IsInstanceValid(_tableCardLayer))
        {
            return;
        }

        var seatCenter = GetTreasureSeatCenter(playerId);
        var destination = seatCenter + new Vector2(0f, 12f);
        var source = playerId == _humanPlayerId && _handFlow is not null && IsInstanceValid(_handFlow)
            ? _handFlow.Position + new Vector2(_handFlow.Size.X * 0.5f, 150f)
            : seatCenter + new Vector2(0f, -94f);
        var holder = new Control
        {
            Position = destination,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _tableCardLayer.AddChild(holder);

        var gear = BuildTreasureGearVisual(new Vector2(92f, 92f));
        if (gear is not null)
        {
            holder.AddChild(gear);
        }

        var cardVisual = BuildCollectCardVisual(card);
        cardVisual.Position = source - destination - new Vector2(74f, 102f);
        cardVisual.Scale = Vector2.One * 0.52f;
        cardVisual.Rotation = 0.10f;
        cardVisual.Modulate = new Color(1f, 1f, 1f, 0f);
        holder.AddChild(cardVisual);
        var countText = tuckedCount > 0 ? $"（{tuckedCount}）" : string.Empty;
        var caption = BuildTreasureCaption($"你 · 木牛流马 储牌{countText}");
        if (playerId != _humanPlayerId)
        {
            caption.Text = $"{ShortPlayerName(view, playerId)} · 木牛流马 储牌{countText}";
        }

        holder.AddChild(caption);

        var tween = holder.CreateTween().SetParallel(true);
        tween.TweenProperty(cardVisual, "modulate:a", 1f, 0.06);
        tween.TweenProperty(cardVisual, "position", new Vector2(-74f, -102f), 0.36)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(cardVisual, "scale", Vector2.One * 0.34f, 0.36)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(cardVisual, "rotation", 0f, 0.36);
        tween.TweenProperty(cardVisual, "modulate:a", 0f, 0.16)
            .SetDelay(0.32);
        if (gear is not null)
        {
            tween.TweenProperty(gear, "modulate:a", 1f, 0.12);
            tween.TweenProperty(gear, "scale", Vector2.One * 1.0f, 0.22)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(gear, "rotation", Mathf.Tau * 1.5f, 0.64)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(gear, "scale", Vector2.One * 0.72f, 0.22)
                .SetDelay(0.54);
            tween.TweenProperty(gear, "modulate:a", 0f, 0.20)
                .SetDelay(0.64);
        }

        tween.TweenProperty(caption, "modulate:a", 1f, 0.10);
        tween.TweenProperty(caption, "modulate:a", 0f, 0.22)
            .SetDelay(0.62);
        tween.Finished += () =>
        {
            if (IsInstanceValid(holder))
            {
                holder.QueueFree();
            }
        };
    }

    /// <summary>发动后把木牛流马连同扣置牌交给其他角色：齿轮+标题沿弧线飞到目标座位。</summary>
    private void PlayTreasureMoveEffect(int sourceId, int targetId, int carriedCount)
    {
        var view = _view;
        if (view is null || _tableCardLayer is null || !IsInstanceValid(_tableCardLayer))
        {
            return;
        }

        var start = GetTreasureSeatCenter(sourceId);
        var end = GetTreasureSeatCenter(targetId);
        var holder = new Control
        {
            Position = start,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _tableCardLayer.AddChild(holder);
        var gear = BuildTreasureGearVisual(new Vector2(88f, 88f));
        if (gear is not null)
        {
            holder.AddChild(gear);
        }

        var caption = BuildTreasureCaption(
            $"{ShortPlayerName(view, sourceId)} → {ShortPlayerName(view, targetId)} · 木牛流马 转运 ×{carriedCount}",
            top: -76f);
        holder.AddChild(caption);

        var midpoint = start + (end - start) * 0.45f + new Vector2(0f, -84f);
        var moveTween = holder.CreateTween();
        moveTween.TweenProperty(holder, "position", midpoint, 0.24)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        moveTween.TweenProperty(holder, "position", end, 0.34)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut);
        moveTween.Finished += () =>
        {
            if (IsInstanceValid(holder))
            {
                holder.QueueFree();
            }
        };

        var fxTween = holder.CreateTween().SetParallel(true);
        if (gear is not null)
        {
            fxTween.TweenProperty(gear, "modulate:a", 1f, 0.10);
            fxTween.TweenProperty(gear, "scale", Vector2.One * 1.0f, 0.20)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            fxTween.TweenProperty(gear, "rotation", Mathf.Tau * 1.5f, 0.58)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            fxTween.TweenProperty(gear, "modulate:a", 0f, 0.20)
                .SetDelay(0.38);
        }

        fxTween.TweenProperty(caption, "modulate:a", 1f, 0.08);
        fxTween.TweenProperty(caption, "modulate:a", 0f, 0.20)
            .SetDelay(0.38);
    }
}
