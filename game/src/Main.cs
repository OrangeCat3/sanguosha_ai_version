using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Sanguosha.Core.Ai;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;
using Sanguosha.Core.Skills;

namespace Sanguosha.Game;

/// <summary>
/// Godot prototype: local play against bots, TCP host lobby, and TCP client.
/// The host engine is authoritative; local and client UIs both render GameView snapshots.
/// </summary>
public partial class Main : Control
{
    private enum UiMode
    {
        Menu,
        Local,
        HostLobby,
        HostGame,
        ClientConnecting,
        ClientGame,
    }

    // 座位面板的统一尺寸：其他玩家 184×214，自己 248×284。
    // 所有座位布局、目标高亮遮罩与飘字偏移都引用这两个常量，避免硬编码尺寸漂移。
    private static readonly Vector2 OpponentSeatSize = new Vector2(184, 214);
    private static readonly Vector2 SelfSeatSize = new Vector2(248, 284);

    private UiMode _mode = UiMode.Menu;
    private int _generation;
    private bool _isHostMode;
    private const int AiDecisionDelayMs = 900;
    private const double AiUiRefreshInterval = 0.12;
    private double _aiUiRefreshAccumulator;
    private string? _lastAiRefreshSignature;

    private GameEngine? _engine;
    private HostedGameSession? _hostedSession;
    private NetworkLobby? _lobby;
    private RemoteGameClient? _remoteClient;
    private CancellationTokenSource? _sessionCts;
    private CancellationTokenSource? _acceptCts;
    private CancellationTokenSource? _reconnectCts;
    private string? _reconnectToken;
    private string _lastHost = "127.0.0.1";
    private int _lastPort = 7777;
    private readonly List<string> _lobbyNames = [];

    private GameView? _view;
    private int _humanPlayerId;
    private DecisionRequest? _pendingRequest;
    private TaskCompletionSource<PlayerDecision>? _pendingDecision;
    private readonly HashSet<int> _selectedCards = [];
    private int _nextSeed = 20261220;
    private string? _errorText;

    private Button _menuButton = null!;
    private Label _statusLabel = null!;
    private PanelContainer _menuPanel = null!;
    private Label _menuStatusLabel = null!;
    private LineEdit _addressEdit = null!;
    private Button _startHostButton = null!;
    private Button _reconnectButton = null!;
    private OptionButton _generalSelect = null!;
    private string[] _generalIds = [];
    private string _selectedGeneralId = "sunquan";
    private OptionButton _playerCountSelect = null!;
    private int _playerCount = 5;
    private AudioStreamPlayer _sfxPlayer = null!;
    private AudioStreamWav _clickSound = null!;
    private AudioStreamPlayer _luckSfxPlayer = null!;
    private AudioStreamWav _luckShuffleSound = null!;
    private AudioStreamWav _damageSound = null!;
    private AudioStreamWav _victorySound = null!;
    private AudioStreamPlayer _voicePlayer = null!;
    private readonly Dictionary<string, AudioStreamWav> _voiceClips = [];
    private readonly Queue<string> _voiceQueue = [];
    private const int MaxQueuedVoices = 3;
    private AudioStreamPlayer _equipSfxPlayer = null!;
    private readonly Dictionary<EquipSlot, AudioStreamWav> _equipClips = [];
    private AudioStreamWav? _bowSfxClip;
    private AudioStreamPlayer _hpSfxPlayer = null!;
    private AudioStreamWav? _damageHitClip;
    private AudioStreamWav? _healClip;
    private AudioStreamPlayer _skillVoicePlayer = null!;
    private readonly Dictionary<string, AudioStreamWav> _skillVoiceClips = [];
    private readonly Queue<string> _skillVoiceQueue = [];
    private readonly Dictionary<string, ulong> _lastSkillVoiceAtMs = [];
    private string? _currentSkillVoiceName;
    private bool _skillVoiceGapPending;
    private int _skillVoiceGapSerial;
    private const int MaxQueuedSkillVoices = 4;
    private const double SkillVoiceGapSeconds = 0.45;
    private const ulong SkillVoiceLogCooldownMs = 900;
    private static readonly HashSet<string> KnownSkillNames = BuildKnownSkillNames();
    private GameWinner _announcedWinner = GameWinner.None;
    private readonly Dictionary<int, int> _lastHps = [];
    private Node3D? _tallyPivot;
    private Control? _tallyPreview;
    private Texture2D? _uiTableBackground;
    private Texture2D? _uiCommandPanel;
    private Texture2D? _uiCardFace;
    private Texture2D? _uiCardBack;
    private Texture2D? _magatamaFull;
    private Texture2D? _magatamaEmpty;
    private readonly Dictionary<string, Texture2D?> _uiPortraits = [];
    private readonly Dictionary<string, Texture2D?> _cardArtCache = [];
    private Label _handTitleLabel = null!;
    private Label _deckCountLabel = null!;
    private Label _discardCountLabel = null!;
    private HFlowContainer? _skillBar;
    private PanelContainer? _generalPreview;
    private int? _generalPreviewPlayerId;
    private int _generalPreviewSerial;
    private readonly Dictionary<int, Control> _seatPanels = [];
    private int? _lastCurrentPlayerId;
    private readonly List<int> _lastHandCardIds = [];
    private Control? _victoryBanner;
    private Control _gameArea = null!;
    private Control _seatLayer = null!;
    private TableGuideLayer _tableGuideLayer = null!;
    private Control _tableCardLayer = null!;
    private readonly List<Control> _tableCards = [];
    private readonly Dictionary<int, Control> _tableCardHolders = [];
    private readonly Dictionary<Control, Tween> _tableLayoutTweens = [];
    private int? _tableTurnNumber;
    private int _lastLogCount;
    private int? _skipNullificationTurnNumber;
    private DecisionRequest? _autoDeclinedRequest;
    private Label _promptLabel = null!;
    private VBoxContainer _promptOptions = null!;
    private PanelContainer _promptPanel = null!;
    private ScrollContainer _promptScroll = null!;
    private PanelContainer _playBar = null!;
    private Label _playBarLabel = null!;
    private HBoxContainer _playBarActions = null!;
    private PlayPhaseRequest? _activePlayRequest;
    private readonly List<int> _selectedHandCardIds = [];
    private readonly List<int> _selectedTargetIds = [];
    private string? _selectedModeKey;
    private string? _playNotice;
    private Control _handFlow = null!;
    private Label _logLabel = null!;

    public override void _Ready()
    {
        Theme = BuildTheme();
        BuildLayout();
        BuildAudio();
        EnterMenu();
    }

    private void BuildAudio()
    {
        _sfxPlayer = new AudioStreamPlayer { VolumeDb = -7f };
        AddChild(_sfxPlayer);
        _clickSound = BuildToneSequence((660f, 0.05f, 0.3f));
        // 手气卡「洗牌」音效：四声由高到低的轻快拨牌音，独立播放器以免被 ResolveDecision 的点击音截断。
        _luckShuffleSound = BuildToneSequence(
            (880f, 0.03f, 0.2f),
            (1046.5f, 0.03f, 0.2f),
            (784f, 0.04f, 0.22f),
            (987.77f, 0.055f, 0.2f));
        _luckSfxPlayer = new AudioStreamPlayer { VolumeDb = -8f };
        AddChild(_luckSfxPlayer);
        _damageSound = BuildToneSequence((220f, 0.08f, 0.42f), (130f, 0.13f, 0.42f));
        _victorySound = BuildToneSequence(
            (523.25f, 0.11f, 0.35f),
            (659.25f, 0.11f, 0.35f),
            (783.99f, 0.11f, 0.35f),
            (1046.5f, 0.28f, 0.4f));
        _voicePlayer = new AudioStreamPlayer { VolumeDb = -1f };
        AddChild(_voicePlayer);
        _voicePlayer.Finished += PlayNextQueuedVoice;
        LoadVoiceClips();
        _equipSfxPlayer = new AudioStreamPlayer { VolumeDb = -6f };
        AddChild(_equipSfxPlayer);
        LoadEquipClips();
        _hpSfxPlayer = new AudioStreamPlayer { VolumeDb = -3f };
        AddChild(_hpSfxPlayer);
        LoadHealthClips();
        // 武将发动技能时的角色台词：独立播放器/队列，不与卡牌报牌语音互相打断。
        _skillVoicePlayer = new AudioStreamPlayer { VolumeDb = -2f };
        AddChild(_skillVoicePlayer);
        _skillVoicePlayer.Finished += PlayNextQueuedSkillVoice;
        LoadSkillVoiceClips();
    }

    private static bool TryReadAssetBytes(string resPath, out byte[] bytes)
    {
        if (Godot.FileAccess.FileExists(resPath))
        {
            bytes = Godot.FileAccess.GetFileAsBytes(resPath);
            if (bytes.Length > 0)
            {
                return true;
            }
        }

        var path = ProjectSettings.GlobalizePath(resPath);
        if (System.IO.File.Exists(path))
        {
            bytes = System.IO.File.ReadAllBytes(path);
            if (bytes.Length > 0)
            {
                return true;
            }
        }

        bytes = [];
        return false;
    }

    internal static AudioStreamWav? LoadWavAsset(string resPath, string label)
    {
        try
        {
            if (Godot.FileAccess.FileExists(resPath))
            {
                var bytes = Godot.FileAccess.GetFileAsBytes(resPath);
                if (bytes.Length > 0)
                {
                    var fromBuffer = AudioStreamWav.LoadFromBuffer(bytes);
                    if (fromBuffer is not null)
                    {
                        return fromBuffer;
                    }
                }
            }

            var path = ProjectSettings.GlobalizePath(resPath);
            if (System.IO.File.Exists(path))
            {
                return AudioStreamWav.LoadFromFile(path);
            }
        }
        catch (Exception exception)
        {
            GD.PushWarning($"无法加载音频 {label}: {exception.Message}");
        }

        return null;
    }

    private static Texture2D? LoadTextureAsset(string resPath)
    {
        if (TryReadAssetBytes(resPath, out var bytes))
        {
            var image = new Image();
            var error = resPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                ? image.LoadPngFromBuffer(bytes)
                : resPath.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
                    ? image.LoadWebpFromBuffer(bytes)
                    : image.LoadJpgFromBuffer(bytes);
            if (error == Error.Ok && !image.IsEmpty())
            {
                return ImageTexture.CreateFromImage(image);
            }
        }

        var path = ProjectSettings.GlobalizePath(resPath);
        if (!System.IO.File.Exists(path))
        {
            return null;
        }

        var fallback = Image.LoadFromFile(path);
        if (fallback is null || fallback.IsEmpty())
        {
            return null;
        }

        return ImageTexture.CreateFromImage(fallback);
    }

    private void LoadVoiceClips()
    {
        foreach (var definition in CardCatalog.All)
        {
            var clip = LoadWavAsset($"res://assets/voice/{definition.Id}.wav", $"{definition.Id}.wav");
            if (clip is not null)
            {
                _voiceClips[definition.Name] = clip;
            }
        }
    }

    private static string? VoiceKeyForCardName(string? cardName) => cardName;

    private static string? VoiceKeyForChoose(ChooseCardsRequest choose, string cardName)
    {
        if (choose.Prompt.Contains("【无懈可击】", StringComparison.Ordinal))
        {
            return "无懈可击";
        }

        if (choose.Prompt.Contains("【闪】", StringComparison.Ordinal))
        {
            return "闪";
        }

        if (choose.Prompt.Contains("【杀】", StringComparison.Ordinal))
        {
            return "杀";
        }

        if (choose.Prompt.Contains("【桃】", StringComparison.Ordinal))
        {
            return "桃";
        }

        return VoiceKeyForCardName(cardName);
    }

    private void LoadEquipClips()
    {
        var slots = new (EquipSlot Slot, string FileName)[]
        {
            (EquipSlot.Weapon, "equip_weapon.wav"),
            (EquipSlot.Armor, "equip_armor.wav"),
            (EquipSlot.OffensiveHorse, "equip_offensive_horse.wav"),
            (EquipSlot.DefensiveHorse, "equip_defensive_horse.wav"),
            (EquipSlot.Treasure, "equip_treasure.wav"),
        };
        foreach (var (slot, fileName) in slots)
        {
            var clip = LoadWavAsset($"res://assets/sfx/{fileName}", fileName);
            if (clip is not null)
            {
                _equipClips[slot] = clip;
            }
        }

        _bowSfxClip = LoadWavAsset("res://assets/sfx/equip_weapon_bow.wav", "equip_weapon_bow.wav");
    }

    private void PlayEquipSfxForCardName(string? cardName)
    {
        if (_equipSfxPlayer is null || string.IsNullOrEmpty(cardName))
        {
            return;
        }

        var definition = CardCatalog.All.FirstOrDefault(candidate => candidate.Name == cardName);
        if (definition is not { Category: CardCategory.Equipment, EquipSlot: { } slot } ||
            !_equipClips.TryGetValue(slot, out var clip))
        {
            return;
        }

        if ((definition.Id is "qilin" or "zhuge") && _bowSfxClip is not null)
        {
            clip = _bowSfxClip;
        }

        _equipSfxPlayer.Stream = clip;
        _equipSfxPlayer.Play();
    }

    private void LoadHealthClips()
    {
        foreach (var damage in new[] { true, false })
        {
            var fileName = damage ? "damage.wav" : "heal.wav";
            var clip = LoadWavAsset($"res://assets/sfx/{fileName}", fileName);
            if (clip is null)
            {
                continue;
            }

            if (damage)
            {
                _damageHitClip = clip;
            }
            else
            {
                _healClip = clip;
            }
        }
    }

    private void PlayHpSfx(bool isDamage)
    {
        var clip = isDamage ? _damageHitClip : _healClip;
        if (_hpSfxPlayer is null || clip is null)
        {
            if (isDamage)
            {
                PlaySound(_damageSound);
            }

            return;
        }

        _hpSfxPlayer.Stream = clip;
        _hpSfxPlayer.Play();
    }

    private void PlayVoiceForCard(string? cardName, bool isHuman)
    {
        if (_voicePlayer is null ||
            string.IsNullOrEmpty(cardName) ||
            !_voiceClips.TryGetValue(cardName, out var clip))
        {
            return;
        }

        if (isHuman)
        {
            _voiceQueue.Clear();
            _voicePlayer.Stop();
            _voicePlayer.Stream = clip;
            _voicePlayer.Play();
            return;
        }

        if (!_voicePlayer.Playing)
        {
            _voicePlayer.Stream = clip;
            _voicePlayer.Play();
        }
        else if (_voiceQueue.Count < MaxQueuedVoices)
        {
            _voiceQueue.Enqueue(cardName);
        }
    }

    private void PlayNextQueuedVoice()
    {
        if (_voicePlayer is null || _voiceQueue.Count == 0)
        {
            return;
        }

        var next = _voiceQueue.Dequeue();
        if (_voiceClips.TryGetValue(next, out var clip))
        {
            _voicePlayer.Stream = clip;
            _voicePlayer.Play();
        }
        else
        {
            PlayNextQueuedVoice();
        }
    }

    private void LoadSkillVoiceClips()
    {
        foreach (var name in KnownSkillNames)
        {
            var clip = LoadWavAsset($"res://assets/voice/skills/{name}.wav", $"{name}.wav");
            if (clip is not null)
            {
                _skillVoiceClips[name] = clip;
            }
        }
    }

    /// <summary>发动技能时的武将台词；主动技由玩家点击立即播放，AI/被动技从新增日志识别后入队播放。</summary>
    private void PlaySkillVoice(string? skillName, bool isHuman, bool fromLog = false)
    {
        if (_skillVoicePlayer is null || string.IsNullOrWhiteSpace(skillName))
        {
            return;
        }

        var name = skillName.Trim().Trim('[', ']');
        if (!_skillVoiceClips.TryGetValue(name, out var clip))
        {
            return;
        }

        // 正在播放/已排队的同一技能不重复入队（如乱武、遗计一次发动产生多行日志）。
        if (fromLog && (_currentSkillVoiceName == name || _skillVoiceQueue.Contains(name)))
        {
            return;
        }

        var now = Time.GetTicksMsec();
        if (fromLog && _lastSkillVoiceAtMs.TryGetValue(name, out var lastLog))
        {
            var elapsed = now >= lastLog ? now - lastLog : 0;
            // 主动技按钮已经即时播报时，主循环稍后读到同一次发动的引擎日志不再叠播。
            if (elapsed < SkillVoiceLogCooldownMs)
            {
                return;
            }
        }
        else if (!fromLog && _lastSkillVoiceAtMs.TryGetValue(name, out var lastUi) &&
                 now >= lastUi && now - lastUi < 180)
        {
            return;
        }

        _lastSkillVoiceAtMs[name] = now;
        // 只有玩家主动点击技能/转化技时才立即插播；日志触发的台词（包括人类自己的被动技）
        // 必须进入队列，不能抢断正在播报的其他角色台词。
        if (isHuman && !fromLog)
        {
            _skillVoiceQueue.Clear();
            _skillVoicePlayer.Stop();
            StartSkillVoice(name, clip);
            return;
        }

        if (!_skillVoicePlayer.Playing && !_skillVoiceGapPending && _currentSkillVoiceName is null)
        {
            StartSkillVoice(name, clip);
        }
        else if (_currentSkillVoiceName != name &&
                 !_skillVoiceQueue.Contains(name) &&
                 _skillVoiceQueue.Count < MaxQueuedSkillVoices)
        {
            _skillVoiceQueue.Enqueue(name);
        }
    }

    private void StartSkillVoice(string name, AudioStreamWav clip)
    {
        _currentSkillVoiceName = name;
        _skillVoiceGapPending = false;
        _skillVoiceGapSerial++;
        _skillVoicePlayer.Stream = clip;
        _skillVoicePlayer.Play();
    }

    private void PlayNextQueuedSkillVoice()
    {
        if (_skillVoicePlayer is null || _skillVoicePlayer.Playing)
        {
            return;
        }

        _currentSkillVoiceName = null;
        if (_skillVoiceQueue.Count == 0)
        {
            _skillVoiceGapPending = false;
            return;
        }

        // 两名及以上角色先后发动技能时，上一条台词播放完毕后再留出 0.45 秒气口，
        // 避免两个人声首尾贴死或叠在一起。
        _skillVoiceGapPending = true;
        _skillVoiceGapSerial++;
        var serial = _skillVoiceGapSerial;
        GetTree().CreateTimer(SkillVoiceGapSeconds).Timeout += () =>
        {
            if (!IsInsideTree() || serial != _skillVoiceGapSerial)
            {
                return;
            }

            _skillVoiceGapPending = false;
            StartNextQueuedSkillVoice();
        };
    }

    private void StartNextQueuedSkillVoice()
    {
        if (_skillVoicePlayer is null || _skillVoicePlayer.Playing || _skillVoiceGapPending)
        {
            return;
        }

        while (_skillVoiceQueue.Count > 0)
        {
            var next = _skillVoiceQueue.Dequeue();
            if (_skillVoiceClips.TryGetValue(next, out var clip))
            {
                StartSkillVoice(next, clip);
                return;
            }
        }
    }

    private static HashSet<string> BuildKnownSkillNames()
    {
        var names = new HashSet<string>(
            GeneralCatalog.All.SelectMany(general => general.Skills),
            StringComparer.Ordinal);
        foreach (var name in SkillRegistry.TriggerSkillNames)
        {
            names.Add(name);
        }

        // 由觉醒技授予/装备技能生成、未出现在武将初始技能表中的技能名。
        names.Add("急袭");
        names.Add("极略");
        names.Add("木牛流马");
        return names;
    }

    private static string? SkillNameForVariant(string? variant)
    {
        if (string.IsNullOrEmpty(variant))
        {
            return null;
        }

        if (variant.StartsWith("guhuo:", StringComparison.Ordinal))
        {
            return "蛊惑";
        }

        return variant switch
        {
            "wusheng" => "武圣",
            "longdan" => "龙胆",
            "wushen" => "武神",
            "qixi" => "奇袭",
            "guose" => "国色",
            "lianhuan" => "连环",
            "huoji" => "火计",
            "shuangxiong" => "双雄",
            "duanliang" => "断粮",
            "jiuchi" => "酒池",
            "luanji" => "乱击",
            "longhun" => "龙魂",
            _ => null,
        };
    }

    private void PlaySkillVoiceForPlayOption(PlayOption option)
    {
        if (option.Kind == PlayOptionKind.UseSkill)
        {
            PlaySkillVoice(option.SkillId, isHuman: true);
            return;
        }

        if (option.Kind == PlayOptionKind.UseCard)
        {
            var skillName = SkillNameForVariant(option.Variant);
            if (skillName is not null)
            {
                PlaySkillVoice(skillName, isHuman: true);
            }
        }
    }

    /// <summary>从引擎日志识别 AI/被动/觉醒技并播放对应角色的台词。</summary>
    private void TryPlaySkillVoiceFromLog(string text)
    {
        if (_skillVoicePlayer is null || string.IsNullOrEmpty(text))
        {
            return;
        }

        var skillName = (string?)null;
        foreach (Match match in Regex.Matches(text, @"\[([^\[\]]{1,12})\]"))
        {
            var candidate = match.Groups[1].Value;
            if (KnownSkillNames.Contains(candidate))
            {
                skillName = candidate;
                break;
            }
        }

        if (skillName is null)
        {
            return;
        }

        var speaker = Regex.Match(text, @"^Player (\d+) ");
        var isHuman = speaker.Success &&
                      int.TryParse(speaker.Groups[1].Value, out var playerId) &&
                      playerId == _humanPlayerId;
        PlaySkillVoice(skillName, isHuman, fromLog: true);
    }

    private void PlaySound(AudioStreamWav sound)
    {
        if (_sfxPlayer is null || sound is null)
        {
            return;
        }

        _sfxPlayer.Stream = sound;
        _sfxPlayer.Play();
    }

    /// <summary>开局手气卡换牌时的洗牌反馈音；使用独立播放器，不打断随后的按钮点击音。</summary>
    private void PlayLuckCardShuffleSfx()
    {
        if (_luckSfxPlayer is null || _luckShuffleSound is null)
        {
            return;
        }

        _luckSfxPlayer.Stream = _luckShuffleSound;
        _luckSfxPlayer.Play();
    }

    /// <summary>Original synthesized sound effects (no external audio assets).</summary>
    private static AudioStreamWav BuildToneSequence(
        params (float Frequency, float Seconds, float Amplitude)[] notes)
    {
        const int sampleRate = 22050;
        var totalSamples = notes.Sum(note => (int)(note.Seconds * sampleRate));
        var data = new byte[totalSamples * 2];
        var offset = 0;
        foreach (var note in notes)
        {
            var count = (int)(note.Seconds * sampleRate);
            var attackSamples = Math.Max(1, (int)(0.008f * sampleRate));
            var releaseSamples = Math.Max(1, (int)(0.02f * sampleRate));
            for (var i = 0; i < count; i++)
            {
                var envelope = Math.Min(1.0, i / (double)attackSamples) *
                               Math.Min(1.0, (count - i) / (double)releaseSamples);
                var sample = Math.Sin(2.0 * Math.PI * note.Frequency * i / sampleRate) *
                             note.Amplitude * envelope;
                var value = (short)(Math.Clamp(sample, -1.0, 1.0) * short.MaxValue * 0.6);
                data[offset * 2] = (byte)(value & 0xff);
                data[offset * 2 + 1] = (byte)((value >> 8) & 0xff);
                offset++;
            }
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Stereo = false,
            Data = data,
        };
    }

    /// <summary>
    /// Loads the original Tripo-generated bronze tiger tally (GLB) at runtime and shows it as a
    /// slowly rotating 3D collectible in the menu. Returns null when the asset is absent.
    /// </summary>
    private Control? BuildTallyPreview()
    {
        const string resPath = "res://assets/models/tiger_tally.glb";
        var document = new GltfDocument();
        var state = new GltfState();
        Error loadError;
        if (TryReadAssetBytes(resPath, out var bytes))
        {
            loadError = document.AppendFromBuffer(bytes, string.Empty, state);
        }
        else
        {
            var path = ProjectSettings.GlobalizePath(resPath);
            if (!System.IO.File.Exists(path))
            {
                return null;
            }

            loadError = document.AppendFromFile(path, state);
        }

        if (loadError != Error.Ok)
        {
            return null;
        }

        var generated = document.GenerateScene(state);
        if (generated is not Node3D model)
        {
            return null;
        }

        var bounds = new Aabb();
        var hasBounds = false;
        CollectModelBounds(model, Transform3D.Identity, ref bounds, ref hasBounds);
        if (!hasBounds)
        {
            return null;
        }

        var center = bounds.GetCenter();
        var maxSide = Math.Max(bounds.Size.X, Math.Max(bounds.Size.Y, bounds.Size.Z));
        var scale = 1.25f / Math.Max(maxSide, 0.001f);
        var bronze = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.47f, 0.31f, 0.13f),
            Metallic = 0.65f,
            Roughness = 0.36f,
        };
        foreach (var child in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is MeshInstance3D meshInstance)
            {
                meshInstance.MaterialOverride = bronze;
            }
        }

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 0);
        var container = new SubViewportContainer
        {
            Stretch = true,
            CustomMinimumSize = new Vector2(0, 230),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        box.AddChild(container);
        var viewport = new SubViewport
        {
            Size = new Vector2I(720, 230),
            OwnWorld3D = true,
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Msaa3D = Viewport.Msaa.Msaa4X,
        };
        container.AddChild(viewport);
        var stage = new Node3D();
        viewport.AddChild(stage);

        _tallyPivot = new Node3D();
        _tallyPivot.Scale = Vector3.One * scale;
        _tallyPivot.Position = -center * scale;
        stage.AddChild(_tallyPivot);
        _tallyPivot.AddChild(model);

        var cameraPosition = new Vector3(0f, 0.3f, 2.7f);
        var camera = new Camera3D
        {
            Fov = 36f,
            Current = true,
            Transform = new Transform3D(
                Basis.LookingAt(-cameraPosition, Vector3.Up),
                cameraPosition),
        };
        stage.AddChild(camera);
        stage.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-38f, 28f, 0f),
            LightEnergy = 1.35f,
            LightColor = new Color(1f, 0.91f, 0.77f),
        });
        stage.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(24f, -140f, 0f),
            LightEnergy = 0.45f,
            LightColor = new Color(0.55f, 0.68f, 1f),
        });
        stage.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.055f, 0.075f, 0.105f, 1f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.45f, 0.5f, 0.6f),
                AmbientLightEnergy = 0.5f,
            },
        });

        var caption = new Label
        {
            Text = "原创 3D 藏品 · 青铜虎符（Tripo 生成）",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        caption.AddThemeFontSizeOverride("font_size", 13);
        caption.AddThemeColorOverride("font_color", new Color(0.72f, 0.75f, 0.82f));
        box.AddChild(caption);
        return box;
    }

    private static void CollectModelBounds(
        Node node,
        Transform3D parentTransform,
        ref Aabb bounds,
        ref bool hasBounds)
    {
        var localTransform = node is Node3D node3D ? node3D.Transform : Transform3D.Identity;
        var combined = parentTransform * localTransform;
        if (node is MeshInstance3D mesh)
        {
            var transformed = combined * mesh.GetAabb();
            bounds = hasBounds ? bounds.Merge(transformed) : transformed;
            hasBounds = true;
        }

        foreach (var child in node.GetChildren())
        {
            CollectModelBounds(child, combined, ref bounds, ref hasBounds);
        }
    }

    public override void _Process(double delta)
    {
        if (_tallyPivot is not null && _tallyPreview is not null && _tallyPreview.IsVisibleInTree())
        {
            _tallyPivot.RotateY((float)delta * 0.45f);
        }

        if (_tableGuideLayer is not null && IsInstanceValid(_tableGuideLayer))
        {
            _tableGuideLayer.Tick((float)delta);
        }

        TickDecisionTimer(delta);

        if (_engine is not null &&
            (_mode == UiMode.Local || _mode == UiMode.HostGame) &&
            _pendingDecision is null &&
            _engine.State.Winner == GameWinner.None)
        {
            _aiUiRefreshAccumulator += delta;
            if (_aiUiRefreshAccumulator >= AiUiRefreshInterval)
            {
                _aiUiRefreshAccumulator = 0;
                var signature = BuildAiRefreshSignature(_engine);
                if (signature != _lastAiRefreshSignature)
                {
                    _lastAiRefreshSignature = signature;
                    _view = GameViewBuilder.Create(_engine.State, _humanPlayerId);
                    Render();
                }
            }
        }
        else
        {
            _aiUiRefreshAccumulator = 0;
        }
    }

    private static string BuildAiRefreshSignature(GameEngine engine)
    {
        var state = engine.State;
        var players = state.Players.Select(player =>
            $"{player.Id}:{player.Hp}:{player.Hand.Count}:{player.Equipment.Count}:" +
            $"{player.JudgmentArea.Count}:{(player.Alive ? 1 : 0)}:{(player.IsChained ? 1 : 0)}:" +
            $"{(player.Flags.Contains("翻面") ? 1 : 0)}:{(int)player.Kingdom}:" +
            $"{(player.IdentityRevealed ? 1 : 0)}:{player.RenMarks}:{player.RageMarks}:" +
            $"{player.StarCards.Count}:{player.TianCards.Count}:{player.BuquCards.Count}:" +
            $"{player.HuashenGenerals.Count}:{player.ActiveHuashenSkill ?? string.Empty}:{player.Skills.Count}");
        return $"{state.TurnNumber}|{state.CurrentPlayerId}|{state.Phase}|{state.Log.Count}|" +
               $"{state.DrawPile.Count}|{state.DiscardPile.Count}|{string.Join(";", players)}";
    }

    private static Theme BuildTheme()
    {
        var font = new SystemFont
        {
            FontNames = ["Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC"],
        };
        return new Theme
        {
            DefaultFont = font,
            DefaultFontSize = 17,
        };
    }

    private void BuildLayout()
    {
        _uiTableBackground = LoadUiTexture("table_bg_day.jpg") ?? LoadUiTexture("table_bg.jpg");
        _uiCommandPanel = LoadUiTexture("command_panel.jpg");
        _uiCardFace = LoadUiTexture("card_face.jpg");
        _uiCardBack = LoadUiTexture("card_back.jpg");
        _magatamaFull = LoadUiTexture("magatama_full.png");
        _magatamaEmpty = LoadUiTexture("magatama_empty.png");
        if (_uiTableBackground is not null)
        {
            var background = new TextureRect
            {
                Texture = _uiTableBackground,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            AddChild(background);
            var shade = new ColorRect
            {
                Color = new Color(0.015f, 0.022f, 0.038f, 0.34f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            AddChild(shade);
        }
        else
        {
            var background = new ColorRect { Color = new Color(0.055f, 0.075f, 0.105f, 1f) };
            background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            AddChild(background);
        }

        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        AddChild(margin);

        var root = new VBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        root.AddThemeConstantOverride("separation", 6);
        margin.AddChild(root);

        root.AddChild(BuildTopBar());

        _menuPanel = BuildCreateRoomPanel();
        root.AddChild(_menuPanel);

        _generalGalleryPanel = BuildGeneralGalleryPanel();
        root.AddChild(_generalGalleryPanel);

        _gameArea = new Control
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        root.AddChild(_gameArea);

        _seatLayer = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _seatLayer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _gameArea.AddChild(_seatLayer);

        var tableGuideLayer = new TableGuideLayer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SeatLookup = playerId =>
                _seatPanels.TryGetValue(playerId, out var panel) && IsInstanceValid(panel)
                    ? panel
                    : null,
        };
        tableGuideLayer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _gameArea.AddChild(tableGuideLayer);
        _tableGuideLayer = tableGuideLayer;

        _tableCardLayer = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _tableCardLayer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _gameArea.AddChild(_tableCardLayer);

        var promptPanel = new PanelContainer
        {
            // 收窄并上移，避开放大后的左右对手座位（X ≤ 192 / X ≥ 1044）与顶排座位（底边 ≤ 220）。
            Position = new Vector2(206, 222),
            Size = new Vector2(824, 300),
        };
        promptPanel.AddThemeStyleboxOverride(
            "panel",
            MakeCommandPanelStyle(new Color(0.09f, 0.12f, 0.17f), new Color(0.25f, 0.32f, 0.42f)));
        _gameArea.AddChild(promptPanel);
        _promptPanel = promptPanel;
        var promptBox = new VBoxContainer();
        promptBox.AddThemeConstantOverride("separation", 6);
        promptPanel.AddChild(promptBox);
        _promptLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _promptLabel.AddThemeFontSizeOverride("font_size", 18);
        promptBox.AddChild(_promptLabel);
        var promptScroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 100),
        };
        promptBox.AddChild(promptScroll);
        _promptScroll = promptScroll;
        _promptOptions = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _promptOptions.AddThemeConstantOverride("separation", 4);
        promptScroll.AddChild(_promptOptions);

        var playBar = new PanelContainer
        {
            Position = new Vector2(272, 550),
            Size = new Vector2(952, 50),
            Visible = false,
            ZIndex = 5,
        };
        var playBarStyle = MakePanelStyle(
            new Color(0.025f, 0.045f, 0.05f, 0.9f),
            new Color(0.62f, 0.5f, 0.29f, 0.85f));
        playBarStyle.ContentMarginLeft = 14;
        playBarStyle.ContentMarginTop = 6;
        playBarStyle.ContentMarginRight = 10;
        playBarStyle.ContentMarginBottom = 6;
        playBarStyle.CornerRadiusTopLeft = 8;
        playBarStyle.CornerRadiusTopRight = 8;
        playBarStyle.CornerRadiusBottomLeft = 8;
        playBarStyle.CornerRadiusBottomRight = 8;
        playBar.AddThemeStyleboxOverride("panel", playBarStyle);
        _gameArea.AddChild(playBar);
        _playBar = playBar;
        _gameArea.AddChild(BuildTurnTimerBar());
        var playBarBox = new HBoxContainer();
        playBarBox.AddThemeConstantOverride("separation", 10);
        playBar.AddChild(playBarBox);
        _playBarLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.Off,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _playBarLabel.AddThemeFontSizeOverride("font_size", 16);
        _playBarLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.89f, 0.71f));
        playBarBox.AddChild(_playBarLabel);
        _playBarActions = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        _playBarActions.AddThemeConstantOverride("h_separation", 8);
        playBarBox.AddChild(_playBarActions);

        var handTray = new Panel
        {
            Position = new Vector2(260, 548),
            Size = new Vector2(972, 284),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var trayStyle = MakePanelStyle(
            new Color(0.015f, 0.03f, 0.035f, 0.3f),
            new Color(0.62f, 0.5f, 0.28f, 0.72f));
        trayStyle.BorderWidthLeft = 0;
        trayStyle.BorderWidthRight = 0;
        trayStyle.BorderWidthBottom = 0;
        trayStyle.CornerRadiusTopLeft = 14;
        trayStyle.CornerRadiusTopRight = 14;
        handTray.AddThemeStyleboxOverride("panel", trayStyle);
        _gameArea.AddChild(handTray);

        // -----------------------------------------------------------------
        // 军争战区分割线（古铜金）：上半场牌桌 vs 下半场「自己的武将 / 手牌」操作区。
        // 水平高亮带放在 Y=544..547：紧贴己方座位面板（Y=548），仅在倒计时读条（524..546，
        // ZIndex=12）出现时与其底缘重叠 1px，读条隐藏后完整露出。
        // -----------------------------------------------------------------
        // 上沿暗影线 + 古铜金主线 + 下沿柔和反光线。
        _gameArea.AddChild(BuildGameAreaAccent(
            new Vector2(6, 544), new Vector2(1228, 1), new Color(0.02f, 0.025f, 0.03f, 0.85f)));
        _gameArea.AddChild(BuildGameAreaAccent(
            new Vector2(6, 545), new Vector2(1228, 2), new Color(0.86f, 0.69f, 0.34f, 0.78f)));
        _gameArea.AddChild(BuildGameAreaAccent(
            new Vector2(72, 547), new Vector2(1096, 1), new Color(0.9f, 0.76f, 0.42f, 0.16f)));

        // 己方内部竖向分割线：自己的武将面板（X 8..256）与手牌区（X 260..1232）之间（X 257..259）。
        _gameArea.AddChild(BuildGameAreaAccent(
            new Vector2(259, 548), new Vector2(1, 284), new Color(0.02f, 0.025f, 0.03f, 0.8f)));
        _gameArea.AddChild(BuildGameAreaAccent(
            new Vector2(257, 548), new Vector2(2, 284), new Color(0.86f, 0.69f, 0.34f, 0.75f)));

        // 横竖分割线交界处（X=258, Y=546）的金色菱形节点：暗色外框 + 古铜金内芯。
        var junctionOuter = BuildGameAreaAccent(
            new Vector2(251, 539), new Vector2(14, 14), new Color(0.03f, 0.025f, 0.02f, 0.92f));
        junctionOuter.PivotOffset = new Vector2(7, 7);
        junctionOuter.Rotation = Mathf.Pi / 4f;
        _gameArea.AddChild(junctionOuter);
        var junctionInner = BuildGameAreaAccent(
            new Vector2(254, 542), new Vector2(8, 8), new Color(0.9f, 0.73f, 0.37f, 0.95f));
        junctionInner.PivotOffset = new Vector2(4, 4);
        junctionInner.Rotation = Mathf.Pi / 4f;
        _gameArea.AddChild(junctionInner);

        _handTitleLabel = new Label
        {
            Text = "你的手牌",
            Position = new Vector2(278, 552),
            Size = new Vector2(940, 26),
        };
        _handTitleLabel.AddThemeFontSizeOverride("font_size", 18);
        _handTitleLabel.AddThemeColorOverride("font_color", new Color(0.94f, 0.83f, 0.56f));
        _handTitleLabel.Visible = false;
        _gameArea.AddChild(_handTitleLabel);
        _handFlow = new Control
        {
            Position = new Vector2(272, 580),
            Size = new Vector2(952, 252),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _gameArea.AddChild(_handFlow);

        var logPanel = new PanelContainer
        {
            Position = new Vector2(1240, 0),
            Size = new Vector2(324, 835),
        };
        var logStyle = MakePanelStyle(
            new Color(0.025f, 0.04f, 0.05f, 0.88f),
            new Color(0.48f, 0.39f, 0.22f, 0.9f));
        logStyle.ContentMarginLeft = 12;
        logStyle.ContentMarginTop = 10;
        logStyle.ContentMarginRight = 12;
        logStyle.ContentMarginBottom = 10;
        logPanel.AddThemeStyleboxOverride("panel", logStyle);
        _gameArea.AddChild(logPanel);
        var logBox = new VBoxContainer();
        logBox.AddThemeConstantOverride("separation", 4);
        logPanel.AddChild(logBox);
        var pilesRow = new HBoxContainer();
        pilesRow.AddThemeConstantOverride("separation", 10);
        logBox.AddChild(pilesRow);
        pilesRow.AddChild(BuildPileWidget("牌堆", _uiCardBack, false, out _deckCountLabel));
        pilesRow.AddChild(BuildPileWidget("弃牌", _uiCardBack, true, out _discardCountLabel));
        var logTitle = new Label { Text = "牌局 · 记录" };
        logTitle.AddThemeFontSizeOverride("font_size", 18);
        logTitle.AddThemeColorOverride("font_color", new Color(0.95f, 0.84f, 0.58f));
        logBox.AddChild(logTitle);
        var logScroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        logBox.AddChild(logScroll);
        _logLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Modulate = new Color(1f, 1f, 1f, 0.88f),
        };
        _logLabel.AddThemeFontSizeOverride("font_size", 13);
        logScroll.AddChild(_logLabel);

        var generalPreview = new PanelContainer
        {
            Name = "GeneralPreview",
            Visible = false,
            ZIndex = 200,
            CustomMinimumSize = new Vector2(520, 0),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        var generalPreviewStyle = MakePanelStyle(
            new Color(0.035f, 0.05f, 0.058f, 0.98f),
            new Color(0.95f, 0.78f, 0.42f, 1f));
        generalPreviewStyle.BorderWidthLeft = 2;
        generalPreviewStyle.BorderWidthTop = 2;
        generalPreviewStyle.BorderWidthRight = 2;
        generalPreviewStyle.BorderWidthBottom = 2;
        generalPreviewStyle.CornerRadiusTopLeft = 12;
        generalPreviewStyle.CornerRadiusTopRight = 12;
        generalPreviewStyle.CornerRadiusBottomLeft = 12;
        generalPreviewStyle.CornerRadiusBottomRight = 12;
        generalPreviewStyle.ContentMarginLeft = 14;
        generalPreviewStyle.ContentMarginTop = 12;
        generalPreviewStyle.ContentMarginRight = 14;
        generalPreviewStyle.ContentMarginBottom = 12;
        generalPreview.AddThemeStyleboxOverride("panel", generalPreviewStyle);
        _gameArea.AddChild(generalPreview);
        generalPreview.MouseEntered += () => _generalPreviewSerial++;
        generalPreview.MouseExited += ScheduleHideGeneralPreview;
        _generalPreview = generalPreview;
    }

    /// <summary>绝对定位的装饰色块（分割线 / 菱形节点），不拦截鼠标事件。</summary>
    private static ColorRect BuildGameAreaAccent(Vector2 position, Vector2 size, Color color) => new()
    {
        Position = position,
        Size = size,
        Color = color,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>自己武将面板内部的 1px 古铜金分割线（半透明）。</summary>
    private static ColorRect BuildSelfPanelDivider() => new()
    {
        Color = new Color(0.78f, 0.62f, 0.32f, 0.55f),
        CustomMinimumSize = new Vector2(0, 1),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    private static Texture2D? LoadUiTexture(string fileName) =>
        LoadTextureAsset($"res://assets/ui/{fileName}");

    private Texture2D? GetPortrait(string generalId)
    {
        if (_uiPortraits.TryGetValue(generalId, out var cached))
        {
            return cached;
        }

        Texture2D? texture = null;
        foreach (var extension in new[] { ".jpg", ".png" })
        {
            texture = LoadTextureAsset($"res://assets/portraits/{generalId}{extension}");
            if (texture is not null)
            {
                break;
            }
        }

        _uiPortraits[generalId] = texture;
        return texture;
    }

    private Texture2D? GetCardArt(string definitionId)
    {
        if (string.IsNullOrEmpty(definitionId))
        {
            return null;
        }

        if (_cardArtCache.TryGetValue(definitionId, out var cached))
        {
            return cached;
        }

        var texture = LoadTextureAsset($"res://assets/cards/{definitionId}.jpg");
        _cardArtCache[definitionId] = texture;
        return texture;
    }

    private static Control BuildPileWidget(
        string title,
        Texture2D? cardBack,
        bool dimmed,
        out Label countLabel)
    {
        var column = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        column.AddThemeConstantOverride("separation", 0);
        var art = new TextureRect
        {
            Texture = cardBack,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(64, 84),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = dimmed ? new Color(1f, 1f, 1f, 0.5f) : new Color(1f, 1f, 1f, 1f),
        };
        column.AddChild(art);
        countLabel = new Label
        {
            Text = $"{title} 0",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        countLabel.AddThemeFontSizeOverride("font_size", 13);
        countLabel.AddThemeColorOverride("font_color", new Color(0.9f, 0.82f, 0.64f));
        column.AddChild(countLabel);
        return column;
    }

    private StyleBox MakeCommandPanelStyle(Color background, Color border)
    {
        if (_uiCommandPanel is null)
        {
            return MakePanelStyle(background, border);
        }

        return new StyleBoxTexture
        {
            Texture = _uiCommandPanel,
            TextureMarginLeft = 120,
            TextureMarginTop = 80,
            TextureMarginRight = 120,
            TextureMarginBottom = 80,
            ContentMarginLeft = 46,
            ContentMarginTop = 22,
            ContentMarginRight = 58,
            ContentMarginBottom = 22,
        };
    }

    private static void StyleSelect(OptionButton button)
    {
        var normal = MakePanelStyle(
            new Color(0.035f, 0.055f, 0.065f, 0.95f),
            new Color(0.52f, 0.43f, 0.25f, 0.9f));
        var hover = MakePanelStyle(
            new Color(0.07f, 0.10f, 0.11f, 0.97f),
            new Color(0.92f, 0.78f, 0.46f, 0.95f));
        var pressed = MakePanelStyle(
            new Color(0.02f, 0.035f, 0.045f, 0.97f),
            new Color(0.92f, 0.78f, 0.46f, 0.95f));
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", pressed);
        button.AddThemeStyleboxOverride("focus", hover);
        button.AddThemeColorOverride("font_color", new Color(0.95f, 0.86f, 0.67f));
        button.AddThemeColorOverride("font_hover_color", new Color(1f, 0.95f, 0.82f));
        button.AddThemeColorOverride("font_pressed_color", new Color(1f, 0.95f, 0.82f));
    }

    private static void StyleSkillButton(Button button)
    {
        var normal = MakePanelStyle(
            new Color(0.055f, 0.075f, 0.065f, 0.95f),
            new Color(0.6f, 0.47f, 0.25f, 0.9f));
        var hover = MakePanelStyle(
            new Color(0.13f, 0.115f, 0.065f, 0.98f),
            new Color(1f, 0.83f, 0.45f, 1f));
        var pressed = MakePanelStyle(
            new Color(0.03f, 0.045f, 0.04f, 0.98f),
            new Color(1f, 0.83f, 0.45f, 1f));
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", pressed);
        button.AddThemeStyleboxOverride("focus", hover);
        button.AddThemeFontSizeOverride("font_size", 16);
        button.AddThemeColorOverride("font_color", new Color(0.98f, 0.89f, 0.66f));
        button.AddThemeColorOverride("font_hover_color", new Color(1f, 0.96f, 0.82f));
        button.AddThemeColorOverride("font_pressed_color", new Color(1f, 0.96f, 0.82f));
        button.AddThemeConstantOverride("outline_size", 2);
        button.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.015f, 0.01f, 0.9f));
        button.CustomMinimumSize = new Vector2(86, 36);
    }

    private static void StyleChoiceButton(Button button, bool selected)
    {
        var normal = MakePanelStyle(
            selected ? new Color(0.16f, 0.12f, 0.055f, 0.96f) : new Color(0.03f, 0.045f, 0.05f, 0.86f),
            selected ? new Color(1f, 0.83f, 0.45f, 1f) : new Color(0.24f, 0.27f, 0.25f, 0.8f));
        var hover = MakePanelStyle(
            new Color(0.13f, 0.115f, 0.065f, 0.98f),
            new Color(1f, 0.83f, 0.45f, 0.95f));
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", hover);
        button.AddThemeStyleboxOverride("focus", hover);
        button.AddThemeColorOverride(
            "font_color",
            selected ? new Color(1f, 0.93f, 0.76f) : new Color(0.88f, 0.9f, 0.84f));
        button.AddThemeColorOverride("font_hover_color", new Color(1f, 0.95f, 0.82f));
        button.AddThemeColorOverride("font_pressed_color", new Color(1f, 0.95f, 0.82f));
    }

    private static StyleBoxFlat MakePanelStyle(Color background, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
        };
    }

    // ---------------------------------------------------------------------
    // Mode switching / session lifecycle
    // ---------------------------------------------------------------------

    private void EnterMenu()
    {
        BeginNewSession();
        _mode = UiMode.Menu;
        _statusLabel.Text = "未开始";
        _menuStatusLabel.Text =
            "单机：你 + 电脑（人数由上方「对局人数」决定；电脑武将每局随机且互不重复）。\n" +
            "联机：主机点「创建房间」，其他玩家填上方「外网IP:端口」点「加入房间」。外网加入需主机在路由器把房间端口（默认 7777/TCP）转发到本机局域网 IP；同一局域网可直接填「局域网IP:端口」。" +
            "有玩家加入后主机点「开始联机对局」，未坐满的座位由电脑随机补齐。";
        RefreshModeUi();
    }

    private void BeginNewSession()
    {
        _generation++;
        _showGeneralGallery = false;
        HideGeneralPreview();
        _announcedWinner = GameWinner.None;
        _lastHps.Clear();
        _sessionCts?.Cancel();
        _sessionCts?.Dispose();
        _sessionCts = null;
        _acceptCts?.Cancel();
        _acceptCts?.Dispose();
        _acceptCts = null;
        _reconnectCts?.Cancel();
        _reconnectCts?.Dispose();
        _reconnectCts = null;

        var pending = _pendingDecision;
        _pendingDecision = null;
        _pendingRequest = null;
        _selectedCards.Clear();
        pending?.TrySetCanceled();

        var hosted = _hostedSession;
        _hostedSession = null;
        var lobby = _lobby;
        _lobby = null;
        var client = _remoteClient;
        _remoteClient = null;
        if (hosted is not null || lobby is not null || client is not null)
        {
            _ = CleanupAsync(hosted, lobby, client);
        }

        _engine = null;
        _view = null;
        _humanPlayerId = 0;
        _errorText = null;
        _lobbyNames.Clear();
        _lastCurrentPlayerId = null;
        _lastHandCardIds.Clear();
        _aiUiRefreshAccumulator = 0;
        _lastAiRefreshSignature = null;
        _lastLogCount = 0;
        _tableTurnNumber = null;
        _tableCards.Clear();
        _skipNullificationTurnNumber = null;
        _autoDeclinedRequest = null;
        _voiceQueue.Clear();
        if (_voicePlayer is not null && IsInstanceValid(_voicePlayer))
        {
            _voicePlayer.Stop();
        }
        _skillVoiceQueue.Clear();
        _lastSkillVoiceAtMs.Clear();
        _currentSkillVoiceName = null;
        _skillVoiceGapPending = false;
        _skillVoiceGapSerial++;
        if (_skillVoicePlayer is not null && IsInstanceValid(_skillVoicePlayer))
        {
            _skillVoicePlayer.Stop();
        }

        _activePlayRequest = null;
        ResetPlaySelection();
        ClearIdentityGuesses();
        _activeTurnTimerSeconds = 0;
        ClearDecisionTimer();
        _seatPanels.Clear();
        _skillBar = null;
        if (_victoryBanner is not null && IsInstanceValid(_victoryBanner))
        {
            _victoryBanner.QueueFree();
        }

        _victoryBanner = null;
        ClearChildren(_seatLayer);
        ClearChildren(_promptOptions);
        ClearChildren(_handFlow);
        _promptLabel.Text = string.Empty;
        _logLabel.Text = string.Empty;
        ClearTableCards();
    }

    private static async Task CleanupAsync(
        HostedGameSession? hosted,
        NetworkLobby? lobby,
        RemoteGameClient? client)
    {
        try
        {
            if (hosted is not null)
            {
                if (hosted.Engine.State.Winner == GameWinner.None)
                {
                    try
                    {
                        await hosted.NotifyHostLeavingAsync();
                    }
                    catch
                    {
                        // Clients may already be gone.
                    }
                }

                await hosted.DisposeAsync();
            }
        }
        catch
        {
            // Already disconnected.
        }

        try
        {
            if (lobby is not null)
            {
                await lobby.DisposeAsync();
            }
        }
        catch
        {
            // Already closed.
        }

        try
        {
            if (client is not null)
            {
                await client.DisposeAsync();
            }
        }
        catch
        {
            // Already closed.
        }
    }

    private void RefreshModeUi()
    {
        var showMenu = _mode is UiMode.Menu or UiMode.HostLobby or UiMode.ClientConnecting;
        _menuPanel.Visible = !_showGeneralGallery && showMenu;
        if (_generalGalleryPanel is not null && IsInstanceValid(_generalGalleryPanel))
        {
            _generalGalleryPanel.Visible = _showGeneralGallery;
        }

        _gameArea.Visible = !_showGeneralGallery && !showMenu;
        _menuButton.Visible = _mode != UiMode.Menu;
        _startHostButton.Visible = _mode == UiMode.HostLobby;
        _startHostButton.Disabled = _lobbyNames.Count == 0;
        _reconnectButton.Visible = _mode == UiMode.Menu && !string.IsNullOrEmpty(_reconnectToken);
        _playerCountSelect.Disabled = _mode != UiMode.Menu;
        _generalSelect.Disabled = _mode == UiMode.ClientConnecting;
        _addressEdit.Editable = _mode == UiMode.Menu;
        _hostCreateButton.Disabled = _mode != UiMode.Menu;
        _hostJoinButton.Disabled = _mode != UiMode.Menu;
        RefreshTopBarMode(showMenu);
        RefreshTurnTimerUi();
        RefreshRoomSeatsPreview();
    }

    private GameSetup CreateSeatSetup(int seed, IReadOnlyList<LobbyClient>? clients = null)
    {
        var players = new List<PlayerSetup>
        {
            new("你", _selectedGeneralId),
        };
        // 电脑补位的武将不再按固定顺序轮流，而是每局从全部武将中随机抽取不重复的武将。
        // 你（座位 0）自己点选的武将，以及已加入真人客户端选好的武将，都保留并从随机池排除。
        var usedGenerals = new HashSet<string>(StringComparer.Ordinal) { _selectedGeneralId };
        var fixedGeneralIds = new string?[_playerCount];
        if (clients is not null)
        {
            for (var seat = 1; seat < _playerCount && seat <= clients.Count; seat++)
            {
                var client = clients[seat - 1];
                if (string.IsNullOrWhiteSpace(client.GeneralId) ||
                    !GeneralCatalog.TryGet(client.GeneralId, out _))
                {
                    continue;
                }

                fixedGeneralIds[seat] = client.GeneralId;
                usedGenerals.Add(client.GeneralId);
            }
        }

        var randomPool = GeneralCatalog.All
            .Select(general => general.Id)
            .Where(generalId => !usedGenerals.Contains(generalId))
            .ToList();
        for (var i = randomPool.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (randomPool[i], randomPool[j]) = (randomPool[j], randomPool[i]);
        }

        var randomCursor = 0;
        string DrawRandomGeneral()
        {
            while (randomCursor < randomPool.Count)
            {
                var candidate = randomPool[randomCursor++];
                if (usedGenerals.Add(candidate))
                {
                    return candidate;
                }
            }

            // 防御性兜底：将池数量远大于最多 8 个座位，正常不会走到这里。
            return GeneralCatalog.All[Random.Shared.Next(GeneralCatalog.All.Count)].Id;
        }

        for (var seat = 1; seat < _playerCount; seat++)
        {
            var generalId = fixedGeneralIds[seat] ?? DrawRandomGeneral();

            var name = clients is not null && seat <= clients.Count
                ? clients[seat - 1].Name
                : $"电脑·{GeneralCatalog.Get(generalId).Name}";
            players.Add(new PlayerSetup(name, generalId));
        }

        return new GameSetup
        {
            Players = players,
            Deck = ClassicDeck.CreateOlMilitaryStruggleDeck(),
            Seed = seed,
            // 每名玩家开局 3 张手气卡（可在看到起手牌后选择换牌或保留）。
            LuckCardCount = 3,
        };
    }

    // ---------------------------------------------------------------------
    // Local game
    // ---------------------------------------------------------------------

    private void StartLocalGame()
    {
        _reconnectToken = null;
        BeginNewSession();
        var generation = _generation;
        var setup = CreateSeatSetup(_nextSeed++);
        var agents = new Dictionary<int, IPlayerAgent>
        {
            [0] = new CallbackAgent(request => HandleHumanDecision(request, generation)),
        };
        for (var seat = 1; seat < _playerCount; seat++)
        {
            agents[seat] = new BehaviorTreeBotAgent(AiDecisionDelayMs, mode: setup.Mode);
        }

        _engine = new GameEngine(setup, agents);
        BehaviorTreeBotAgent.BindAll(agents.Values, _engine);
        _isHostMode = false;
        _humanPlayerId = 0;
        _activeTurnTimerSeconds = ConfiguredTurnTimerSeconds;
        _mode = UiMode.Local;
        _view = GameViewBuilder.Create(_engine.State, _humanPlayerId);
        RefreshModeUi();
        Render();
        _ = RunLocalGameAsync(_engine, generation);
    }

    private async Task RunLocalGameAsync(GameEngine engine, int generation)
    {
        try
        {
            // 先结算开局手气卡：人类玩家会在牌桌下方看到「使用手气卡 / 保留当前手牌」快捷操作栏，
            // 看清 4 张起始手牌后再决定是否换牌；AI 由各自代理自动决定。
            await engine.RunOpeningLuckCardsAsync();
            while (engine.State.Winner == GameWinner.None)
            {
                await engine.PlayTurnAsync();
            }
        }
        catch (Exception exception)
        {
            if (generation == _generation)
            {
                _errorText = exception.ToString();
            }
        }

        if (generation != _generation || !ReferenceEquals(_engine, engine))
        {
            return;
        }

        _view = GameViewBuilder.Create(engine.State, _humanPlayerId);
        Render();
    }

    private void QueueEngineRender(int generation)
    {
        Callable.From(() =>
        {
            if (generation != _generation || _engine is null)
            {
                return;
            }

            _view = GameViewBuilder.Create(_engine.State, _humanPlayerId);
            Render();
        }).CallDeferred();
    }

    // ---------------------------------------------------------------------
    // Human decision bridge (also used by host mode)
    // ---------------------------------------------------------------------

    private ValueTask<PlayerDecision> HandleHumanDecision(DecisionRequest request, int generation)
    {
        if (generation != _generation)
        {
            return ValueTask.FromResult(PlayerDecision.Cancel());
        }

        var completion = new TaskCompletionSource<PlayerDecision>();
        _pendingRequest = request;
        _pendingDecision = completion;
        _selectedCards.Clear();
        Callable.From(() =>
        {
            if (generation == _generation && ReferenceEquals(_pendingRequest, request))
            {
                BeginDecisionTimer(request);
            }
        }).CallDeferred();
        QueueEngineRender(generation);
        return new ValueTask<PlayerDecision>(completion.Task);
    }

    private void ResolveDecision(PlayerDecision decision)
    {
        var completion = _pendingDecision;
        if (completion is null)
        {
            return;
        }

        _pendingDecision = null;
        _pendingRequest = null;
        ClearDecisionTimer();
        _selectedCards.Clear();
        ResetPlaySelection();
        _activePlayRequest = null;
        completion.TrySetResult(decision);
        PlaySound(_clickSound);

        if (_mode == UiMode.ClientGame)
        {
            // The host will send new views/requests shortly. Clear the old prompt immediately.
            Render();
        }
        else
        {
            QueueEngineRender(_generation);
        }
    }

    // ---------------------------------------------------------------------
    // Host lobby
    // ---------------------------------------------------------------------

    private void OnCreateHostPressed()
    {
        if (_mode != UiMode.Menu)
        {
            return;
        }

        if (!TryParsePort(_addressEdit.Text, out var port))
        {
            _menuStatusLabel.Text = "端口格式无效。请输入如 7777 或 127.0.0.1:7777。";
            return;
        }

        _reconnectToken = null;
        BeginNewSession();
        try
        {
            _lobby = new NetworkLobby(
                port,
                maxClients: _playerCount - 1,
                turnTimerSeconds: ConfiguredTurnTimerSeconds);
        }
        catch (Exception exception)
        {
            _menuStatusLabel.Text = $"无法开启主机：{exception.Message}";
            return;
        }

        var generation = _generation;
        _mode = UiMode.HostLobby;
        _acceptCts = new CancellationTokenSource();
        _statusLabel.Text = "主机大厅";
        var timerSummary = ConfiguredTurnTimerSeconds > 0
            ? $"读条 {ConfiguredTurnTimerSeconds} 秒"
            : "无读条（不限时）";
        _menuStatusLabel.Text =
            $"房间已创建！外网联机地址：{FormatHostShareAddress(_lobby.Port)}（{_playerCount} 人军争 · {timerSummary}）\n" +
            $"外网玩家填入上方地址点「加入房间」前，请在路由器把 {_lobby.Port}/TCP 转发到本机局域网 IP（{GetPrimaryLanIpv4()}）；同一局域网可直接填 {GetPrimaryLanIpv4()}:{_lobby.Port}。已连接玩家 0/{_playerCount - 1}。";
        RefreshModeUi();
        var lobby = _lobby;
        var token = _acceptCts.Token;
        _ = Task.Run(() => AcceptClientsLoopAsync(lobby, generation, token));
    }

    private async Task AcceptClientsLoopAsync(NetworkLobby lobby, int generation, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && lobby.Clients.Count < lobby.MaxClients)
            {
                var client = await lobby.AcceptAsync(cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                Callable.From(() => OnHostClientAccepted(generation, client.Name)).CallDeferred();
            }
        }
        catch (OperationCanceledException)
        {
            // Normal when the host starts the game or leaves the lobby.
        }
        catch (Exception exception)
        {
            Callable.From(() => OnHostLobbyError(generation, exception.Message)).CallDeferred();
        }
    }

    private void OnHostClientAccepted(int generation, string name)
    {
        if (generation != _generation || _mode != UiMode.HostLobby || _lobby is null)
        {
            return;
        }

        _lobbyNames.Add(name);
        _menuStatusLabel.Text =
            $"主机已开启，外网联机地址：{FormatHostShareAddress(_lobby.Port)}。已连接玩家 {_lobbyNames.Count}/{_playerCount - 1}：\n" +
            string.Join("、", _lobbyNames) +
            $"\n外网加入需主机在路由器把 {_lobby.Port}/TCP 转发到本机 {GetPrimaryLanIpv4()}；同一局域网可直接填 {GetPrimaryLanIpv4()}:{_lobby.Port}。点击「开始联机对局」开始，未坐满的座位由电脑补齐。";
        RefreshModeUi();
    }

    private void OnHostLobbyError(int generation, string message)
    {
        if (generation != _generation || _mode != UiMode.HostLobby)
        {
            return;
        }

        _menuStatusLabel.Text += $"\n大厅错误：{message}";
    }

    private void OnStartHostGamePressed()
    {
        if (_mode != UiMode.HostLobby || _lobby is null)
        {
            return;
        }

        var clients = _lobby.Clients.ToArray();
        if (clients.Length == 0)
        {
            _menuStatusLabel.Text = "至少需要 1 名远程玩家加入后再开始联机对局。";
            return;
        }

        _acceptCts?.Cancel();
        var generation = _generation;
        var setup = CreateSeatSetup(_nextSeed++, clients);
        var hostAgents = new Dictionary<int, IPlayerAgent>
        {
            [0] = new CallbackAgent(request => HandleHumanDecision(request, generation)),
        };
        for (var seat = clients.Length + 1; seat < _playerCount; seat++)
        {
            hostAgents[seat] = new BehaviorTreeBotAgent(AiDecisionDelayMs, mode: setup.Mode);
        }

        var connections = new Dictionary<int, INetworkConnection>();
        for (var i = 0; i < clients.Length; i++)
        {
            var seat = i + 1;
            if (seat >= _playerCount)
            {
                break;
            }

            connections[seat] = clients[i].Connection;
        }

        HostedGameSession session;
        try
        {
            session = new HostedGameSession(setup, hostAgents, connections);
        }
        catch (Exception exception)
        {
            _menuStatusLabel.Text = $"创建联机对局失败：{exception.Message}";
            return;
        }

        _hostedSession = session;
        _engine = session.Engine;
        BehaviorTreeBotAgent.BindAll(hostAgents.Values, _engine);
        _isHostMode = true;
        _humanPlayerId = 0;
        _activeTurnTimerSeconds = _lobby.TurnTimerSeconds;
        _mode = UiMode.HostGame;
        _view = GameViewBuilder.Create(_engine.State, _humanPlayerId);
        session.DecisionRequested += () => QueueEngineRender(generation);
        RefreshModeUi();
        Render();
        _ = RunHostedSessionAsync(session, generation);
        _reconnectCts = new CancellationTokenSource();
        var reconnectToken = _reconnectCts.Token;
        var lobby = _lobby;
        if (lobby is not null)
        {
            _ = Task.Run(() => RunReconnectAcceptLoopAsync(lobby, session, generation, reconnectToken));
        }
    }

    private async Task RunReconnectAcceptLoopAsync(
        NetworkLobby lobby,
        HostedGameSession session,
        int generation,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var client = await lobby.AcceptReconnectAsync(cancellationToken);
                try
                {
                    await session.ReconnectAsync(client.PlayerId, client.Connection, cancellationToken);
                }
                catch (Exception exception)
                {
                    try
                    {
                        await client.Connection.DisposeAsync();
                    }
                    catch
                    {
                        // Best effort cleanup.
                    }

                    Callable.From(() => OnHostReconnectError(generation, exception.Message)).CallDeferred();
                    continue;
                }

                Callable.From(() => OnHostReconnected(generation, client.PlayerId, client.Name)).CallDeferred();
            }
        }
        catch (OperationCanceledException)
        {
            // Normal when the host returns to the menu or the session is replaced.
        }
        catch (Exception exception)
        {
            Callable.From(() => OnHostReconnectError(generation, exception.Message)).CallDeferred();
        }
    }

    private void OnHostReconnected(int generation, int seat, string name)
    {
        if (generation != _generation || _mode != UiMode.HostGame)
        {
            return;
        }

        _statusLabel.Text = $"座位 {seat} 已重连：{name}";
        Render();
    }

    private void OnHostReconnectError(int generation, string message)
    {
        if (generation != _generation || _mode != UiMode.HostGame)
        {
            return;
        }

        _errorText = $"重连接纳错误：{message}";
        Render();
    }

    private async Task RunHostedSessionAsync(HostedGameSession session, int generation)
    {
        Exception? failure = null;
        try
        {
            await session.RunAsync();
        }
        catch (OperationCanceledException)
        {
            // The host returned to the menu.
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        Callable.From(() =>
        {
            if (generation != _generation || !ReferenceEquals(_hostedSession, session))
            {
                return;
            }

            if (failure is not null)
            {
                _errorText = failure.ToString();
            }

            if (_engine is not null)
            {
                _view = GameViewBuilder.Create(_engine.State, _humanPlayerId);
            }

            Render();
        }).CallDeferred();
    }

    // ---------------------------------------------------------------------
    // Remote client
    // ---------------------------------------------------------------------

    private void OnJoinHostPressed()
    {
        if (_mode != UiMode.Menu)
        {
            return;
        }

        if (!TryParseAddress(_addressEdit.Text, out var host, out var port))
        {
            _menuStatusLabel.Text = "地址格式无效。请输入 主机IP:端口，例如 127.0.0.1:7777。";
            return;
        }

        _lastHost = host;
        _lastPort = port;
        _reconnectToken = null;
        BeginNewSession();
        var generation = _generation;
        _mode = UiMode.ClientConnecting;
        _sessionCts = new CancellationTokenSource();
        RefreshModeUi();
        _statusLabel.Text = "连接中";
        _menuStatusLabel.Text = $"正在连接 {host}:{port} …";
        var token = _sessionCts.Token;
        _ = Task.Run(() => RunRemoteClientAsync(generation, host, port, null, token));
    }

    private void OnReconnectPressed()
    {
        if (_mode != UiMode.Menu || string.IsNullOrEmpty(_reconnectToken))
        {
            return;
        }

        var reconnectToken = _reconnectToken;
        BeginNewSession();
        var generation = _generation;
        _mode = UiMode.ClientConnecting;
        _sessionCts = new CancellationTokenSource();
        RefreshModeUi();
        _statusLabel.Text = "重连中";
        _menuStatusLabel.Text = $"正在重连 {_lastHost}:{_lastPort} …";
        var token = _sessionCts.Token;
        _ = Task.Run(() => RunRemoteClientAsync(generation, _lastHost, _lastPort, reconnectToken, token));
    }

    private async Task RunRemoteClientAsync(
        int generation,
        string host,
        int port,
        string? reconnectToken,
        CancellationToken cancellationToken)
    {
        RemoteGameClient? client = null;
        try
        {
            client = reconnectToken is null
                ? await RemoteGameClient.ConnectAsync(
                    host,
                    port,
                    $"玩家{generation % 1000}",
                    cancellationToken,
                    _selectedGeneralId)
                : await RemoteGameClient.ReconnectAsync(
                    host,
                    port,
                    reconnectToken,
                    cancellationToken);
            Callable.From(() => OnClientConnected(generation, client)).CallDeferred();
            await client.RunAsync(
                view =>
                {
                    Callable.From(() => OnClientView(generation, view)).CallDeferred();
                    return Task.CompletedTask;
                },
                request => HandleRemoteDecisionRequestAsync(generation, request),
                cancellationToken);
            Callable.From(() => OnClientDisconnected(generation, null)).CallDeferred();
        }
        catch (OperationCanceledException)
        {
            Callable.From(() => OnClientDisconnected(generation, null)).CallDeferred();
        }
        catch (Exception exception)
        {
            Callable.From(() => OnClientDisconnected(generation, exception.Message)).CallDeferred();
        }
        finally
        {
            if (client is not null)
            {
                try
                {
                    await client.DisposeAsync();
                }
                catch
                {
                    // Already closed.
                }
            }
        }
    }

    private void OnClientConnected(int generation, RemoteGameClient client)
    {
        if (generation != _generation)
        {
            return;
        }

        _remoteClient = client;
        _humanPlayerId = client.PlayerId;
        _activeTurnTimerSeconds = client.TurnTimerSeconds;
        _isHostMode = false;
        _mode = UiMode.ClientGame;
        _reconnectToken = string.IsNullOrEmpty(client.ReconnectToken) ? _reconnectToken : client.ReconnectToken;
        RefreshModeUi();
        UpdateTopTimerChip();
        _statusLabel.Text = $"已连接主机 · 座位 {client.PlayerId}";
        _promptLabel.Text = "已连接，等待主机同步对局……";
    }

    private void OnClientView(int generation, GameView view)
    {
        if (generation != _generation)
        {
            return;
        }

        _view = view;
        if (_mode == UiMode.ClientConnecting)
        {
            _mode = UiMode.ClientGame;
            RefreshModeUi();
        }

        Render();
    }

    private Task<PlayerDecision> HandleRemoteDecisionRequestAsync(int generation, DecisionRequest request)
    {
        var completion = new TaskCompletionSource<PlayerDecision>();
        Callable.From(() =>
        {
            if (generation != _generation)
            {
                completion.TrySetCanceled();
                return;
            }

            _pendingRequest = request;
            _pendingDecision = completion;
            _selectedCards.Clear();
            BeginDecisionTimer(request);
            Render();
        }).CallDeferred();
        return completion.Task;
    }

    private void OnClientDisconnected(int generation, string? error)
    {
        if (generation != _generation)
        {
            return;
        }

        var pending = _pendingDecision;
        _pendingDecision = null;
        _pendingRequest = null;
        ClearDecisionTimer();
        _selectedCards.Clear();
        pending?.TrySetCanceled();
        _remoteClient = null;
        _mode = UiMode.Menu;
        _statusLabel.Text = "未连接";
        _menuStatusLabel.Text = error is null
            ? "与主机的连接已断开。"
            : $"连接失败或已断开：{error}";
        if (!string.IsNullOrEmpty(_reconnectToken))
        {
            _menuStatusLabel.Text += "\n如主机仍在等待，可点击「重连上一局」。";
        }
        RefreshModeUi();
    }

    // ---------------------------------------------------------------------
    // Rendering (GameView-only; works for local, host and client)
    // ---------------------------------------------------------------------

    private void Render()
    {
        if (!IsInsideTree())
        {
            return;
        }

        var view = _view;
        if (view is null)
        {
            return;
        }

        if (_skipNullificationTurnNumber is { } skipTurn && skipTurn != view.TurnNumber)
        {
            _skipNullificationTurnNumber = null;
            _autoDeclinedRequest = null;
        }

        var turnChanged = _tableTurnNumber != view.TurnNumber;
        if (turnChanged)
        {
            _tableTurnNumber = view.TurnNumber;
            ClearTableCards();
        }

        _deckCountLabel.Text = $"牌堆 {view.DrawPileCount}";
        _discardCountLabel.Text = $"弃牌 {view.DiscardPileCount}";
        RenderTableHud(view);
        var self = view.Players.FirstOrDefault(player => player.Id == _humanPlayerId);
        _handTitleLabel.Text = self is null
            ? "你的手牌"
            : $"手牌 · {self.HandCount} 张 · 点击出牌";

        var winner = (GameWinner)view.Winner;
        var newlyWon = winner != GameWinner.None && winner != _announcedWinner;
        if (newlyWon)
        {
            _announcedWinner = winner;
            PlaySound(_victorySound);
        }

        var damagedPlayers = new List<(int Id, int Amount)>();
        var healedPlayers = new List<(int Id, int Amount)>();
        foreach (var player in view.Players)
        {
            if (_lastHps.TryGetValue(player.Id, out var lastHp) && player.Hp < lastHp)
            {
                damagedPlayers.Add((player.Id, lastHp - player.Hp));
            }
            else if (_lastHps.TryGetValue(player.Id, out var oldHp) && player.Hp > oldHp)
            {
                healedPlayers.Add((player.Id, player.Hp - oldHp));
            }
        }

        if (damagedPlayers.Count > 0)
        {
            PlayHpSfx(isDamage: true);
        }
        else if (healedPlayers.Count > 0)
        {
            PlayHpSfx(isDamage: false);
        }

        _lastHps.Clear();
        foreach (var player in view.Players)
        {
            _lastHps[player.Id] = player.Hp;
        }

        var currentChanged = _lastCurrentPlayerId != view.CurrentPlayerId &&
                             view.Winner == (int)GameWinner.None;
        _lastCurrentPlayerId = view.CurrentPlayerId;

        if (view.Winner != (int)GameWinner.None)
        {
            _statusLabel.Text = "本局结束 · " + WinnerText((GameWinner)view.Winner);
        }
        else
        {
            _statusLabel.Text =
                $"第 {view.TurnNumber} 回合 · 当前：{PlayerName(view, view.CurrentPlayerId)} · {PhaseName((GamePhase)view.Phase)}";
        }

        RenderSeatCards(view);
        if (currentChanged && _seatPanels.TryGetValue(view.CurrentPlayerId, out var currentPanel))
        {
            PlayCurrentPlayerPulse(currentPanel);
        }

        foreach (var (damagedId, amount) in damagedPlayers)
        {
            if (_seatPanels.TryGetValue(damagedId, out var damagedPanel))
            {
                PlayDamageAnimation(damagedPanel, amount);
            }
        }

        foreach (var (healedId, amount) in healedPlayers)
        {
            if (_seatPanels.TryGetValue(healedId, out var healedPanel))
            {
                PlayHealAnimation(healedPanel, amount);
            }
        }

        foreach (var player in view.Players)
        {
            if (player.Alive && player.Hp > 0 && player.Hp <= 1 &&
                _seatPanels.TryGetValue(player.Id, out var lowHpPanel))
            {
                StartLowHpPulse(lowHpPanel);
            }
        }

        RenderHand(view);
        RenderPrompt(view);
        if (newlyWon)
        {
            ShowVictoryBanner(winner);
        }

        _logLabel.Text = _engine is not null && _mode is UiMode.Local or UiMode.HostGame
            ? (_engine.State.Log.Count == 0
                ? string.Empty
                : string.Join(
                    "\n",
                    _engine.State.Log
                        .Skip(Math.Max(0, _engine.State.Log.Count - 22))
                        .Select(line => FormatLogLineForDisplay(line, view))))
            : "等待主机同步牌局记录……";
        if (turnChanged)
        {
            SkipLogsBeforeCurrentTurn(view);
        }

        ProcessNewLogPlays(view);
        EnsurePendingJudgmentCardVisible(view);
    }

    private void EnsurePendingJudgmentCardVisible(GameView view)
    {
        if (view.PendingJudgmentCard is not { } pendingCard)
        {
            return;
        }

        if (_tableCardHolders.TryGetValue(pendingCard.CardId, out var existing) && IsInstanceValid(existing))
        {
            return;
        }

        var judgePlayerId = view.PendingJudgmentPlayerId ?? view.CurrentPlayerId;
        var judgeStart = new Vector2(480f, 330f);
        if (_seatPanels.TryGetValue(judgePlayerId, out var judgeSeat) && IsInstanceValid(judgeSeat))
        {
            judgeStart = judgeSeat.Position + judgeSeat.Size / 2f - new Vector2(74f, 116f);
        }

        var reason = string.IsNullOrEmpty(view.PendingJudgmentReason)
            ? "判定牌"
            : $"{view.PendingJudgmentReason}判定牌";
        var caption = $"{ShortPlayerName(view, judgePlayerId)} · {reason}";
        SpawnTableCardEffect(pendingCard, judgeStart, caption);
    }

    private void StartLowHpPulse(Control panel)
    {
        var tween = panel.CreateTween();
        tween.SetLoops();
        tween.TweenProperty(panel, "self_modulate", new Color(1f, 0.62f, 0.58f, 1f), 0.65)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(panel, "self_modulate", new Color(1f, 1f, 1f, 1f), 0.65)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
    }

    private void PlayCurrentPlayerPulse(Control panel)
    {
        panel.PivotOffset = panel.Size / 2f;
        panel.Scale = new Vector2(1.05f, 1.05f);
        var tween = CreateTween();
        tween.TweenProperty(panel, "scale", Vector2.One, 0.4)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
    }

    private void PlayDamageAnimation(Control panel, int amount)
    {
        var basePosition = panel.Position;
        var shake = CreateTween();
        shake.TweenProperty(panel, "position", basePosition + new Vector2(-6, 0), 0.045);
        shake.TweenProperty(panel, "position", basePosition + new Vector2(6, 0), 0.055);
        shake.TweenProperty(panel, "position", basePosition + new Vector2(-4, 0), 0.055);
        shake.TweenProperty(panel, "position", basePosition, 0.055);
        panel.Modulate = new Color(1.35f, 0.55f, 0.48f, 1f);
        var flash = CreateTween();
        flash.TweenProperty(panel, "modulate", new Color(1f, 1f, 1f, 1f), 0.45);

        var label = new Label
        {
            Text = $"-{amount}",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Position = basePosition + new Vector2((panel.Size.X - 96f) / 2f, 38),
            Size = new Vector2(96, 44),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 30);
        label.AddThemeColorOverride("font_color", new Color(1f, 0.42f, 0.32f));
        label.AddThemeConstantOverride("outline_size", 6);
        label.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.02f, 0.015f, 0.95f));
        _seatLayer.AddChild(label);
        var floatTween = CreateTween().SetParallel(true);
        floatTween.TweenProperty(label, "position", label.Position + new Vector2(0, -38), 0.75)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        floatTween.TweenProperty(label, "modulate:a", 0.0, 0.35).SetDelay(0.4);
        floatTween.Chain().TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(label))
            {
                label.QueueFree();
            }
        }));
    }

    private void PlayHealAnimation(Control panel, int amount)
    {
        var basePosition = panel.Position;
        panel.Modulate = new Color(0.65f, 1.25f, 0.68f, 1f);
        var flash = CreateTween();
        flash.TweenProperty(panel, "modulate", new Color(1f, 1f, 1f, 1f), 0.45);

        var label = new Label
        {
            Text = $"+{amount}",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Position = basePosition + new Vector2((panel.Size.X - 96f) / 2f, 38),
            Size = new Vector2(96, 44),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 30);
        label.AddThemeColorOverride("font_color", new Color(0.55f, 0.95f, 0.58f));
        label.AddThemeConstantOverride("outline_size", 6);
        label.AddThemeColorOverride("font_outline_color", new Color(0.015f, 0.06f, 0.02f, 0.95f));
        _seatLayer.AddChild(label);
        var floatTween = CreateTween().SetParallel(true);
        floatTween.TweenProperty(label, "position", label.Position + new Vector2(0, -38), 0.75)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        floatTween.TweenProperty(label, "modulate:a", 0.0, 0.35).SetDelay(0.4);
        floatTween.Chain().TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(label))
            {
                label.QueueFree();
            }
        }));
    }

    private void ShowVictoryBanner(GameWinner winner)
    {
        if (_victoryBanner is not null && IsInstanceValid(_victoryBanner))
        {
            _victoryBanner.QueueFree();
        }

        var banner = new Label
        {
            Text = WinnerText(winner),
            Position = new Vector2(390, 292),
            Size = new Vector2(680, 140),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        banner.AddThemeFontSizeOverride("font_size", 56);
        banner.AddThemeColorOverride("font_color", new Color(1f, 0.84f, 0.42f));
        banner.AddThemeConstantOverride("outline_size", 10);
        banner.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.025f, 0.015f, 0.95f));
        _gameArea.AddChild(banner);
        _victoryBanner = banner;
        banner.PivotOffset = banner.Size / 2f;
        banner.Scale = new Vector2(1.7f, 1.7f);
        banner.Modulate = new Color(1f, 1f, 1f, 0f);
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(banner, "scale", Vector2.One, 0.45)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(banner, "modulate", new Color(1f, 1f, 1f, 1f), 0.4);
        tween.Chain().TweenInterval(1.1);
        tween.Chain().TweenProperty(banner, "modulate:a", 0.0, 0.45);
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(banner))
            {
                banner.QueueFree();
            }

            if (ReferenceEquals(_victoryBanner, banner))
            {
                _victoryBanner = null;
            }
        }));
    }

    /// <summary>
    /// Places the other seats around the perimeter of the play field and the viewer's own seat
    /// at the bottom-right, similar to the classic 三国杀OL identity-table composition.
    /// </summary>
    private void RenderSeatCards(GameView view)
    {
        ClearChildren(_seatLayer);
        _seatPanels.Clear();
        _skillBar = null;
        var self = view.Players.FirstOrDefault(player => player.Id == _humanPlayerId);
        var seatOrder = view.Players.OrderBy(player => player.Id).ToList();
        var selfIndex = seatOrder.FindIndex(player => player.Id == _humanPlayerId);
        var opponents = seatOrder
            .Where(player => player.Id != _humanPlayerId)
            .OrderBy(player => selfIndex < 0
                ? player.Id
                : (player.Id - seatOrder[selfIndex].Id + view.Players.Count) % view.Players.Count)
            .ToArray();
        var topPositions = new[]
        {
            new Vector2(242, 2),
            new Vector2(526, 2),
            new Vector2(810, 2),
        };
        var leftPositions = new[] { new Vector2(8, 100), new Vector2(8, 324) };
        var rightPositions = new[] { new Vector2(1044, 100), new Vector2(1044, 324) };
        var slots = new List<Vector2>();
        if (opponents.Length <= 4)
        {
            // 5 人局（4 个对手）逆时针：右侧居中 → 顶排偏右 → 顶排偏左 → 左侧居中。
            slots.Add(new Vector2(1044, 180));
            slots.Add(new Vector2(680, 6));
            slots.Add(new Vector2(372, 6));
            slots.Add(new Vector2(8, 180));
        }
        else
        {
            // 8 人局（7 个对手）逆时针，从自己（左下）出发：右列（自下而上）→ 顶排（自右向左）→ 左列（自上而下）。
            // 184×214 座位：顶排 Y 2..216，左右列 Y 100..314 / 324..538，X 8..192 与 1044..1228，
            // 与顶排左右两座各错开 50px，底部停在 Y=544 分割线之上。
            slots.Add(rightPositions[1]);
            slots.Add(rightPositions[0]);
            slots.Add(topPositions[2]);
            slots.Add(topPositions[1]);
            slots.Add(topPositions[0]);
            slots.Add(leftPositions[0]);
            slots.Add(leftPositions[1]);
        }

        for (var i = 0; i < opponents.Length && i < slots.Count; i++)
        {
            var seatCard = BuildPlayerPanel(opponents[i], view);
            seatCard.Position = slots[i];
            seatCard.Size = OpponentSeatSize;
            _seatLayer.AddChild(seatCard);
            _seatPanels[opponents[i].Id] = seatCard;
            Callable.From(() =>
            {
                if (IsInstanceValid(seatCard))
                {
                    seatCard.Size = OpponentSeatSize;
                }
            }).CallDeferred();
        }

        if (self is not null)
        {
            var selfCard = BuildSelfHeroPanel(self, view);
            selfCard.Position = new Vector2(8, 548);
            selfCard.Size = SelfSeatSize;
            _seatLayer.AddChild(selfCard);
            _seatPanels[self.Id] = selfCard;
            Callable.From(() =>
            {
                if (IsInstanceValid(selfCard))
                {
                    selfCard.Size = SelfSeatSize;
                }
            }).CallDeferred();
        }
    }

    private Control BuildHpMagatama(PlayerView player, float orbSize)
    {
        var row = new HFlowContainer
        {
            Alignment = FlowContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        row.AddThemeConstantOverride("h_separation", 1);
        row.AddThemeConstantOverride("v_separation", 1);
        var maxHp = Math.Max(1, player.MaxHp);
        var lit = Math.Clamp(player.Hp, 0, maxHp);
        for (var i = 0; i < maxHp; i++)
        {
            var filled = player.Alive && i < lit;
            row.AddChild(new TextureRect
            {
                Texture = filled ? _magatamaFull : _magatamaEmpty,
                SelfModulate = HpMagatamaTint(player, filled),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(orbSize, orbSize),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }

        return row;
    }

    private Control BuildSelfHpDisplay(PlayerView player)
    {
        if (player.MaxHp > 5)
        {
            var number = new Label
            {
                Text = $"体力 {player.Hp} / {player.MaxHp}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            number.AddThemeFontSizeOverride("font_size", 20);
            number.AddThemeColorOverride(
                "font_color",
                player.Hp <= 1 ? new Color(1f, 0.52f, 0.42f) : new Color(1f, 0.83f, 0.55f));
            return number;
        }

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 3);
        var caption = new Label
        {
            Text = "体力",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        caption.AddThemeFontSizeOverride("font_size", 12);
        caption.AddThemeColorOverride("font_color", new Color(0.9f, 0.86f, 0.74f));
        row.AddChild(caption);
        row.AddChild(BuildHpMagatama(player, 16f));
        return row;
    }

    private Control BuildOpponentHpDisplay(PlayerView player)
    {
        if (player.MaxHp > 5)
        {
            var number = new Label
            {
                Text = $"体力 {player.Hp} / {player.MaxHp}",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 20),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            number.AddThemeFontSizeOverride("font_size", 15);
            number.AddThemeColorOverride(
                "font_color",
                player.Hp <= 1 ? new Color(1f, 0.52f, 0.42f) : new Color(1f, 0.83f, 0.55f));
            return number;
        }

        return BuildHpMagatama(player, 20f);
    }

    private Control BuildSelfEquipmentGrid(PlayerView player)
    {
        var grid = new GridContainer
        {
            Columns = 3,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        grid.AddThemeConstantOverride("h_separation", 3);
        grid.AddThemeConstantOverride("v_separation", 3);
        string EquippedDisplay(string slot)
        {
            var card = player.Equipment.FirstOrDefault(item => item.Slot == slot);
            return card is null ? "—" : FormatSelfEquipDisplay(card);
        }

        string EquippedTooltip(string slot)
        {
            var card = player.Equipment.FirstOrDefault(item => item.Slot == slot);
            return card is null ? "无" : FormatSelfEquipDisplay(card);
        }

        var judgment = player.JudgmentArea.Count == 0
            ? "—"
            : string.Join("/", player.JudgmentArea.Select(card => card.Name));
        var slots = new (string Caption, string Value, string Tip, bool IsJudgment)[]
        {
            ("武器", EquippedDisplay("Weapon"), EquippedTooltip("Weapon"), false),
            ("防具", EquippedDisplay("Armor"), EquippedTooltip("Armor"), false),
            ("宝物", EquippedDisplay("Treasure"), EquippedTooltip("Treasure"), false),
            ("进攻马", EquippedDisplay("OffensiveHorse"), EquippedTooltip("OffensiveHorse"), false),
            ("防御马", EquippedDisplay("DefensiveHorse"), EquippedTooltip("DefensiveHorse"), false),
            ("判定", judgment, judgment == "—" ? "无" : judgment, true),
        };
        foreach (var (caption, value, tip, isJudgment) in slots)
        {
            var tile = new PanelContainer
            {
                // 32 → 30：为自己武将面板腾出内部横向分割线所需的高度，总高仍为 284。
                CustomMinimumSize = new Vector2(0, 30),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                TooltipText = $"{caption}：{tip}",
            };
            var filled = value != "—";
            var tileStyle = MakePanelStyle(
                filled
                    ? (isJudgment ? new Color(0.28f, 0.09f, 0.16f, 0.92f) : new Color(0.16f, 0.12f, 0.06f, 0.92f))
                    : new Color(0.035f, 0.05f, 0.055f, 0.7f),
                filled
                    ? (isJudgment ? new Color(0.92f, 0.42f, 0.56f, 0.95f) : new Color(0.76f, 0.6f, 0.3f, 0.95f))
                    : new Color(0.25f, 0.25f, 0.22f, 0.75f));
            tileStyle.ContentMarginLeft = 4;
            tileStyle.ContentMarginRight = 4;
            tileStyle.ContentMarginTop = 1;
            tileStyle.ContentMarginBottom = 1;
            tileStyle.CornerRadiusTopLeft = 3;
            tileStyle.CornerRadiusTopRight = 3;
            tileStyle.CornerRadiusBottomLeft = 3;
            tileStyle.CornerRadiusBottomRight = 3;
            tile.AddThemeStyleboxOverride("panel", tileStyle);
            var tileBox = new VBoxContainer();
            tileBox.AddThemeConstantOverride("separation", 0);
            tile.AddChild(tileBox);
            var captionLabel = new Label
            {
                Text = caption,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            captionLabel.AddThemeFontSizeOverride("font_size", 10);
            captionLabel.AddThemeColorOverride("font_color", new Color(0.68f, 0.64f, 0.52f));
            tileBox.AddChild(captionLabel);
            var valueLabel = new Label
            {
                Text = value,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            valueLabel.AddThemeFontSizeOverride("font_size", 12);
            valueLabel.AddThemeColorOverride(
                "font_color",
                filled ? new Color(0.95f, 0.85f, 0.64f) : new Color(0.52f, 0.52f, 0.46f));
            tileBox.AddChild(valueLabel);
            grid.AddChild(tile);
        }

        return grid;
    }

    private Control BuildCompactSlotChips(PlayerView player)
    {
        var row = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        row.AddThemeConstantOverride("separation", 2);
        CardView? EquippedCard(string slot) =>
            player.Equipment.FirstOrDefault(card => card.Slot == slot);
        var weaponCard = EquippedCard("Weapon");
        var armorCard = EquippedCard("Armor");
        var offHorse = EquippedCard("OffensiveHorse");
        var defHorse = EquippedCard("DefensiveHorse");
        var treasureCard = EquippedCard("Treasure");
        var hasJudgment = player.JudgmentArea.Count > 0;
        var judgmentShort = hasJudgment
            ? string.Join("", player.JudgmentArea.Select(ShortJudgmentName))
            : "判";
        var judgmentTip = hasJudgment
            ? string.Join(" / ", player.JudgmentArea.Select(card => card.Name))
            : "—";
        var slots = new (string Display, string Tip, bool Filled, bool IsJudgment)[]
        {
            (weaponCard is null ? "武" : ShortEquipName(weaponCard),
                $"武器：{(weaponCard is null ? "—" : FormatSelfEquipDisplay(weaponCard))}",
                weaponCard is not null, false),
            (armorCard is null ? "防" : ShortEquipName(armorCard),
                $"防具：{(armorCard is null ? "—" : FormatSelfEquipDisplay(armorCard))}",
                armorCard is not null, false),
            (treasureCard is null ? "宝" : ShortEquipName(treasureCard),
                $"宝物：{(treasureCard is null ? "—" : FormatSelfEquipDisplay(treasureCard))}",
                treasureCard is not null, false),
            (offHorse is null ? "-1" : ShortEquipName(offHorse),
                $"进攻马：{(offHorse is null ? "—" : FormatSelfEquipDisplay(offHorse))}",
                offHorse is not null, false),
            (defHorse is null ? "+1" : ShortEquipName(defHorse),
                $"防御马：{(defHorse is null ? "—" : FormatSelfEquipDisplay(defHorse))}",
                defHorse is not null, false),
            (judgmentShort, $"判定：{judgmentTip}", hasJudgment, true),
        };
        foreach (var (display, tip, filled, isJudgment) in slots)
        {
            var tile = new PanelContainer
            {
                CustomMinimumSize = new Vector2(0, 22),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                TooltipText = tip,
            };
            var tileStyle = MakePanelStyle(
                filled
                    ? (isJudgment ? new Color(0.32f, 0.1f, 0.18f, 0.94f) : new Color(0.22f, 0.16f, 0.06f, 0.94f))
                    : new Color(0.03f, 0.045f, 0.055f, 0.42f),
                filled
                    ? (isJudgment ? new Color(0.95f, 0.46f, 0.6f, 0.95f) : new Color(0.84f, 0.66f, 0.32f, 0.96f))
                    : new Color(0.22f, 0.22f, 0.2f, 0.45f));
            tileStyle.ContentMarginLeft = 1;
            tileStyle.ContentMarginRight = 1;
            tileStyle.ContentMarginTop = 0;
            tileStyle.ContentMarginBottom = 0;
            tileStyle.CornerRadiusTopLeft = 3;
            tileStyle.CornerRadiusTopRight = 3;
            tileStyle.CornerRadiusBottomLeft = 3;
            tileStyle.CornerRadiusBottomRight = 3;
            tile.AddThemeStyleboxOverride("panel", tileStyle);
            var label = new Label
            {
                Text = display,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipText = true,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            label.AddThemeFontSizeOverride("font_size", 11);
            label.AddThemeColorOverride(
                "font_color",
                filled
                    ? (isJudgment ? new Color(1f, 0.84f, 0.88f) : new Color(1f, 0.9f, 0.64f))
                    : new Color(0.45f, 0.45f, 0.42f, 0.7f));
            tile.AddChild(label);
            row.AddChild(tile);
        }

        return row;
    }

    private Control BuildSelfHeroPanel(PlayerView player, GameView view)
    {
        var isCurrent = view.CurrentPlayerId == player.Id && view.Winner == (int)GameWinner.None;
        var panel = new PanelContainer
        {
            CustomMinimumSize = SelfSeatSize,
        };
        var background = isCurrent
            ? new Color(0.16f, 0.12f, 0.07f, 0.95f)
            : new Color(0.055f, 0.075f, 0.075f, 0.95f);
        var border = isCurrent
            ? new Color(1f, 0.82f, 0.42f, 1f)
            : new Color(0.78f, 0.62f, 0.34f, 0.95f);
        if (!player.Alive)
        {
            background = new Color(0.035f, 0.035f, 0.04f, 0.92f);
            border = new Color(0.32f, 0.29f, 0.25f, 0.85f);
            panel.Modulate = new Color(0.74f, 0.72f, 0.68f, 0.92f);
        }

        var style = MakePanelStyle(background, border);
        style.ContentMarginLeft = 10;
        style.ContentMarginRight = 10;
        style.ContentMarginTop = 8;
        style.ContentMarginBottom = 8;
        panel.AddThemeStyleboxOverride("panel", style);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 3);
        panel.AddChild(box);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 8);
        box.AddChild(top);

        var portrait = BuildPortraitFrame(player, self: true, isCurrent);
        portrait.CustomMinimumSize = new Vector2(96, 128);
        portrait.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        top.AddChild(portrait);

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        info.AddThemeConstantOverride("separation", 1);
        top.AddChild(info);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 5);
        info.AddChild(headerRow);
        var header = new Label
        {
            Text = $"{(isCurrent ? "▶ " : "")}你",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        header.AddThemeFontSizeOverride("font_size", 17);
        header.AddThemeColorOverride("font_color", new Color(0.96f, 0.85f, 0.61f));
        header.AddThemeConstantOverride("outline_size", 2);
        header.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.01f, 0.9f));
        headerRow.AddChild(header);
        headerRow.AddChild(BuildIdentityBadge(player, fullName: true));

        var generalRow = new HBoxContainer();
        generalRow.AddThemeConstantOverride("separation", 5);
        info.AddChild(generalRow);
        var generalLabel = new Label
        {
            Text = player.GeneralName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        generalLabel.AddThemeFontSizeOverride("font_size", 15);
        generalLabel.AddThemeColorOverride("font_color", new Color(0.94f, 0.9f, 0.78f));
        generalRow.AddChild(generalLabel);
        var rangeLabel = new Label
        {
            Text = $"攻距 {ComputeViewAttackRange(player)}",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TooltipText = "当前武器攻击范围",
        };
        rangeLabel.AddThemeFontSizeOverride("font_size", 11);
        rangeLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.76f, 0.56f));
        generalRow.AddChild(rangeLabel);

        info.AddChild(BuildSelfHpDisplay(player));

        var handLimit = ComputeEstimatedHandLimit(view, player);
        var overLimit = player.Alive && player.HandCount > handLimit;
        var handLine = new Label
        {
            Text = $"手牌 {player.HandCount} / {handLimit}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TooltipText = overLimit
                ? $"当前手牌 {player.HandCount} 张，超过手牌上限 {handLimit}（弃牌阶段需弃 {player.HandCount - handLimit} 张）"
                : $"当前手牌 {player.HandCount} 张，手牌上限 {handLimit}",
        };
        handLine.AddThemeFontSizeOverride("font_size", 14);
        handLine.AddThemeColorOverride(
            "font_color",
            overLimit ? new Color(1f, 0.62f, 0.36f) : new Color(0.9f, 0.86f, 0.74f));
        info.AddChild(handLine);

        var definition = GeneralCatalog.TryGet(player.GeneralId, out var found) ? found : null;
        if (player.HuashenCount > 0)
        {
            info.AddChild(BuildHuashenInlineStrip(player, self: true));
        }

        var displayedSkills = player.Skills.Count > 0
            ? (IReadOnlyList<string>)player.Skills
            : definition?.Skills ?? [];
        if (displayedSkills.Count > 0)
        {
            info.AddChild(BuildHorizontalSkillChips(player, displayedSkills));
        }

        // 面板内部分割线：上方「头像 / 体力 / 手牌 / 技能」区 与 下方装备判定栏之间。
        box.AddChild(BuildSelfPanelDivider());
        box.AddChild(BuildSelfEquipmentGrid(player));

        if (definition is not null)
        {
            // 装备判定栏 与 主动技能栏之间再加一条细分割线（仅在该武将有技能时出现）。
            box.AddChild(BuildSelfPanelDivider());
            var skillScroll = new ScrollContainer
            {
                CustomMinimumSize = new Vector2(0, 44),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            box.AddChild(skillScroll);
            _skillBar = new HFlowContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            _skillBar.AddThemeConstantOverride("h_separation", 6);
            _skillBar.AddThemeConstantOverride("v_separation", 3);
            skillScroll.AddChild(_skillBar);
        }

        return panel;
    }

    private Control BuildPlayerPanel(PlayerView player, GameView view)
    {
        var isCurrent = view.CurrentPlayerId == player.Id && view.Winner == (int)GameWinner.None;
        var panel = new PanelContainer
        {
            CustomMinimumSize = OpponentSeatSize,
        };
        var background = isCurrent
            ? new Color(0.16f, 0.12f, 0.07f, 0.93f)
            : new Color(0.035f, 0.055f, 0.08f, 0.84f);
        var border = isCurrent
            ? new Color(1f, 0.82f, 0.42f, 1f)
            : new Color(0.48f, 0.39f, 0.22f, 0.9f);
        if (!player.Alive)
        {
            background = new Color(0.035f, 0.035f, 0.04f, 0.82f);
            border = new Color(0.32f, 0.29f, 0.25f, 0.85f);
            panel.Modulate = new Color(0.74f, 0.72f, 0.68f, 0.92f);
        }

        var style = MakePanelStyle(background, border);
        style.ContentMarginLeft = 9;
        style.ContentMarginRight = 9;
        style.ContentMarginTop = 5;
        style.ContentMarginBottom = 5;
        panel.AddThemeStyleboxOverride("panel", style);
        var box = new VBoxContainer();
        // 184×214 的垂直预算：上下内边距 5+5，标题栏（15 号字）≈20，立绘 136，体力 20，装备判定 22，
        // 三个 2px 间隔共 6 —— 合计 214，面板不会被内容撑高而压到相邻座位 / 顶排下的安全间距。
        box.AddThemeConstantOverride("separation", 2);
        panel.AddChild(box);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 3);
        box.AddChild(headerRow);
        var seatNo = new Label
        {
            Text = $"{player.Id + 1}",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TooltipText = $"{player.Id + 1} 号位",
        };
        seatNo.AddThemeFontSizeOverride("font_size", 12);
        seatNo.AddThemeColorOverride("font_color", new Color(0.84f, 0.74f, 0.5f));
        headerRow.AddChild(seatNo);
        var header = new Label
        {
            Text = $"{(isCurrent ? "▶" : "")}{ShortPlayerName(view, player.Id)}",
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TooltipText = player.Name,
        };
        header.AddThemeFontSizeOverride("font_size", 15);
        header.AddThemeColorOverride("font_color", new Color(0.96f, 0.85f, 0.61f));
        header.AddThemeConstantOverride("outline_size", 2);
        header.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.01f, 0.9f));
        headerRow.AddChild(header);
        headerRow.AddChild(BuildIdentityBadge(player, fullName: false));

        var mainRow = new HBoxContainer();
        mainRow.AddThemeConstantOverride("separation", 5);
        box.AddChild(mainRow);
        var portrait = BuildPortraitFrame(player, false, isCurrent);
        // 102×136 严格保持 3:4，与 600×800 原画同比例，立绘更大更清晰。
        portrait.CustomMinimumSize = new Vector2(102, 136);
        portrait.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        mainRow.AddChild(portrait);
        var infoColumn = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        infoColumn.AddThemeConstantOverride("separation", 2);
        mainRow.AddChild(infoColumn);
        var handLabel = new Label
        {
            Text = player.HandCount == 0 ? "空手" : $"手牌 {player.HandCount}",
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        handLabel.AddThemeFontSizeOverride("font_size", 14);
        handLabel.AddThemeColorOverride(
            "font_color",
            player.HandCount == 0 ? new Color(0.62f, 0.62f, 0.58f) : new Color(0.92f, 0.88f, 0.76f));
        infoColumn.AddChild(handLabel);

        var viewerPlayer = view.Players.FirstOrDefault(candidate => candidate.Id == _humanPlayerId);
        if (viewerPlayer is not null && viewerPlayer.Alive && player.Alive)
        {
            var dist = ComputeViewDistance(view, viewerPlayer, player);
            var myRange = ComputeViewAttackRange(viewerPlayer);
            var inRange = dist <= myRange;
            var distanceTooltip = $"你到 {player.Name} 的距离：{dist}（你的攻击范围：{myRange}）";
            var distanceRow = new HBoxContainer();
            distanceRow.AddThemeConstantOverride("separation", 3);
            var distLabel = new Label
            {
                Text = $"距 {dist}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                TooltipText = distanceTooltip,
            };
            distLabel.AddThemeFontSizeOverride("font_size", 12);
            distLabel.AddThemeColorOverride(
                "font_color",
                inRange ? new Color(0.62f, 0.94f, 0.66f) : new Color(0.68f, 0.76f, 0.86f));
            distanceRow.AddChild(distLabel);
            // 同排右侧给出「攻 X」攻击范围提示（悬停可看完整说明），让距离与能否打到一目了然。
            var rangeLabel = new Label
            {
                Text = $"攻 {myRange}",
                HorizontalAlignment = HorizontalAlignment.Right,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                ClipText = true,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                TooltipText = distanceTooltip,
            };
            rangeLabel.AddThemeFontSizeOverride("font_size", 11);
            rangeLabel.AddThemeColorOverride(
                "font_color",
                inRange ? new Color(0.72f, 0.88f, 0.66f, 0.95f) : new Color(0.64f, 0.7f, 0.78f, 0.95f));
            distanceRow.AddChild(rangeLabel);
            infoColumn.AddChild(distanceRow);
        }

        var definition = GeneralCatalog.TryGet(player.GeneralId, out var found) ? found : null;
        if (player.HuashenCount > 0)
        {
            infoColumn.AddChild(BuildHuashenInlineStrip(player, self: false));
        }

        var displayedSkills = player.Skills.Count > 0
            ? (IReadOnlyList<string>)player.Skills
            : definition?.Skills ?? [];
        if (displayedSkills.Count > 0)
        {
            infoColumn.AddChild(BuildVerticalSkillChips(player, displayedSkills));
        }

        box.AddChild(BuildOpponentHpDisplay(player));
        box.AddChild(BuildCompactSlotChips(player));

        return panel;
    }

    private Control BuildPortraitFrame(
        PlayerView player,
        bool self,
        bool isCurrent,
        bool hoverPreview = true,
        int framePadding = 2)
    {
        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, self ? 150 : 66),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ClipContents = true,
        };
        var kingdom = (Kingdom)player.Kingdom;
        var (_, kingdomBorder, _) = KingdomColors(kingdom);
        var frameStyle = MakePanelStyle(
            new Color(0.015f, 0.025f, 0.03f, 0.95f),
            isCurrent
                ? new Color(1f, 0.84f, 0.42f, 1f)
                : kingdomBorder.Lerp(new Color(0.55f, 0.44f, 0.25f, 0.92f), 0.35f));
        frameStyle.ContentMarginLeft = framePadding;
        frameStyle.ContentMarginTop = framePadding;
        frameStyle.ContentMarginRight = framePadding;
        frameStyle.ContentMarginBottom = framePadding;
        frame.AddThemeStyleboxOverride("panel", frameStyle);
        var portrait = GetPortrait(player.GeneralId);
        if (portrait is not null)
        {
            frame.AddChild(new TextureRect
            {
                Texture = portrait,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        else
        {
            var emblem = new Label
            {
                Text = player.Alive ? "将" : "亡",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            emblem.AddThemeFontSizeOverride("font_size", self ? 122 : 58);
            emblem.AddThemeColorOverride(
                "font_color",
                player.Alive
                    ? (isCurrent ? new Color(1f, 0.77f, 0.32f) : new Color(0.8f, 0.56f, 0.26f))
                    : new Color(0.46f, 0.24f, 0.2f));
            emblem.AddThemeConstantOverride("outline_size", self ? 7 : 5);
            emblem.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.03f, 0.015f, 0.95f));
            frame.AddChild(emblem);
        }

        var overlayLayer = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        frame.AddChild(overlayLayer);

        var kingdomSeal = BuildKingdomSeal(kingdom, large: self);
        kingdomSeal.Position = new Vector2(3, 3);
        overlayLayer.AddChild(kingdomSeal);

        var marksOverlay = BuildPlayerMarksOverlay(player, self);
        if (marksOverlay is not null)
        {
            overlayLayer.AddChild(marksOverlay);
        }

        if (player.IsChained)
        {
            var chainBar = new PanelContainer
            {
                AnchorLeft = 0f,
                AnchorRight = 1f,
                AnchorTop = 1f,
                AnchorBottom = 1f,
                OffsetLeft = 2,
                OffsetRight = -2,
                OffsetTop = self ? -24 : -20,
                OffsetBottom = -2,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var chainStyle = MakePanelStyle(
                new Color(0.06f, 0.22f, 0.36f, 0.9f),
                new Color(0.45f, 0.82f, 1f, 0.95f));
            chainStyle.ContentMarginLeft = 2;
            chainStyle.ContentMarginRight = 2;
            chainStyle.ContentMarginTop = 0;
            chainStyle.ContentMarginBottom = 0;
            chainBar.AddThemeStyleboxOverride("panel", chainStyle);
            var chainLabel = new Label
            {
                Text = self ? "⛓ 铁索连环" : "⛓ 连环",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            chainLabel.AddThemeFontSizeOverride("font_size", self ? 11 : 10);
            chainLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.96f, 1f));
            chainBar.AddChild(chainLabel);
            overlayLayer.AddChild(chainBar);
        }

        if (player.IsFaceDown && player.Alive)
        {
            var bottomOffset = player.IsChained ? (self ? -26 : -22) : -2;
            var flipBar = new PanelContainer
            {
                AnchorLeft = 0f,
                AnchorRight = 1f,
                AnchorTop = 1f,
                AnchorBottom = 1f,
                OffsetLeft = 2,
                OffsetRight = -2,
                OffsetTop = bottomOffset - (self ? 22 : 18),
                OffsetBottom = bottomOffset,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var flipStyle = MakePanelStyle(
                new Color(0.24f, 0.14f, 0.34f, 0.92f),
                new Color(0.82f, 0.62f, 1f, 0.95f));
            flipStyle.ContentMarginLeft = 2;
            flipStyle.ContentMarginRight = 2;
            flipStyle.ContentMarginTop = 0;
            flipStyle.ContentMarginBottom = 0;
            flipBar.AddThemeStyleboxOverride("panel", flipStyle);
            var flipLabel = new Label
            {
                Text = self ? "↻ 武将翻面" : "↻ 翻面",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            flipLabel.AddThemeFontSizeOverride("font_size", self ? 11 : 10);
            flipLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.88f, 1f));
            flipBar.AddChild(flipLabel);
            overlayLayer.AddChild(flipBar);
        }

        if (!player.Alive)
        {
            var deadBadge = new PanelContainer
            {
                AnchorLeft = 0.5f,
                AnchorRight = 0.5f,
                AnchorTop = 0.5f,
                AnchorBottom = 0.5f,
                OffsetLeft = self ? -34 : -26,
                OffsetRight = self ? 34 : 26,
                OffsetTop = self ? -16 : -13,
                OffsetBottom = self ? 16 : 13,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var deadStyle = MakePanelStyle(
                new Color(0.36f, 0.06f, 0.06f, 0.9f),
                new Color(0.88f, 0.38f, 0.34f, 0.95f));
            deadStyle.ContentMarginLeft = 4;
            deadStyle.ContentMarginRight = 4;
            deadStyle.ContentMarginTop = 1;
            deadStyle.ContentMarginBottom = 1;
            deadStyle.CornerRadiusTopLeft = 4;
            deadStyle.CornerRadiusTopRight = 4;
            deadStyle.CornerRadiusBottomLeft = 4;
            deadStyle.CornerRadiusBottomRight = 4;
            deadBadge.AddThemeStyleboxOverride("panel", deadStyle);
            var deadLabel = new Label
            {
                Text = "阵 亡",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            deadLabel.AddThemeFontSizeOverride("font_size", self ? 16 : 13);
            deadLabel.AddThemeColorOverride("font_color", new Color(1f, 0.86f, 0.82f));
            deadBadge.AddChild(deadLabel);
            overlayLayer.AddChild(deadBadge);
        }

        if (hoverPreview)
        {
            frame.MouseEntered += () => ShowAvatarPreview(player.Id);
            frame.MouseExited += ScheduleHideGeneralPreview;
        }

        return frame;
    }

    private void ShowAvatarPreview(int playerId)
    {
        if (_generalPreview is null || _view is null)
        {
            return;
        }

        var player = _view.Players.FirstOrDefault(candidate => candidate.Id == playerId);
        if (player is null ||
            !GeneralCatalog.TryGet(player.GeneralId, out var definition) ||
            definition is null)
        {
            return;
        }

        _generalPreviewSerial++;
        _generalPreviewPlayerId = playerId;
        ClearChildren(_generalPreview);
        _generalPreview.CustomMinimumSize = new Vector2(336, 0);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        box.Alignment = BoxContainer.AlignmentMode.Center;
        _generalPreview.AddChild(box);

        var nameLabel = new Label
        {
            Text = player.GeneralName,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 22);
        nameLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.86f, 0.57f));
        nameLabel.AddThemeConstantOverride("outline_size", 3);
        nameLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.015f, 0.01f, 0.95f));
        box.AddChild(nameLabel);

        if (player.HuashenCount > 0)
        {
            _generalPreview.CustomMinimumSize = new Vector2(420, 0);
            box.AddChild(BuildHuashenPreviewSection(player));
        }

        // 整体预览只显示大头像（302x402 外框、1px 边距 -> 300x400 原画，完整 3:4 不裁剪）。
        var portraitCenter = new CenterContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var portrait = BuildPortraitFrame(
            player,
            self: true,
            isCurrent: false,
            hoverPreview: false,
            framePadding: 1);
        portrait.CustomMinimumSize = new Vector2(302, 402);
        portrait.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        portrait.MouseFilter = Control.MouseFilterEnum.Ignore;
        portraitCenter.AddChild(portrait);
        box.AddChild(portraitCenter);

        _generalPreview.Visible = true;
        _generalPreview.ResetSize();
        PositionGeneralPreview();
        Callable.From(PositionGeneralPreview).CallDeferred();
    }

    private void ShowSkillPreview(int playerId, string skill)
    {
        if (_generalPreview is null ||
            _view is null ||
            string.IsNullOrEmpty(skill) ||
            _view.Players.All(candidate => candidate.Id != playerId))
        {
            return;
        }

        _generalPreviewSerial++;
        _generalPreviewPlayerId = playerId;
        ClearChildren(_generalPreview);
        _generalPreview.CustomMinimumSize = new Vector2(380, 0);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        _generalPreview.AddChild(box);

        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("h_separation", 8);
        box.AddChild(titleRow);
        var nameLabel = new Label
        {
            Text = $"【{skill}】",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 22);
        nameLabel.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.56f));
        nameLabel.AddThemeConstantOverride("outline_size", 3);
        nameLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.015f, 0.01f, 0.95f));
        titleRow.AddChild(nameLabel);
        var kindLabel = new Label
        {
            Text = "技能预览",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        kindLabel.AddThemeFontSizeOverride("font_size", 12);
        kindLabel.AddThemeColorOverride("font_color", new Color(0.7f, 0.66f, 0.56f));
        titleRow.AddChild(kindLabel);

        box.AddChild(BuildPreviewDivider());
        var skillDescriptionText = GeneralPreviewData.Describe(skill);
        var description = new Label
        {
            Text = skillDescriptionText,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(340, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        description.AddThemeFontSizeOverride("font_size", 16);
        description.AddThemeColorOverride("font_color", new Color(0.9f, 0.87f, 0.78f));
        description.AddThemeConstantOverride("line_spacing", 4);
        box.AddChild(description);

        if (skill == "化身")
        {
            var targetPlayer = _view.Players.FirstOrDefault(candidate => candidate.Id == playerId);
            if (targetPlayer is { HuashenCount: > 0 })
            {
                _generalPreview.CustomMinimumSize = new Vector2(420, 0);
                box.AddChild(BuildPreviewDivider());
                box.AddChild(BuildHuashenPreviewSection(targetPlayer));
            }
        }

        _generalPreview.Visible = true;
        _generalPreview.ResetSize();
        PositionGeneralPreview();
        Callable.From(PositionGeneralPreview).CallDeferred();
    }

    private static ColorRect BuildPreviewDivider() => new()
    {
        Color = new Color(0.62f, 0.52f, 0.32f, 0.55f),
        CustomMinimumSize = new Vector2(0, 1),
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    private void PositionGeneralPreview()
    {
        if (_generalPreview is null ||
            !IsInstanceValid(_generalPreview) ||
            !_generalPreview.Visible)
        {
            return;
        }

        _generalPreview.ResetSize();
        var size = _generalPreview.Size;

        var area = _gameArea.Size;
        var anchorPosition = _gameArea.GetLocalMousePosition();
        var anchorSize = Vector2.Zero;
        if (_generalPreviewPlayerId is { } playerId &&
            _seatPanels.TryGetValue(playerId, out var seat) &&
            IsInstanceValid(seat))
        {
            anchorPosition = seat.Position;
            anchorSize = seat.Size;
        }

        var x = Mathf.Clamp(
            anchorPosition.X + anchorSize.X / 2f - size.X / 2f,
            8f,
            Math.Max(8f, area.X - size.X - 8f));
        var below = anchorPosition.Y + anchorSize.Y + 8f;
        var above = anchorPosition.Y - size.Y - 8f;
        var y = below + size.Y <= area.Y - 8f
            ? below
            : above >= 8f
                ? above
                : Mathf.Clamp(below, 8f, Math.Max(8f, area.Y - size.Y - 8f));
        _generalPreview.Position = new Vector2(x, y);
    }

    private void ScheduleHideGeneralPreview()
    {
        if (_generalPreview is null || !IsInstanceValid(_generalPreview))
        {
            return;
        }

        var serial = ++_generalPreviewSerial;
        GetTree().CreateTimer(0.4).Timeout += () =>
        {
            if (serial != _generalPreviewSerial ||
                _generalPreview is null ||
                !IsInstanceValid(_generalPreview) ||
                !_generalPreview.Visible)
            {
                return;
            }

            var mouse = GetViewport().GetMousePosition();
            if (_generalPreview.GetGlobalRect().HasPoint(mouse))
            {
                return;
            }

            if (_generalPreviewPlayerId is { } playerId &&
                _seatPanels.TryGetValue(playerId, out var seat) &&
                IsInstanceValid(seat) &&
                seat.GetGlobalRect().HasPoint(mouse))
            {
                return;
            }

            HideGeneralPreview();
        };
    }

    private void HideGeneralPreview()
    {
        _generalPreviewSerial++;
        _generalPreviewPlayerId = null;
        if (_generalPreview is not null && IsInstanceValid(_generalPreview))
        {
            _generalPreview.Visible = false;
        }
    }

    private HFlowContainer BuildHorizontalSkillChips(PlayerView player, IReadOnlyList<string> skills)
    {
        var flow = new HFlowContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        flow.AddThemeConstantOverride("h_separation", 5);
        flow.AddThemeConstantOverride("v_separation", 4);
        foreach (var skill in skills)
        {
            flow.AddChild(BuildSkillChipButton(player, skill, self: true));
        }

        return flow;
    }

    private Control BuildVerticalSkillChips(PlayerView player, IReadOnlyList<string> skills)
    {
        if (skills.Count >= 3)
        {
            var grid = new GridContainer
            {
                Columns = 2,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            grid.AddThemeConstantOverride("h_separation", 3);
            grid.AddThemeConstantOverride("v_separation", 3);
            foreach (var skill in skills)
            {
                grid.AddChild(BuildSkillChipButton(player, skill, self: false));
            }

            return grid;
        }

        var box = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        box.AddThemeConstantOverride("separation", 3);
        foreach (var skill in skills)
        {
            box.AddChild(BuildSkillChipButton(player, skill, self: false));
        }

        return box;
    }

    private PlayOption? FindClickableActiveSkillOption(string skillName)
    {
        if (_pendingRequest is not PlayPhaseRequest play || play.PlayerId != _humanPlayerId)
        {
            return null;
        }

        var exact = play.Options.FirstOrDefault(option =>
            option.Kind == PlayOptionKind.UseSkill &&
            string.Equals(option.SkillId, skillName, StringComparison.Ordinal));
        if (exact is not null)
        {
            return exact;
        }

        var prefixed = play.Options
            .Where(option =>
                option.Kind == PlayOptionKind.UseSkill &&
                !string.IsNullOrEmpty(option.SkillId) &&
                option.SkillId.StartsWith($"{skillName}·", StringComparison.Ordinal))
            .ToList();
        return prefixed.Count == 1 ? prefixed[0] : null;
    }

    private Button BuildSkillChipButton(PlayerView player, string skill, bool self)
    {
        var activeOption = self ? FindClickableActiveSkillOption(skill) : null;
        var canActivateNow = activeOption is not null;
        var button = new Button
        {
            Text = skill,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            SizeFlagsHorizontal = self ? Control.SizeFlags.ShrinkBegin : Control.SizeFlags.ExpandFill,
        };
        var normal = MakePanelStyle(
            canActivateNow ? new Color(0.24f, 0.16f, 0.05f, 0.98f) : new Color(0.05f, 0.07f, 0.075f, 0.96f),
            canActivateNow ? new Color(1f, 0.84f, 0.42f, 1f) : new Color(0.62f, 0.49f, 0.25f, 0.9f));
        var hover = MakePanelStyle(
            canActivateNow ? new Color(0.36f, 0.24f, 0.07f, 1f) : new Color(0.16f, 0.12f, 0.065f, 0.98f),
            new Color(1f, 0.9f, 0.54f, 1f));
        if (canActivateNow)
        {
            normal.BorderWidthLeft = 2;
            normal.BorderWidthTop = 2;
            normal.BorderWidthRight = 2;
            normal.BorderWidthBottom = 2;
            hover.BorderWidthLeft = 2;
            hover.BorderWidthTop = 2;
            hover.BorderWidthRight = 2;
            hover.BorderWidthBottom = 2;
        }

        foreach (var style in new[] { normal, hover })
        {
            style.ContentMarginLeft = self ? 9 : 4;
            style.ContentMarginRight = self ? 9 : 4;
            style.ContentMarginTop = self ? 3 : 1;
            style.ContentMarginBottom = self ? 3 : 1;
            style.CornerRadiusTopLeft = self ? 5 : 4;
            style.CornerRadiusTopRight = self ? 5 : 4;
            style.CornerRadiusBottomLeft = self ? 5 : 4;
            style.CornerRadiusBottomRight = self ? 5 : 4;
        }

        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", hover);
        button.AddThemeStyleboxOverride("focus", hover);
        button.AddThemeFontSizeOverride("font_size", self ? 15 : 14);
        button.AddThemeColorOverride(
            "font_color",
            canActivateNow ? new Color(1f, 0.96f, 0.74f) : new Color(0.97f, 0.88f, 0.64f));
        button.AddThemeColorOverride("font_hover_color", new Color(1f, 0.98f, 0.86f));
        button.AddThemeColorOverride("font_pressed_color", new Color(1f, 0.98f, 0.86f));
        button.AddThemeConstantOverride("outline_size", 2);
        button.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.015f, 0.01f, 0.9f));
        button.CustomMinimumSize = new Vector2(self ? 54 : 0, self ? 28 : 25);
        button.MouseEntered += () => ShowSkillPreview(player.Id, skill);
        button.MouseExited += ScheduleHideGeneralPreview;
        if (self)
        {
            if (activeOption is not null)
            {
                var captured = activeOption;
                button.TooltipText = $"点击发动：{captured.Label}";
                button.Pressed += () =>
                {
                    HideGeneralPreview();
                    PlaySkillVoice(captured.SkillId, isHuman: true);
                    ResolveDecision(PlayerDecision.Option(captured.Id));
                };
            }
            else if (_pendingRequest is PlayPhaseRequest play && play.PlayerId == _humanPlayerId)
            {
                var capturedSkillName = skill;
                button.Pressed += () =>
                {
                    ShowSkillPreview(player.Id, capturedSkillName);
                    _playNotice = $"【{capturedSkillName}】当前不可发动（可能为被动/转化技、条件未满足或本回合已发动过）。";
                    Render();
                };
            }
        }

        return button;
    }

    private static Label SmallLabel(string text, int fontSize = 15)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    private PanelContainer BuildCardFace(CardView card)
    {
        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(148, 204),
            Size = new Vector2(148, 204),
            PivotOffset = new Vector2(74, 102),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var faceStyle = MakePanelStyle(
            new Color(0.025f, 0.035f, 0.04f, 0.98f),
            new Color(0.72f, 0.57f, 0.3f, 0.98f));
        faceStyle.BorderWidthLeft = 3;
        faceStyle.BorderWidthTop = 3;
        faceStyle.BorderWidthRight = 3;
        faceStyle.BorderWidthBottom = 3;
        faceStyle.CornerRadiusTopLeft = 7;
        faceStyle.CornerRadiusTopRight = 7;
        faceStyle.CornerRadiusBottomLeft = 7;
        faceStyle.CornerRadiusBottomRight = 7;
        faceStyle.ContentMarginLeft = 5;
        faceStyle.ContentMarginTop = 5;
        faceStyle.ContentMarginRight = 5;
        faceStyle.ContentMarginBottom = 5;
        panel.AddThemeStyleboxOverride("panel", faceStyle);

        var art = GetCardArt(card.DefinitionId);
        if (art is not null)
        {
            panel.AddChild(new TextureRect
            {
                Texture = art,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        else if (_uiCardFace is not null)
        {
            panel.AddChild(new TextureRect
            {
                Texture = _uiCardFace,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }

        var hasFace = card.Suit is >= 0 and <= 3 && card.Rank is >= 1 and <= 13;
        var isRed = hasFace && ((Suit)card.Suit is Suit.Heart or Suit.Diamond);
        var overlay = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        panel.AddChild(overlay);

        if (hasFace)
        {
            var suitPill = new PanelContainer
            {
                Position = new Vector2(3, 3),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var pillStyle = MakePanelStyle(
                new Color(0.03f, 0.04f, 0.05f, 0.82f),
                isRed ? new Color(0.86f, 0.34f, 0.28f, 0.75f) : new Color(0.65f, 0.68f, 0.74f, 0.65f));
            pillStyle.ContentMarginLeft = 5;
            pillStyle.ContentMarginRight = 5;
            pillStyle.ContentMarginTop = 1;
            pillStyle.ContentMarginBottom = 1;
            pillStyle.CornerRadiusTopLeft = 4;
            pillStyle.CornerRadiusTopRight = 4;
            pillStyle.CornerRadiusBottomLeft = 4;
            pillStyle.CornerRadiusBottomRight = 4;
            suitPill.AddThemeStyleboxOverride("panel", pillStyle);

            var suitLabel = new Label
            {
                Text = $"{SuitSymbol((Suit)card.Suit)}{RankName(card.Rank)}",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            suitLabel.AddThemeFontSizeOverride("font_size", 17);
            suitLabel.AddThemeConstantOverride("outline_size", 3);
            suitLabel.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.015f, 0.02f, 0.96f));
            suitLabel.AddThemeColorOverride(
                "font_color",
                isRed ? new Color(1f, 0.38f, 0.32f) : new Color(0.95f, 0.97f, 1f));
            suitPill.AddChild(suitLabel);
            overlay.AddChild(suitPill);
        }

        if (CardCornerTag(card) is { } tag)
        {
            var tagPill = new PanelContainer
            {
                AnchorLeft = 1f,
                AnchorRight = 1f,
                AnchorTop = 0f,
                AnchorBottom = 0f,
                OffsetLeft = -36,
                OffsetRight = -3,
                OffsetTop = 3,
                OffsetBottom = 24,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var tagStyle = MakePanelStyle(tag.Bg, new Color(0.95f, 0.84f, 0.56f, 0.75f));
            tagStyle.ContentMarginLeft = 4;
            tagStyle.ContentMarginRight = 4;
            tagStyle.ContentMarginTop = 0;
            tagStyle.ContentMarginBottom = 0;
            tagStyle.CornerRadiusTopLeft = 4;
            tagStyle.CornerRadiusTopRight = 4;
            tagStyle.CornerRadiusBottomLeft = 4;
            tagStyle.CornerRadiusBottomRight = 4;
            tagPill.AddThemeStyleboxOverride("panel", tagStyle);

            var tagLabel = new Label
            {
                Text = tag.Text,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            tagLabel.AddThemeFontSizeOverride("font_size", 12);
            tagLabel.AddThemeColorOverride("font_color", tag.TextColor);
            tagPill.AddChild(tagLabel);
            overlay.AddChild(tagPill);
        }

        var nameBackdrop = new ColorRect
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -36,
            OffsetBottom = 0,
            Color = new Color(0.02f, 0.025f, 0.03f, 0.62f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        overlay.AddChild(nameBackdrop);

        var nameLabel = new Label
        {
            Text = card.Name,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 23);
        nameLabel.AddThemeConstantOverride("outline_size", 6);
        nameLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.015f, 0.01f, 0.98f));
        nameLabel.AddThemeColorOverride(
            "font_color",
            isRed ? new Color(1f, 0.89f, 0.74f) : new Color(0.95f, 0.94f, 0.84f));
        panel.AddChild(nameLabel);
        return panel;
    }

    private void RenderHand(GameView view)
    {
        ClearChildren(_handFlow);
        var previousIds = new HashSet<int>(_lastHandCardIds);
        _lastHandCardIds.Clear();
        _lastHandCardIds.AddRange(view.Hand.Select(card => card.CardId));

        var choose = _pendingRequest as ChooseCardsRequest;
        var showCardModal = choose is not null && ShouldShowCardChoiceModal(view, choose);
        var displayedCards = view.Hand.Select(card => (Card: card, InHand: true)).ToList();
        if (choose is not null && !showCardModal)
        {
            _selectedCards.RemoveWhere(id => !choose.CandidateCardIds.Contains(id));
            var seenIds = new HashSet<int>(view.Hand.Select(card => card.CardId));
            foreach (var candidateId in choose.CandidateCardIds)
            {
                if (seenIds.Add(candidateId) && view.KnownCards.TryGetValue(candidateId, out var knownCard))
                {
                    displayedCards.Add((knownCard, false));
                }
            }
        }

        if (displayedCards.Count == 0)
        {
            _handFlow.AddChild(SmallLabel("（空手牌）"));
            return;
        }

        const float cardWidth = 148f;
        const float cardHeight = 204f;
        const float topInset = 48f;
        var count = displayedCards.Count;
        var availableWidth = _handFlow.Size.X > 0 ? _handFlow.Size.X : 952f;
        var pitch = count <= 1
            ? 0f
            : Math.Min(cardWidth + 10f, (availableWidth - cardWidth) / (count - 1));
        pitch = Math.Max(36f, pitch);
        var totalWidth = (count - 1) * pitch + cardWidth;
        var startX = (availableWidth - totalWidth) / 2f;
        var newCardIndex = 0;

        var playableInPlayPhase = choose is null ? ComputePlayableHandCardIds(view) : null;
        for (var index = 0; index < count; index++)
        {
            var card = displayedCards[index].Card;
            var inHand = displayedCards[index].InHand;
            var isChoice = choose is not null;
            var isCandidate = !isChoice || choose!.CandidateCardIds.Contains(card.CardId);
            var isPlayableNow = playableInPlayPhase is null || playableInPlayPhase.Contains(card.CardId);
            var isSelected = isChoice
                ? _selectedCards.Contains(card.CardId)
                : _selectedHandCardIds.Contains(card.CardId);
            var isNew = inHand && !previousIds.Contains(card.CardId);
            var restingGlow = isSelected ? 1f : (isChoice && isCandidate ? 0.38f : 0f);
            var basePosition = Vector2.Zero;

            var holder = new Control
            {
                Position = new Vector2(startX + index * pitch, topInset),
                Size = new Vector2(cardWidth, cardHeight),
                MouseFilter = isCandidate ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore,
                MouseDefaultCursorShape = (isCandidate && isPlayableNow) ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow,
                ZIndex = isSelected ? 100 : (isNew ? 1 : 0),
            };
            var panel = BuildCardFace(card);
            panel.Position = basePosition;
            if ((isChoice && !isCandidate) || (!isChoice && !isPlayableNow && !isSelected))
            {
                panel.SelfModulate = isChoice
                    ? new Color(0.55f, 0.55f, 0.55f, 0.55f)
                    : new Color(0.58f, 0.58f, 0.6f, 0.88f);
            }

            var glow = new Panel
            {
                Modulate = new Color(1f, 1f, 1f, restingGlow),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var glowStyle = MakePanelStyle(
                new Color(0.3f, 0.22f, 0.05f, 0.08f),
                new Color(1f, 0.83f, 0.42f, 1f));
            glowStyle.BorderWidthLeft = 3;
            glowStyle.BorderWidthTop = 3;
            glowStyle.BorderWidthRight = 3;
            glowStyle.BorderWidthBottom = 3;
            glowStyle.CornerRadiusTopLeft = 8;
            glowStyle.CornerRadiusTopRight = 8;
            glowStyle.CornerRadiusBottomLeft = 8;
            glowStyle.CornerRadiusBottomRight = 8;
            glow.AddThemeStyleboxOverride("panel", glowStyle);
            panel.AddChild(glow);

            if (isSelected)
            {
                panel.Position = basePosition + new Vector2(0f, -24f);
                panel.Scale = new Vector2(1.08f, 1.08f);
                panel.SelfModulate = new Color(1.24f, 1.16f, 0.92f);
            }

            holder.AddChild(panel);
            holder.MouseEntered += () =>
            {
                if (isSelected || !isCandidate || (!isChoice && !isPlayableNow))
                {
                    return;
                }

                AnimateHandCard(
                    holder,
                    panel,
                    glow,
                    basePosition + new Vector2(0f, -18f),
                    0f,
                    1.06f,
                    1f,
                    90,
                    0.14);
            };
            holder.MouseExited += () =>
            {
                if (isSelected || !isCandidate || (!isChoice && !isPlayableNow))
                {
                    return;
                }

                AnimateHandCard(holder, panel, glow, basePosition, 0f, 1f, restingGlow, 0, 0.16);
            };
            holder.GuiInput += evt =>
            {
                if (evt is InputEventMouseButton mouseButton &&
                    mouseButton.Pressed &&
                    mouseButton.ButtonIndex == MouseButton.Left)
                {
                    OnHandCardClicked(view, card.CardId);
                }
            };
            _handFlow.AddChild(holder);
            Callable.From(() =>
            {
                if (IsInstanceValid(panel))
                {
                    panel.Size = new Vector2(cardWidth, cardHeight);
                }
            }).CallDeferred();

            if (isNew && !isSelected)
            {
                var delay = newCardIndex++ * 0.035;
                panel.Modulate = new Color(1f, 1f, 1f, 0f);
                panel.Position = basePosition + new Vector2(0f, 18f);
                panel.Scale = new Vector2(0.86f, 0.86f);
                var entrance = panel.CreateTween().SetParallel(true);
                entrance.TweenProperty(panel, "modulate", new Color(1f, 1f, 1f, 1f), 0.24)
                    .SetDelay(delay);
                entrance.TweenProperty(panel, "position", basePosition, 0.34)
                    .SetDelay(delay)
                    .SetTrans(Tween.TransitionType.Back)
                    .SetEase(Tween.EaseType.Out);
                entrance.TweenProperty(panel, "scale", Vector2.One, 0.34)
                    .SetDelay(delay)
                    .SetTrans(Tween.TransitionType.Back)
                    .SetEase(Tween.EaseType.Out);
            }
        }
    }

    private void AnimateHandCard(
        Control holder,
        Control cardPanel,
        CanvasItem glow,
        Vector2 targetPosition,
        float targetRotation,
        float targetScale,
        float targetGlowAlpha,
        int targetZIndex,
        double duration)
    {
        holder.ZIndex = targetZIndex;
        var tween = cardPanel.CreateTween().SetParallel(true);
        tween.TweenProperty(cardPanel, "position", targetPosition, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(cardPanel, "rotation", targetRotation, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(cardPanel, "scale", Vector2.One * targetScale, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glow, "modulate:a", targetGlowAlpha, duration);
    }

    private void AnimateScale(Control control, float target, double duration)
    {
        var tween = CreateTween();
        tween.TweenProperty(control, "scale", Vector2.One * target, duration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    private void AnimateCardPlay(GameView view, PlayOption option)
    {
        if (option.CardId is not { } cardId)
        {
            return;
        }

        var card = view.Hand.FirstOrDefault(candidate => candidate.CardId == cardId);
        if (card is null)
        {
            return;
        }

        var displayName = option.CardName ?? card.Name;
        var caption = $"{ShortPlayerName(view, _humanPlayerId)} · {displayName}";
        if (option.TargetIds.Count > 0)
        {
            caption += " → " + string.Join("、", option.TargetIds.Select(id => ShortPlayerName(view, id)));
        }

        SpawnTableCardEffect(card, HandCardStartPosition(view, cardId), caption, option.TargetIds);
        // 转化技（武圣/龙胆/奇袭/火计…）由 ExecutePlayOption 播放技能台词，
        // 不再同时报牌名，避免两条语音叠在一起。
        if (SkillNameForVariant(option.Variant) is null)
        {
            PlayVoiceForCard(VoiceKeyForCardName(displayName), isHuman: true);
            PlayEquipSfxForCardName(displayName);
        }
        var playedDefinition = CardCatalog.All.FirstOrDefault(candidate => candidate.Name == displayName);
        if (playedDefinition is { Category: CardCategory.Equipment } equipmentDefinition)
        {
            if (equipmentDefinition.Id == "muniu")
            {
                PlayTreasureInstallEffect(_humanPlayerId);
            }
            else
            {
                PlayEquipmentInstallEffect(_humanPlayerId, equipmentDefinition.Id);
            }
        }
        TryPlayEquippedWeaponUseEffects(view, _humanPlayerId, displayName, option.Variant, option.TargetIds);
    }

    private void AnimateResponseCard(ChooseCardsRequest choose, int cardId)
    {
        if (_view is null)
        {
            return;
        }

        if ((!choose.Prompt.Contains("使用", StringComparison.Ordinal) &&
             !choose.Prompt.Contains("打出", StringComparison.Ordinal)) ||
            choose.Prompt.Contains("弃置", StringComparison.Ordinal))
        {
            return;
        }

        var card = _view.Hand.FirstOrDefault(candidate => candidate.CardId == cardId);
        if (card is null && !_view.KnownCards.TryGetValue(cardId, out card))
        {
            return;
        }

        var voiceKey = VoiceKeyForChoose(choose, card.Name);
        var displayName = !string.IsNullOrEmpty(voiceKey) && voiceKey != card.Name
            ? $"{card.Name}（当【{voiceKey}】）"
            : card.Name;
        SpawnTableCardEffect(
            card,
            HandCardStartPosition(_view, cardId),
            $"{ShortPlayerName(_view, _humanPlayerId)} · {displayName}");
        PlayVoiceForCard(voiceKey, isHuman: true);
    }

    private Vector2 HandCardStartPosition(GameView view, int cardId)
    {
        const float cardWidth = 148f;
        var count = view.Hand.Count;
        var pitch = count <= 1
            ? 0f
            : Math.Min(cardWidth + 10f, (952f - cardWidth) / (count - 1));
        pitch = Math.Max(36f, pitch);
        var totalWidth = (count - 1) * pitch + cardWidth;
        var startX = (952f - totalWidth) / 2f;
        var index = view.Hand.FindIndex(candidate => candidate.CardId == cardId);
        if (index < 0)
        {
            index = count / 2;
        }

        return new Vector2(
            _handFlow.Position.X + startX + index * pitch,
            _handFlow.Position.Y + 48f - 20f);
    }

    private void SpawnTableCardEffect(
        CardView card,
        Vector2 startPosition,
        string caption,
        IReadOnlyList<int>? targetIds = null)
    {
        if (_tableCardLayer is null || !IsInstanceValid(_tableCardLayer))
        {
            return;
        }

        const float cardWidth = 148f;
        const float cardHeight = 204f;
        const float captionHeight = 20f;
        var holder = new Control
        {
            Position = startPosition,
            Size = new Vector2(cardWidth, cardHeight + captionHeight),
            PivotOffset = new Vector2(cardWidth / 2f, captionHeight + cardHeight / 2f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Scale = new Vector2(0.68f, 0.68f),
        };
        var captionLabel = new Label
        {
            Text = caption,
            Position = Vector2.Zero,
            Size = new Vector2(cardWidth, captionHeight),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        captionLabel.AddThemeFontSizeOverride("font_size", 13);
        captionLabel.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.66f));
        captionLabel.AddThemeConstantOverride("outline_size", 5);
        captionLabel.AddThemeColorOverride("font_outline_color", new Color(0.015f, 0.02f, 0.02f, 0.96f));
        holder.AddChild(captionLabel);
        var face = BuildCardFace(card);
        face.Position = new Vector2(0f, captionHeight);
        holder.AddChild(face);

        holder.Rotation = _tableCards.Count % 2 == 0 ? -0.12f : 0.12f;
        _tableCardLayer.AddChild(holder);
        _tableCards.Add(holder);
        if (card.CardId >= 0)
        {
            _tableCardHolders[card.CardId] = holder;
        }
        if (_tableGuideLayer is not null &&
            IsInstanceValid(_tableGuideLayer) &&
            targetIds is { Count: > 0 })
        {
            // Only targeted plays own the guide line. Responses such as 闪/无懈可击
            // must not clear the original card's target pointer or draw one themselves.
            _tableGuideLayer.ClearGuides();
            _tableGuideLayer.AddGuides(holder, targetIds);
        }

        LayoutTableCards(holder);
        var inTween = CreateTween().SetParallel(true);
        inTween.TweenProperty(holder, "scale", Vector2.One, 0.34)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        inTween.TweenProperty(holder, "modulate:a", 1f, 0.12);
    }

    private void LayoutTableCards(Control? entering = null, float existingDuration = 0.28f, float enteringDuration = 0.42f)
    {
        // 出牌展示舞台：左右对手列内缘 192 / 1044，顶排底边 ≤ 220，底部读条 524。
        // stageLeft=230、stageWidth=776 → X 230..1006；stageTop=268 → 卡牌/标题底边 268+224=492 < 524。
        const float cardWidth = 148f;
        const float captionHeight = 20f;
        const float stageLeft = 230f;
        const float stageWidth = 776f;
        const float stagePadding = 12f;
        const float maxGap = 12f;
        const float stageTop = 268f;
        var count = _tableCards.Count;
        var available = stageWidth - stagePadding * 2f;
        var pitch = count <= 1
            ? 0f
            : Math.Min(cardWidth + maxGap, (available - cardWidth) / (count - 1));
        pitch = Math.Max(18f, pitch);
        var totalWidth = (count - 1) * pitch + cardWidth;
        var left = stageLeft + (stageWidth - totalWidth) / 2f;
        var captionWidth = count <= 1
            ? cardWidth
            : Math.Max(40f, Math.Min(cardWidth, pitch - 2f));
        for (var i = 0; i < count; i++)
        {
            var existing = _tableCards[i];
            if (!IsInstanceValid(existing))
            {
                continue;
            }

            var target = new Vector2(
                left + i * pitch,
                stageTop + (count >= 5 && i % 2 == 1 ? 5f : 0f));
            var targetRotation = ((i % 3) - 1) * 0.012f;
            if (existing.GetChildCount() > 0 && existing.GetChild(0) is Label existingCaption)
            {
                existingCaption.Position = Vector2.Zero;
                existingCaption.Size = new Vector2(captionWidth, captionHeight);
            }

            MoveTableCard(
                existing,
                target,
                targetRotation,
                ReferenceEquals(existing, entering) ? enteringDuration : existingDuration);
        }
    }

    private void MoveTableCard(Control holder, Vector2 target, float rotation, double duration)
    {
        if (_tableLayoutTweens.TryGetValue(holder, out var previous) && IsInstanceValid(previous))
        {
            previous.Kill();
        }

        var tween = CreateTween().SetParallel(true);
        tween.TweenProperty(holder, "position", target, duration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(holder, "rotation", rotation, duration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tableLayoutTweens[holder] = tween;
    }

    private void ClearTableCards()
    {
        _tableCards.Clear();
        _tableCardHolders.Clear();
        foreach (var tween in _tableLayoutTweens.Values)
        {
            if (IsInstanceValid(tween))
            {
                tween.Kill();
            }
        }

        _tableLayoutTweens.Clear();
        if (_tableGuideLayer is not null && IsInstanceValid(_tableGuideLayer))
        {
            _tableGuideLayer.ClearGuides();
        }

        if (_tableCardLayer is not null && IsInstanceValid(_tableCardLayer))
        {
            ClearChildren(_tableCardLayer);
        }
    }

    private void ProcessNewLogPlays(GameView view)
    {
        if (_engine is null || _mode is not (UiMode.Local or UiMode.HostGame))
        {
            _lastLogCount = 0;
            return;
        }

        var log = _engine.State.Log;
        if (_lastLogCount > log.Count)
        {
            _lastLogCount = 0;
        }

        for (var i = _lastLogCount; i < log.Count; i++)
        {
            var judgeResultLine = FindFollowingJudgmentLine(log, i + 1, log.Count);
            TryShowLoggedPlay(view, log[i], judgeResultLine);
            TryShowCollectCardEffect(view, log[i]);
            TryHandleTreasureLog(log[i]);
            TryHandleEquipmentActivationLog(log[i]);
            TryPlaySkillVoiceFromLog(log[i]);
        }

        _lastLogCount = log.Count;
    }

    private void SkipLogsBeforeCurrentTurn(GameView view)
    {
        if (_engine is null || _mode is not (UiMode.Local or UiMode.HostGame))
        {
            return;
        }

        var log = _engine.State.Log;
        var prefix = $"Turn {view.TurnNumber} starts:";
        for (var i = log.Count - 1; i >= 0; i--)
        {
            if (log[i].StartsWith(prefix, StringComparison.Ordinal))
            {
                var targetIndex = i + 1;
                if (_lastLogCount < targetIndex)
                {
                    // 若上一回合在极短时间内结束（例如【闪电】劈死或【乐不思蜀】跳过出牌），
                    // 仍把漏掉的判定牌展示到桌面上，避免判定过程凭空消失。
                    for (var j = _lastLogCount; j < targetIndex; j++)
                    {
                        if (log[j].Contains("reveals judgment card", StringComparison.Ordinal))
                        {
                            var judgeResultLine = FindFollowingJudgmentLine(log, j + 1, targetIndex);
                            TryShowLoggedPlay(view, log[j], judgeResultLine);
                        }
                    }

                    _lastLogCount = targetIndex;
                }

                return;
            }
        }
    }

    private static string? FindFollowingJudgmentLine(IReadOnlyList<string> log, int startIndex, int endExclusive)
    {
        var limit = Math.Min(endExclusive, startIndex + 4);
        for (var k = startIndex; k < limit; k++)
        {
            var candidate = log[k];
            if (candidate.Contains("reveals judgment card", StringComparison.Ordinal) ||
                candidate.StartsWith("Turn ", StringComparison.Ordinal))
            {
                break;
            }

            if (candidate.Contains(" judges [", StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    private void TryShowLoggedPlay(GameView view, string text, string? nextLine = null)
    {
        var judgmentReveal = Regex.Match(
            text,
            @"^Player (\d+) reveals judgment card \[([^\]]+)\] (Spade|Heart|Club|Diamond) (\d+)\.$");
        if (judgmentReveal.Success)
        {
            var judgePlayerId = int.Parse(judgmentReveal.Groups[1].Value);
            var judgmentName = judgmentReveal.Groups[2].Value;
            var judgmentDefinition = CardCatalog.All.FirstOrDefault(definition => definition.Name == judgmentName);
            if (judgmentDefinition is null ||
                !Enum.TryParse<Suit>(judgmentReveal.Groups[3].Value, out var judgmentSuit) ||
                !int.TryParse(judgmentReveal.Groups[4].Value, out var judgmentRank))
            {
                return;
            }

            var matchingPendingId = view.PendingJudgmentCard is { } pending &&
                                    view.PendingJudgmentPlayerId == judgePlayerId &&
                                    pending.DefinitionId == judgmentDefinition.Id &&
                                    pending.Suit == (int)judgmentSuit &&
                                    pending.Rank == judgmentRank
                ? pending.CardId
                : -1;
            var judgmentCard = new CardView
            {
                CardId = matchingPendingId,
                DefinitionId = judgmentDefinition.Id,
                Name = judgmentDefinition.Name,
                Suit = (int)judgmentSuit,
                Rank = judgmentRank,
            };
            var judgmentStart = new Vector2(480f, 330f);
            if (_seatPanels.TryGetValue(judgePlayerId, out var judgeSeat) && IsInstanceValid(judgeSeat))
            {
                judgmentStart = judgeSeat.Position + judgeSeat.Size / 2f - new Vector2(74f, 116f);
            }

            var judgeCaption = BuildJudgmentCaption(
                view,
                judgePlayerId,
                judgmentSuit,
                judgmentRank,
                nextLine);
            SpawnTableCardEffect(
                judgmentCard,
                judgmentStart,
                judgeCaption);
            return;
        }

        var reveal = Regex.Match(text, @"^Player (\d+) reveals card (\d+) \(([^)]+)\)\.$");
        if (reveal.Success)
        {
            var revealPlayerId = int.Parse(reveal.Groups[1].Value);
            var revealCardId = int.Parse(reveal.Groups[2].Value);
            var revealedCard = FindRevealedCardView(view, revealCardId);
            if (revealedCard is null)
            {
                return;
            }

            var revealStart = new Vector2(480f, 330f);
            if (_seatPanels.TryGetValue(revealPlayerId, out var revealSeat) && IsInstanceValid(revealSeat))
            {
                revealStart = revealSeat.Position + revealSeat.Size / 2f - new Vector2(74f, 116f);
            }

            SpawnTableCardEffect(
                revealedCard,
                revealStart,
                $"{ShortPlayerName(view, revealPlayerId)} · 展示【{revealedCard.Name}】");
            return;
        }

        int playerId;
        string cardName;
        var isCardUse = false;
        var isPlace = false;
        var used = Regex.Match(text, @"^Player (\d+) (uses|equips|recasts|plays|places) \[([^\]]+)\]");
        if (used.Success)
        {
            playerId = int.Parse(used.Groups[1].Value);
            cardName = used.Groups[3].Value;
            isCardUse = true;
            isPlace = used.Groups[2].Value == "places";
        }
        else
        {
            var responded = Regex.Match(text, @"^Player (\d+) responds with \[([^\]]+)\]");
            if (responded.Success)
            {
                playerId = int.Parse(responded.Groups[1].Value);
                cardName = responded.Groups[2].Value;
            }
            else
            {
                var answered = Regex.Match(text, @"^Player (\d+) answers \[[^\]]+\] with \[([^\]]+)\]");
                if (answered.Success)
                {
                    playerId = int.Parse(answered.Groups[1].Value);
                    cardName = answered.Groups[2].Value;
                }
                else
                {
                    var answeredBasic = Regex.Match(
                        text,
                        @"^Player (\d+) answers \[[^\]]+\] with (?:a |\d+ )(杀|闪)");
                    if (!answeredBasic.Success)
                    {
                        return;
                    }

                    playerId = int.Parse(answeredBasic.Groups[1].Value);
                    cardName = answeredBasic.Groups[2].Value;
                }
            }
        }

        if (playerId == _humanPlayerId || !CardCatalog.All.Any(definition => definition.Name == cardName))
        {
            return;
        }

        var card = FindLoggedCardView(view, cardName);
        if (card is null)
        {
            return;
        }

        var caption = $"{ShortPlayerName(view, playerId)} · {cardName}";
        var targetIds = isCardUse ? ParseLogTargetIds(text) : [];
        if (isPlace)
        {
            targetIds.RemoveAll(targetId => targetId == playerId);
        }

        if (targetIds.Count > 0)
        {
            caption += " → " + string.Join(
                "、",
                targetIds.Select(targetId => ShortPlayerName(view, targetId)));
        }

        var start = new Vector2(480f, 330f);
        if (_seatPanels.TryGetValue(playerId, out var seat) && IsInstanceValid(seat))
        {
            start = seat.Position + seat.Size / 2f - new Vector2(74f, 116f);
        }

        SpawnTableCardEffect(card, start, caption, targetIds);
        PlayVoiceForCard(VoiceKeyForCardName(cardName), isHuman: false);
        PlayEquipSfxForCardName(cardName);
        var loggedDefinition = CardCatalog.All.FirstOrDefault(candidate => candidate.Name == cardName);
        if (loggedDefinition is { Category: CardCategory.Equipment } equipmentDefinition)
        {
            if (equipmentDefinition.Id == "muniu")
            {
                PlayTreasureInstallEffect(playerId);
            }
            else
            {
                PlayEquipmentInstallEffect(playerId, equipmentDefinition.Id);
            }
        }
        if (isCardUse)
        {
            TryPlayEquippedWeaponUseEffects(view, playerId, cardName, null, targetIds);
        }
    }

    /// <summary>
    /// 收牌技能动画：识别「获得/收取」类技能的日志，把牌从牌桌/来源角色飞向技能获得者的手牌区。
    /// 已知牌面显示真实卡面，未知手牌显示牌背；一次性获得多张（行殇/固政/心战/涉猎）时逐张错峰飞入。
    /// </summary>
    private void TryShowCollectCardEffect(GameView view, string text)
    {
        if (_tableCardLayer is null || !IsInstanceValid(_tableCardLayer) || string.IsNullOrEmpty(text))
        {
            return;
        }

        var collectorId = -1;
        var sourcePlayerId = -1;
        var skillName = string.Empty;
        var count = 1;
        var fromTable = false;
        int? cardId = null;
        string? cardNameOverride = null;
        Match match;

        // 眩惑：(player) takes card C from player Y via [眩惑] and gives it to player Z.
        match = Regex.Match(
            text,
            @"^Player (\d+) takes card (\d+) from player (\d+) via \[([^\]]+)\] and gives it to player (\d+)\.$");
        if (match.Success)
        {
            collectorId = int.Parse(match.Groups[5].Value);
            cardId = int.Parse(match.Groups[2].Value);
            sourcePlayerId = int.Parse(match.Groups[3].Value);
            skillName = match.Groups[4].Value;
        }
        else if ((match = Regex.Match(
                     text,
                     @"^Player (\d+) obtains card (\d+) from player (\d+) via \[([^\]]+)\]\.$")).Success)
        {
            collectorId = int.Parse(match.Groups[1].Value);
            cardId = int.Parse(match.Groups[2].Value);
            sourcePlayerId = int.Parse(match.Groups[3].Value);
            skillName = match.Groups[4].Value;
        }
        else if ((match = Regex.Match(
                     text,
                     @"^Player (\d+) uses \[([^\]]+)\] to take a hand card from player (\d+)\.$")).Success)
        {
            collectorId = int.Parse(match.Groups[1].Value);
            skillName = match.Groups[2].Value;
            sourcePlayerId = int.Parse(match.Groups[3].Value);
        }
        else if ((match = Regex.Match(
                     text,
                     @"^Player (\d+) obtains the \[([^\]]+)\] after resolution via 祸首/巨象\.$")).Success)
        {
            collectorId = int.Parse(match.Groups[1].Value);
            cardNameOverride = match.Groups[2].Value;
            skillName = "祸首/巨象";
            fromTable = true;
        }
        else if ((match = Regex.Match(text, @"^Player (\d+) obtains card (\d+) from them\.$")).Success)
        {
            collectorId = int.Parse(match.Groups[1].Value);
            cardId = int.Parse(match.Groups[2].Value);
            skillName = "制霸";
            fromTable = true;
        }
        else if ((match = Regex.Match(
                     text,
                     @"^Player (\d+) uses \[([^\]]+)\][^\n]*?(?:to obtain|obtains) (?:judgment |black judgment |club |heart )?card (\d+)(?: from player (\d+))?\.?$")).Success)
        {
            collectorId = int.Parse(match.Groups[1].Value);
            skillName = match.Groups[2].Value;
            cardId = int.Parse(match.Groups[3].Value);
            sourcePlayerId = match.Groups[4].Success ? int.Parse(match.Groups[4].Value) : -1;
            fromTable = sourcePlayerId < 0;
        }
        else if ((match = Regex.Match(
                     text,
                     @"^Player (\d+) uses \[([^\]]+)\]: returns card \d+ to player (\d+) and obtains (\d+) other card\(s\)\.$")).Success)
        {
            collectorId = int.Parse(match.Groups[1].Value);
            skillName = match.Groups[2].Value;
            sourcePlayerId = int.Parse(match.Groups[3].Value);
            count = int.Parse(match.Groups[4].Value);
        }
        else if ((match = Regex.Match(
                     text,
                     @"^Player (\d+) uses \[([^\]]+)\][^\n]*?obtains (\d+) (?:[a-z]+ )?card\(s\)(?: from player (\d+))?[^\n]*$")).Success)
        {
            collectorId = int.Parse(match.Groups[1].Value);
            skillName = match.Groups[2].Value;
            count = int.Parse(match.Groups[3].Value);
            sourcePlayerId = match.Groups[4].Success ? int.Parse(match.Groups[4].Value) : -1;
            fromTable = sourcePlayerId < 0;
        }
        else
        {
            return;
        }

        if (count <= 0 ||
            collectorId < 0 ||
            !view.Players.Any(player => player.Id == collectorId))
        {
            return;
        }

        CardView? card = null;
        Vector2? tableSourceCenter = null;
        if (cardId is { } collectedCardId)
        {
            if (TryTakeTableCardSource(collectedCardId, out var tableCenter))
            {
                tableSourceCenter = tableCenter;
                fromTable = true;
            }

            card = FindCollectCardView(view, collectedCardId, collectorId, fromTable);
        }
        else if (!string.IsNullOrEmpty(cardNameOverride))
        {
            var definition = CardCatalog.All.FirstOrDefault(candidate => candidate.Name == cardNameOverride);
            if (definition is not null)
            {
                card = new CardView
                {
                    CardId = -1,
                    DefinitionId = definition.Id,
                    Name = definition.Name,
                    Suit = -1,
                    Rank = 0,
                };
            }
        }

        var baseCaption = $"{ShortPlayerName(view, collectorId)} · {skillName} 收牌";
        if (count > 1)
        {
            baseCaption += $" ×{count}";
        }

        var visualCount = card is not null ? 1 : Math.Min(count, 5);
        var sourceCenter = tableSourceCenter ??
                           (sourcePlayerId >= 0
                               ? GetHandAreaCenter(view, sourcePlayerId)
                               : new Vector2(618f, 360f));
        var destinationCenter = GetHandAreaCenter(view, collectorId);
        for (var i = 0; i < visualCount; i++)
        {
            var centered = i - (visualCount - 1) / 2f;
            SpawnCollectCardEffect(
                baseCaption,
                card,
                sourceCenter + new Vector2(centered * 14f, -i * 5f),
                destinationCenter + new Vector2(centered * 8f, 0f),
                i);
        }
    }

    private CardView? FindCollectCardView(GameView view, int cardId, int collectorId, bool fromTable)
    {
        if (view.KnownCards.TryGetValue(cardId, out var known))
        {
            return known;
        }

        var handCard = view.Hand.FirstOrDefault(card => card.CardId == cardId);
        if (handCard is not null)
        {
            return handCard;
        }

        if ((fromTable || collectorId == _humanPlayerId) && _engine is not null)
        {
            var stateCard = _engine.State.Card(cardId);
            var definition = CardCatalog.Get(stateCard.DefinitionId);
            return new CardView
            {
                CardId = cardId,
                DefinitionId = stateCard.DefinitionId,
                Name = definition.Name,
                Suit = (int)stateCard.Suit,
                Rank = stateCard.Rank,
            };
        }

        return null;
    }

    private Vector2 GetHandAreaCenter(GameView view, int playerId)
    {
        if (playerId == _humanPlayerId && _handFlow is not null && IsInstanceValid(_handFlow))
        {
            return _handFlow.Position + new Vector2(_handFlow.Size.X * 0.5f, 150f);
        }

        if (_seatPanels.TryGetValue(playerId, out var panel) && IsInstanceValid(panel))
        {
            return panel.Position + panel.Size * 0.5f;
        }

        return new Vector2(618f, 360f);
    }

    private bool TryTakeTableCardSource(int cardId, out Vector2 center)
    {
        center = Vector2.Zero;
        if (!_tableCardHolders.TryGetValue(cardId, out var holder))
        {
            return false;
        }

        _tableCardHolders.Remove(cardId);
        if (holder is null || !IsInstanceValid(holder))
        {
            return false;
        }

        center = holder.Position + new Vector2(74f, 20f + 102f);
        _tableCards.Remove(holder);
        if (_tableLayoutTweens.TryGetValue(holder, out var tween))
        {
            if (IsInstanceValid(tween))
            {
                tween.Kill();
            }

            _tableLayoutTweens.Remove(holder);
        }

        if (_tableGuideLayer is not null && IsInstanceValid(_tableGuideLayer))
        {
            _tableGuideLayer.ClearGuides();
        }

        holder.QueueFree();
        LayoutTableCards();
        return true;
    }

    private void SpawnCollectCardEffect(
        string caption,
        CardView? card,
        Vector2 sourceCenter,
        Vector2 destinationCenter,
        int index)
    {
        if (_tableCardLayer is null || !IsInstanceValid(_tableCardLayer))
        {
            return;
        }

        const float cardWidth = 148f;
        const float cardHeight = 204f;
        const float captionHeight = 20f;
        var holder = new Control
        {
            Position = sourceCenter - new Vector2(cardWidth / 2f, captionHeight + cardHeight / 2f),
            Size = new Vector2(cardWidth, cardHeight + captionHeight),
            PivotOffset = new Vector2(cardWidth / 2f, captionHeight + cardHeight / 2f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Scale = new Vector2(0.86f, 0.86f),
            Rotation = index % 2 == 0 ? -0.10f : 0.10f,
        };
        var captionLabel = new Label
        {
            Text = caption,
            Position = Vector2.Zero,
            Size = new Vector2(cardWidth, captionHeight),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        captionLabel.AddThemeFontSizeOverride("font_size", 13);
        captionLabel.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.66f));
        captionLabel.AddThemeConstantOverride("outline_size", 5);
        captionLabel.AddThemeColorOverride("font_outline_color", new Color(0.015f, 0.02f, 0.02f, 0.96f));
        holder.AddChild(captionLabel);

        var face = BuildCollectCardVisual(card);
        face.Position = new Vector2(0f, captionHeight);
        holder.AddChild(face);
        _tableCardLayer.AddChild(holder);

        var destination = destinationCenter - new Vector2(cardWidth / 2f, captionHeight + cardHeight / 2f);
        var midpoint = holder.Position + (destination - holder.Position) * 0.42f +
                       new Vector2(0f, -46f - index * 4f);
        var delay = index * 0.075;
        var move = holder.CreateTween();
        if (delay > 0)
        {
            move.TweenInterval(delay);
        }

        move.TweenProperty(holder, "position", midpoint, 0.20)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        move.TweenProperty(holder, "position", destination, 0.34)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut);
        move.Finished += () =>
        {
            if (IsInstanceValid(holder))
            {
                holder.QueueFree();
            }
        };

        var fx = holder.CreateTween().SetParallel(true);
        fx.TweenProperty(holder, "modulate:a", 1f, 0.08)
            .SetDelay(delay);
        fx.TweenProperty(holder, "scale", Vector2.One, 0.16)
            .SetDelay(delay)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        fx.TweenProperty(holder, "scale", new Vector2(0.42f, 0.42f), 0.32)
            .SetDelay(delay + 0.22)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        fx.TweenProperty(holder, "modulate:a", 0f, 0.16)
            .SetDelay(delay + 0.38);
    }

    private Control BuildCollectCardVisual(CardView? card)
    {
        if (card is not null)
        {
            return BuildCardFace(card);
        }

        var back = new PanelContainer
        {
            CustomMinimumSize = new Vector2(148, 204),
            Size = new Vector2(148, 204),
            PivotOffset = new Vector2(74, 102),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var backStyle = MakePanelStyle(
            new Color(0.025f, 0.035f, 0.04f, 0.98f),
            new Color(0.72f, 0.57f, 0.3f, 0.98f));
        backStyle.BorderWidthLeft = 3;
        backStyle.BorderWidthTop = 3;
        backStyle.BorderWidthRight = 3;
        backStyle.BorderWidthBottom = 3;
        backStyle.CornerRadiusTopLeft = 7;
        backStyle.CornerRadiusTopRight = 7;
        backStyle.CornerRadiusBottomLeft = 7;
        backStyle.CornerRadiusBottomRight = 7;
        backStyle.ContentMarginLeft = 4;
        backStyle.ContentMarginTop = 4;
        backStyle.ContentMarginRight = 4;
        backStyle.ContentMarginBottom = 4;
        back.AddThemeStyleboxOverride("panel", backStyle);
        if (_uiCardBack is not null)
        {
            back.AddChild(new TextureRect
            {
                Texture = _uiCardBack,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }

        return back;
    }

    private CardView? FindRevealedCardView(GameView view, int cardId)
    {
        if (view.KnownCards.TryGetValue(cardId, out var known))
        {
            return known;
        }

        if (_engine is null)
        {
            return null;
        }

        var card = _engine.State.Card(cardId);
        return new CardView
        {
            CardId = cardId,
            DefinitionId = card.DefinitionId,
            Name = CardCatalog.Get(card.DefinitionId).Name,
            Suit = (int)card.Suit,
            Rank = card.Rank,
        };
    }

    private string BuildJudgmentCaption(
        GameView view,
        int judgePlayerId,
        Suit revealedSuit,
        int revealedRank,
        string? nextLine)
    {
        var playerLabel = ShortPlayerName(view, judgePlayerId);
        if (!string.IsNullOrEmpty(nextLine))
        {
            var judgeMatch = Regex.Match(
                nextLine,
                @"^Player (\d+) judges \[([^\]]+)\]: \[([^\]]+)\] (Spade|Heart|Club|Diamond) (\d+)\.$");
            if (judgeMatch.Success && int.Parse(judgeMatch.Groups[1].Value) == judgePlayerId)
            {
                var trickName = judgeMatch.Groups[2].Value;
                var effectiveSuit = Enum.TryParse<Suit>(judgeMatch.Groups[4].Value, out var parsedSuit)
                    ? parsedSuit
                    : revealedSuit;
                var effectiveRank = int.TryParse(judgeMatch.Groups[5].Value, out var parsedRank)
                    ? parsedRank
                    : revealedRank;

                return trickName switch
                {
                    "闪电" => effectiveSuit == Suit.Spade && effectiveRank is >= 2 and <= 9
                        ? $"{playerLabel} · 闪电判定 ⚡劈中"
                        : $"{playerLabel} · 闪电判定 · 未中",
                    "乐不思蜀" => effectiveSuit != Suit.Heart
                        ? $"{playerLabel} · 乐不思蜀 · 生效"
                        : $"{playerLabel} · 乐不思蜀 · 失效",
                    "兵粮寸断" => effectiveSuit != Suit.Club
                        ? $"{playerLabel} · 兵粮寸断 · 生效"
                        : $"{playerLabel} · 兵粮寸断 · 失效",
                    _ => $"{playerLabel} · {trickName}判定",
                };
            }
        }

        if (view.PendingJudgmentPlayerId == judgePlayerId &&
            !string.IsNullOrEmpty(view.PendingJudgmentReason))
        {
            return $"{playerLabel} · {view.PendingJudgmentReason}判定牌";
        }

        return $"{playerLabel} · 判定牌";
    }

    private static List<int> ParseLogTargetIds(string text)
    {
        var ids = new List<int>();
        foreach (Match match in Regex.Matches(text, @"\bplayer (\d+)\b"))
        {
            if (int.TryParse(match.Groups[1].Value, out var id))
            {
                ids.Add(id);
            }
        }

        var chainedTargets = Regex.Match(text, @"\bon (\d+(?:,\s*\d+)*)\.?$");
        if (chainedTargets.Success)
        {
            foreach (var part in chainedTargets.Groups[1].Value.Split(','))
            {
                if (int.TryParse(part.Trim(), out var id))
                {
                    ids.Add(id);
                }
            }
        }

        return ids.Distinct().ToList();
    }

    private static CardView? FindLoggedCardView(GameView view, string name)
    {
        CardView? known = null;
        foreach (var card in view.KnownCards.Values)
        {
            if (card.Name == name &&
                !view.Hand.Any(handCard => handCard.CardId == card.CardId))
            {
                known = card;
            }
        }

        if (known is not null)
        {
            return known;
        }

        foreach (var card in view.KnownCards.Values)
        {
            if (card.Name == name)
            {
                known = card;
            }
        }

        if (known is not null)
        {
            return known;
        }

        var definition = CardCatalog.All.FirstOrDefault(candidate => candidate.Name == name);
        return definition is null
            ? null
            : new CardView
            {
                CardId = -1,
                DefinitionId = definition.Id,
                Name = definition.Name,
                Suit = -1,
                Rank = 0,
            };
    }
    private string CardLabel(GameView view, int cardId)
    {
        return view.KnownCards.TryGetValue(cardId, out var card)
            ? $"{SuitSymbol((Suit)card.Suit)}{RankName(card.Rank)} {card.Name}"
            : $"牌 #{cardId}";
    }

    private void ResetPlaySelection()
    {
        _selectedHandCardIds.Clear();
        _selectedTargetIds.Clear();
        _selectedModeKey = null;
        _playNotice = null;
    }

    private void ShowPromptPanel()
    {
        _playBar.Visible = false;
        _promptPanel.Visible = true;
        _promptScroll.CustomMinimumSize = new Vector2(0, 100);
    }

    private void ShowPlayBar(string text)
    {
        _promptPanel.Visible = false;
        _playBar.Visible = true;
        _playBarLabel.Text = text;
        ClearChildren(_playBarActions);
    }

    private Button AddPlayBarAction(string text, Action action, bool selected = false, bool disabled = false)
    {
        var button = new Button
        {
            Text = text,
            Disabled = disabled,
        };
        StyleSkillButton(button);
        if (selected)
        {
            StyleChoiceButton(button, true);
        }

        button.Pressed += action;
        _playBarActions.AddChild(button);
        return button;
    }

    private static bool OptionCardsEqual(PlayOption option, HashSet<int> selected)
    {
        if (option.CardId is not { } primary)
        {
            return false;
        }

        var cards = new HashSet<int>(option.ExtraCardIds) { primary };
        return cards.SetEquals(selected);
    }

    private List<PlayOption> GetSelectedCardOptions(PlayPhaseRequest play)
    {
        if (_selectedHandCardIds.Count == 0)
        {
            return [];
        }

        var selected = new HashSet<int>(_selectedHandCardIds);
        return play.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard && OptionCardsEqual(option, selected))
            .ToList();
    }

    private static string PlayModeKey(PlayOption option) =>
        $"{option.Variant ?? string.Empty}|{option.CardName ?? string.Empty}|{string.Join(",", option.ExtraCardIds.OrderBy(id => id))}";

    private static string PlayModeLabel(PlayOption option)
    {
        if (option.Variant == "zhangba")
        {
            return "丈八蛇矛 · 两张当【杀】";
        }

        if (option.Variant == "luanji")
        {
            return "乱击 · 两张当【万箭齐发】";
        }

        var name = option.CardName ?? "牌";
        return option.Variant switch
        {
            null => $"使用【{name}】",
            "fire" => "朱雀羽扇 · 火杀",
            "wusheng" => "武圣 · 当【杀】",
            "longdan" => $"龙胆 · 当【{name}】",
            "wushen" => $"武神 · 当【{name}】",
            "qixi" => "奇袭 · 当【过河拆桥】",
            "guose" => "国色 · 当【乐不思蜀】",
            "lianhuan" => "连环 · 当【铁索连环】",
            "huoji" => "火计 · 当【火攻】",
            "shuangxiong" => "双雄 · 当【决斗】",
            "duanliang" => "断粮 · 当【兵粮寸断】",
            "jiuchi" => "酒池 · 当【酒】",
            _ => $"使用【{name}】",
        };
    }

    private void RenderSkillButtons(PlayPhaseRequest play)
    {
        if (_skillBar is null)
        {
            return;
        }

        ClearChildren(_skillBar);
        foreach (var option in play.Options.Where(option => option.Kind == PlayOptionKind.UseSkill))
        {
            var capturedSkill = option;
            var skillButton = new Button
            {
                Text = capturedSkill.SkillId ?? "技能",
                TooltipText = capturedSkill.Label,
            };
            StyleSkillButton(skillButton);
            skillButton.PivotOffset = new Vector2(38, 15);
            skillButton.MouseEntered += () => AnimateScale(skillButton, 1.05f, 0.1);
            skillButton.MouseExited += () => AnimateScale(skillButton, 1f, 0.1);
            skillButton.Pressed += () =>
            {
                PlaySkillVoice(capturedSkill.SkillId, isHuman: true);
                ResolveDecision(PlayerDecision.Option(capturedSkill.Id));
            };
            _skillBar.AddChild(skillButton);
        }
    }

    private void ExecutePlayOption(GameView view, PlayOption option)
    {
        PlaySkillVoiceForPlayOption(option);
        ResetPlaySelection();
        AnimateCardPlay(view, option);
        ResolveDecision(PlayerDecision.Option(option.Id));
    }

    private void ClearPlaySelectionThenRender()
    {
        ResetPlaySelection();
        Render();
    }

    private void OnHandCardClicked(GameView view, int cardId)
    {
        if (_pendingRequest is ChooseCardsRequest choose)
        {
            ToggleChooseCard(choose, cardId);
            return;
        }

        if (_pendingRequest is not PlayPhaseRequest play || play.PlayerId != _humanPlayerId)
        {
            return;
        }

        _playNotice = null;
        if (_selectedHandCardIds.Contains(cardId))
        {
            _selectedHandCardIds.Remove(cardId);
            _selectedTargetIds.Clear();
            if (_selectedHandCardIds.Count == 0)
            {
                _selectedModeKey = null;
            }

            Render();
            return;
        }

        var append = false;
        if (_selectedHandCardIds.Count == 1)
        {
            var first = _selectedHandCardIds[0];
            append = play.Options.Any(option =>
                option.Kind == PlayOptionKind.UseCard &&
                option.ExtraCardIds.Count > 0 &&
                ((option.CardId == first && option.ExtraCardIds.Contains(cardId)) ||
                 (option.CardId == cardId && option.ExtraCardIds.Contains(first))));
        }

        if (append)
        {
            _selectedHandCardIds.Add(cardId);
        }
        else
        {
            _selectedHandCardIds.Clear();
            _selectedHandCardIds.Add(cardId);
        }

        _selectedTargetIds.Clear();
        _selectedModeKey = null;
        var candidates = GetSelectedCardOptions(play);
        if (candidates.Count == 1 && candidates[0].TargetIds.Count == 0)
        {
            ExecutePlayOption(view, candidates[0]);
            return;
        }

        if (candidates.Count == 0)
        {
            var canCombine = play.Options.Any(option =>
                option.Kind == PlayOptionKind.UseCard &&
                option.ExtraCardIds.Count > 0 &&
                (option.CardId == cardId || option.ExtraCardIds.Contains(cardId)));
            if (canCombine)
            {
                _playNotice = "再点击一张手牌，与它组成牌型。";
            }
            else
            {
                _selectedHandCardIds.Clear();
                _playNotice = "这张牌现在不能使用。";
            }
        }

        Render();
    }

    private void ToggleChooseCard(ChooseCardsRequest choose, int cardId)
    {
        if (!choose.CandidateCardIds.Contains(cardId))
        {
            return;
        }

        if (_selectedCards.Contains(cardId))
        {
            _selectedCards.Remove(cardId);
        }
        else if (_selectedCards.Count < choose.MaxCount)
        {
            _selectedCards.Add(cardId);
        }

        if (choose.MinCount == 1 &&
            choose.MaxCount == 1 &&
            _selectedCards.Contains(cardId))
        {
            AnimateResponseCard(choose, cardId);
            ResolveDecision(PlayerDecision.Cards(cardId));
            return;
        }

        Render();
    }

    private PlayOption? FindMatchingTargetOption(List<PlayOption> targetOptions)
    {
        if (_selectedTargetIds.Count == 0)
        {
            return null;
        }

        var selected = new HashSet<int>(_selectedTargetIds);
        return targetOptions.FirstOrDefault(option =>
            option.TargetIds.Count == _selectedTargetIds.Count &&
            selected.SetEquals(option.TargetIds));
    }

    private void OnTargetSeatClicked(GameView view, int targetId)
    {
        if (_pendingRequest is not PlayPhaseRequest play || _selectedModeKey is null)
        {
            return;
        }

        var targetOptions = GetSelectedCardOptions(play)
            .Where(option => PlayModeKey(option) == _selectedModeKey && option.TargetIds.Count > 0)
            .ToList();
        if (targetOptions.Count == 0 || !targetOptions.Any(option => option.TargetIds.Contains(targetId)))
        {
            return;
        }

        _playNotice = null;
        if (targetOptions.Any(option => option.TargetIds.Count > 1))
        {
            if (_selectedTargetIds.Contains(targetId))
            {
                _selectedTargetIds.Remove(targetId);
            }
            else
            {
                _selectedTargetIds.Add(targetId);
            }

            Render();
            return;
        }

        var chosen = targetOptions.FirstOrDefault(option =>
            option.TargetIds.Count == 1 && option.TargetIds[0] == targetId);
        if (chosen is not null)
        {
            ExecutePlayOption(view, chosen);
        }
    }

    private void RenderTargetOverlays(GameView view, List<PlayOption> targetOptions)
    {
        if (_selectedHandCardIds.Count == 0 || targetOptions.Count == 0)
        {
            return;
        }

        var validIds = targetOptions.SelectMany(option => option.TargetIds).Distinct().ToHashSet();
        foreach (var player in view.Players)
        {
            if (!validIds.Contains(player.Id) || !_seatPanels.TryGetValue(player.Id, out var seat))
            {
                continue;
            }

            var chosen = _selectedTargetIds.Contains(player.Id);
            var seatSize = player.Id == _humanPlayerId
                ? SelfSeatSize
                : OpponentSeatSize;
            var overlay = new Button
            {
                Position = seat.Position,
                Size = seatSize,
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                ZIndex = 50,
            };
            var normal = MakePanelStyle(
                chosen ? new Color(0.32f, 0.24f, 0.06f, 0.28f) : new Color(0.05f, 0.2f, 0.13f, 0.16f),
                chosen ? new Color(1f, 0.83f, 0.42f, 1f) : new Color(0.55f, 0.95f, 0.62f, 0.95f));
            normal.BorderWidthLeft = 3;
            normal.BorderWidthTop = 3;
            normal.BorderWidthRight = 3;
            normal.BorderWidthBottom = 3;
            var hover = MakePanelStyle(
                new Color(0.15f, 0.24f, 0.13f, 0.35f),
                new Color(0.94f, 0.86f, 0.56f, 1f));
            hover.BorderWidthLeft = 4;
            hover.BorderWidthTop = 4;
            hover.BorderWidthRight = 4;
            hover.BorderWidthBottom = 4;
            overlay.AddThemeStyleboxOverride("normal", normal);
            overlay.AddThemeStyleboxOverride("hover", hover);
            overlay.AddThemeStyleboxOverride("pressed", hover);
            overlay.AddThemeStyleboxOverride("focus", normal);
            overlay.AddThemeColorOverride("font_color", new Color(0f, 0f, 0f, 0f));
            overlay.AddThemeColorOverride("font_hover_color", new Color(0f, 0f, 0f, 0f));
            overlay.AddThemeColorOverride("font_pressed_color", new Color(0f, 0f, 0f, 0f));
            var compact = player.Id != _humanPlayerId;
            const int badgeWidth = 62;
            var marker = new Label
            {
                Text = chosen ? "✓ 已选" : "可选目标",
                Position = compact
                    ? new Vector2(seatSize.X - badgeWidth - 5, 34)
                    : new Vector2(52, 10),
                Size = new Vector2(badgeWidth, compact ? 20 : 22),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            marker.AddThemeFontSizeOverride("font_size", 13);
            marker.AddThemeColorOverride(
                "font_color",
                chosen ? new Color(1f, 0.86f, 0.5f) : new Color(0.82f, 1f, 0.86f));
            marker.AddThemeConstantOverride("outline_size", 5);
            marker.AddThemeColorOverride("font_outline_color", new Color(0.015f, 0.03f, 0.025f, 0.95f));
            overlay.AddChild(marker);
            var capturedId = player.Id;
            overlay.Pressed += () => OnTargetSeatClicked(view, capturedId);
            _seatLayer.AddChild(overlay);
        }
    }

    private void RenderPlayPhase(GameView view, PlayPhaseRequest play)
    {
        RenderSkillButtons(play);
        var hasActiveSkills = play.Options.Any(option => option.Kind == PlayOptionKind.UseSkill);
        var handHint = hasActiveSkills
            ? $"出牌阶段 · 手牌 {view.Hand.Count} 张 · 点击高亮手牌出牌，或点击左侧技能按钮"
            : $"出牌阶段 · 手牌 {view.Hand.Count} 张 · 点击高亮手牌出牌";
        ShowPlayBar(handHint);
        if (play.PlayerId != _humanPlayerId)
        {
            _playBarLabel.Text = "等待其他玩家出牌……";
            return;
        }

        var handIds = new HashSet<int>(view.Hand.Select(card => card.CardId));
        _selectedHandCardIds.RemoveAll(id => !handIds.Contains(id));
        var playerIds = new HashSet<int>(view.Players.Select(player => player.Id));
        _selectedTargetIds.RemoveAll(id => !playerIds.Contains(id));
        if (_selectedHandCardIds.Count == 0)
        {
            _selectedModeKey = null;
            _selectedTargetIds.Clear();
            _playBarLabel.Text = _playNotice ?? handHint;
            var endOption = play.Options.FirstOrDefault(option => option.Kind == PlayOptionKind.EndPhase);
            if (endOption is not null)
            {
                AddPlayBarAction("结束出牌阶段", () => ResolveDecision(PlayerDecision.Option(endOption.Id)));
            }

            return;
        }

        var allCandidates = GetSelectedCardOptions(play);
        if (allCandidates.Count == 0)
        {
            _playBarLabel.Text = _playNotice ?? "当前选牌没有可用行动。";
            AddPlayBarAction("取消选牌", ClearPlaySelectionThenRender);
            return;
        }

        var modeKeys = allCandidates.Select(PlayModeKey).Distinct().OrderBy(key => key, StringComparer.Ordinal).ToList();
        if (_selectedModeKey is null || !modeKeys.Contains(_selectedModeKey))
        {
            _selectedModeKey = modeKeys[0];
        }

        var modeCandidates = allCandidates.Where(option => PlayModeKey(option) == _selectedModeKey).ToList();
        if (modeKeys.Count > 1)
        {
            var selectedModeHasDirectAction = modeCandidates.Any(option => option.TargetIds.Count == 0);
            foreach (var key in modeKeys)
            {
                if (key == _selectedModeKey && selectedModeHasDirectAction)
                {
                    continue;
                }

                var capturedKey = key;
                var modeOption = allCandidates.First(option => PlayModeKey(option) == key);
                AddPlayBarAction(PlayModeLabel(modeOption), () =>
                {
                    if (_selectedModeKey == capturedKey)
                    {
                        return;
                    }

                    _selectedModeKey = capturedKey;
                    _selectedTargetIds.Clear();
                    _playNotice = null;
                    Render();
                }, selected: key == _selectedModeKey);
            }
        }

        var selectedLabels = string.Join(" + ", _selectedHandCardIds.Select(id => CardLabel(view, id)));
        var noTargetOptions = modeCandidates.Where(option => option.TargetIds.Count == 0).ToList();
        foreach (var option in noTargetOptions)
        {
            var capturedOption = option;
            var label = string.IsNullOrWhiteSpace(capturedOption.Label)
                ? $"使用【{capturedOption.CardName}】"
                : capturedOption.Label;
            AddPlayBarAction(label, () => ExecutePlayOption(view, capturedOption));
        }

        var targetOptions = modeCandidates.Where(option => option.TargetIds.Count > 0).ToList();
        var validTargetIds = targetOptions.SelectMany(option => option.TargetIds).Distinct().ToHashSet();
        _selectedTargetIds.RemoveAll(id => !validTargetIds.Contains(id));
        if (targetOptions.Count > 0)
        {
            var needsConfirm = targetOptions.Any(option => option.TargetIds.Count > 1);
            var matching = FindMatchingTargetOption(targetOptions);
            var targetNames = string.Join("、", _selectedTargetIds.Select(id => PlayerName(view, id)));
            _playBarLabel.Text = _selectedTargetIds.Count == 0
                ? $"已选 {selectedLabels} · 点击高亮座位选择目标"
                : needsConfirm
                    ? matching is not null
                        ? $"已选 {selectedLabels} → {targetNames} · 点击【出牌】确认"
                        : $"已选 {selectedLabels} → {targetNames} · 继续点击高亮座位"
                    : $"已选 {selectedLabels} → {targetNames}";
            if (_selectedTargetIds.Count == 0 && noTargetOptions.Count > 0)
            {
                _playBarLabel.Text += "（也可点击上方按钮重铸）";
            }

            if (needsConfirm && matching is not null)
            {
                var targetOption = matching;
                AddPlayBarAction("出牌", () => ExecutePlayOption(view, targetOption));
            }

            if (_playNotice is not null)
            {
                _playBarLabel.Text = _playNotice;
            }

            RenderTargetOverlays(view, targetOptions);
        }
        else if (_playNotice is not null)
        {
            _playBarLabel.Text = _playNotice;
        }
        else if (noTargetOptions.Count > 0)
        {
            _playBarLabel.Text = $"已选 {selectedLabels} · 点击上方按钮使用";
        }

        AddPlayBarAction("取消选牌", ClearPlaySelectionThenRender);
    }

    /// <summary>
    /// 当候选牌全部不在当前玩家手牌中且属于公开可见牌（如【五谷丰登】亮牌、【涉猎】、【观星】、
    /// 【七星】选星牌等）时，弹出牌桌中央的专属选牌窗口，避免与底部手牌混在一起。
    /// </summary>
    private static bool ShouldShowCardChoiceModal(GameView view, ChooseCardsRequest choose)
    {
        if (choose.CandidateCardIds.Count == 0)
        {
            return false;
        }

        var handIds = new HashSet<int>(view.Hand.Select(card => card.CardId));
        var hasKnownCandidate = false;
        foreach (var candidateId in choose.CandidateCardIds)
        {
            if (handIds.Contains(candidateId))
            {
                return false;
            }

            if (view.KnownCards.ContainsKey(candidateId))
            {
                hasKnownCandidate = true;
            }
        }

        return hasKnownCandidate;
    }

    private void RenderCardChoiceModal(GameView view, ChooseCardsRequest choose)
    {
        ShowPromptPanel();
        _promptScroll.CustomMinimumSize = new Vector2(0, 224);
        var rangeHint = choose.MinCount == choose.MaxCount
            ? $"需选 {choose.MinCount} 张"
            : $"需选 {choose.MinCount}~{choose.MaxCount} 张";
        _promptLabel.Text = $"{choose.Prompt}（{rangeHint}，已选 {_selectedCards.Count}）";

        var flow = new HFlowContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = FlowContainer.AlignmentMode.Center,
        };
        flow.AddThemeConstantOverride("h_separation", 12);
        flow.AddThemeConstantOverride("v_separation", 10);
        _promptOptions.AddChild(flow);

        const float scale = 0.84f;
        const float slotWidth = 148f * scale + 8f;
        const float slotHeight = 204f * scale + 8f;
        foreach (var cardId in choose.CandidateCardIds)
        {
            if (!view.KnownCards.TryGetValue(cardId, out var card))
            {
                continue;
            }

            var capturedCardId = cardId;
            var isSelected = _selectedCards.Contains(cardId);
            var holder = new PanelContainer
            {
                CustomMinimumSize = new Vector2(slotWidth, slotHeight),
                MouseFilter = Control.MouseFilterEnum.Stop,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                TooltipText = $"{SuitSymbol((Suit)card.Suit)}{RankName(card.Rank)} {card.Name}",
            };
            var normalStyle = MakePanelStyle(
                isSelected ? new Color(0.28f, 0.2f, 0.05f, 0.96f) : new Color(0.03f, 0.045f, 0.06f, 0.92f),
                isSelected ? new Color(1f, 0.86f, 0.42f, 1f) : new Color(0.68f, 0.56f, 0.3f, 0.9f));
            normalStyle.BorderWidthLeft = isSelected ? 3 : 2;
            normalStyle.BorderWidthTop = isSelected ? 3 : 2;
            normalStyle.BorderWidthRight = isSelected ? 3 : 2;
            normalStyle.BorderWidthBottom = isSelected ? 3 : 2;
            normalStyle.CornerRadiusTopLeft = 8;
            normalStyle.CornerRadiusTopRight = 8;
            normalStyle.CornerRadiusBottomLeft = 8;
            normalStyle.CornerRadiusBottomRight = 8;
            normalStyle.ContentMarginLeft = 4;
            normalStyle.ContentMarginTop = 4;
            normalStyle.ContentMarginRight = 4;
            normalStyle.ContentMarginBottom = 4;
            holder.AddThemeStyleboxOverride("panel", normalStyle);

            var canvas = new Control
            {
                CustomMinimumSize = new Vector2(148f * scale, 204f * scale),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var face = BuildCardFace(card);
            face.Position = Vector2.Zero;
            face.PivotOffset = Vector2.Zero;
            face.Scale = new Vector2(scale, scale);
            canvas.AddChild(face);

            if (isSelected)
            {
                var badge = new Label
                {
                    Text = "✓ 已选",
                    Position = new Vector2(0, 204f * scale - 24f),
                    Size = new Vector2(148f * scale, 24f),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                badge.AddThemeFontSizeOverride("font_size", 14);
                badge.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.52f));
                badge.AddThemeConstantOverride("outline_size", 5);
                badge.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.02f, 0.02f, 0.95f));
                canvas.AddChild(badge);
            }

            holder.AddChild(canvas);
            holder.PivotOffset = new Vector2(slotWidth / 2f, slotHeight / 2f);
            holder.MouseEntered += () => AnimateScale(holder, 1.05f, 0.1);
            holder.MouseExited += () => AnimateScale(holder, 1f, 0.1);
            holder.GuiInput += evt =>
            {
                if (evt is InputEventMouseButton mouseButton &&
                    mouseButton.Pressed &&
                    mouseButton.ButtonIndex == MouseButton.Left)
                {
                    ToggleChooseCard(choose, capturedCardId);
                }
            };
            flow.AddChild(holder);
        }

        var needsActionRow = !(choose.MinCount == 1 && choose.MaxCount == 1 && !choose.AllowCancel);
        if (needsActionRow)
        {
            var actionRow = new HBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            actionRow.AddThemeConstantOverride("separation", 10);
            _promptOptions.AddChild(actionRow);

            if (!(choose.MinCount == 1 && choose.MaxCount == 1))
            {
                var canConfirm = _selectedCards.Count >= choose.MinCount && _selectedCards.Count <= choose.MaxCount;
                var capturedChoose = choose;
                var confirmBtn = new Button
                {
                    Text = canConfirm ? $"确认选择 {_selectedCards.Count}/{choose.MaxCount}" : "确认选择",
                    Disabled = !canConfirm,
                    CustomMinimumSize = new Vector2(150, 34),
                };
                StyleSkillButton(confirmBtn);
                confirmBtn.Pressed += () =>
                {
                    var chosenIds = capturedChoose.CandidateCardIds.Where(_selectedCards.Contains).ToArray();
                    foreach (var chosenId in chosenIds)
                    {
                        AnimateResponseCard(capturedChoose, chosenId);
                    }

                    ResolveDecision(PlayerDecision.Cards(chosenIds));
                };
                actionRow.AddChild(confirmBtn);

                if (_selectedCards.Count > 0)
                {
                    var clearBtn = new Button
                    {
                        Text = "清空选择",
                        CustomMinimumSize = new Vector2(110, 34),
                    };
                    StyleSkillButton(clearBtn);
                    clearBtn.Pressed += () =>
                    {
                        _selectedCards.Clear();
                        Render();
                    };
                    actionRow.AddChild(clearBtn);
                }
            }

            if (choose.AllowCancel)
            {
                var cancelBtn = new Button
                {
                    Text = "取消",
                    CustomMinimumSize = new Vector2(110, 34),
                };
                StyleSkillButton(cancelBtn);
                cancelBtn.Pressed += () => ResolveDecision(PlayerDecision.Cancel());
                actionRow.AddChild(cancelBtn);
            }
        }
    }

    private void RenderChooseCardsPrompt(GameView view, ChooseCardsRequest choose)
    {
        _selectedCards.RemoveWhere(id => !choose.CandidateCardIds.Contains(id));
        if (ShouldShowCardChoiceModal(view, choose))
        {
            RenderCardChoiceModal(view, choose);
            return;
        }

        ShowPlayBar(
            $"{choose.Prompt}（需选 {choose.MinCount}~{choose.MaxCount} 张，已选 {_selectedCards.Count}）");
        var canConfirm = _selectedCards.Count >= choose.MinCount && _selectedCards.Count <= choose.MaxCount;
        var capturedChoose = choose;
        AddPlayBarAction(
            canConfirm ? $"确认选择 {_selectedCards.Count}/{choose.MaxCount}" : "确认选择",
            () =>
            {
                var chosenIds = capturedChoose.CandidateCardIds.Where(_selectedCards.Contains).ToArray();
                foreach (var chosenId in chosenIds)
                {
                    AnimateResponseCard(capturedChoose, chosenId);
                }

                ResolveDecision(PlayerDecision.Cards(chosenIds));
            },
            disabled: !canConfirm);
        if (_selectedCards.Count > 0)
        {
            AddPlayBarAction("清空选择", () =>
            {
                _selectedCards.Clear();
                Render();
            });
        }

        if (choose.AllowCancel)
        {
            AddPlayBarAction("取消", () => ResolveDecision(PlayerDecision.Cancel()));
        }

        if (IsNullificationPrompt(choose))
        {
            var skipThisTurn = AddPlayBarAction("本轮不出", () =>
            {
                _skipNullificationTurnNumber = view.TurnNumber;
                _autoDeclinedRequest = null;
                ResolveDecision(PlayerDecision.Cancel());
            });
            skipThisTurn.TooltipText = "本回合内不再询问【无懈可击】，下个回合恢复";
        }
    }

    private static bool IsNullificationPrompt(ChooseCardsRequest choose) =>
        choose.MinCount == 1 &&
        choose.MaxCount == 1 &&
        choose.AllowCancel &&
        choose.Prompt.Contains("【无懈可击】", StringComparison.Ordinal);

    private static bool TryParseTargetOptionId(string id, out int playerId)
    {
        const string prefix = "target:";
        if (id.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(id[prefix.Length..], out playerId))
        {
            return true;
        }

        playerId = -1;
        return false;
    }

    private static string ChoiceDisplayLabel(DecisionOption option)
    {
        if (option.Id.StartsWith("suit:", StringComparison.Ordinal))
        {
            return option.Label switch
            {
                "黑桃" => "♠ 黑桃",
                "红桃" => "♥ 红桃",
                "梅花" => "♣ 梅花",
                "方片" => "♦ 方片",
                _ => option.Label,
            };
        }

        return option.Label;
    }

    private void RenderChooseOptionPrompt(GameView view, ChooseOptionRequest option)
    {
        if (TryRenderHuashenChoicePrompt(view, option))
        {
            return;
        }

        var targetOptions = new List<(int PlayerId, DecisionOption Option)>();
        var otherOptions = new List<DecisionOption>();
        foreach (var candidate in option.Options)
        {
            if (TryParseTargetOptionId(candidate.Id, out var playerId) &&
                view.Players.Any(player => player.Id == playerId))
            {
                targetOptions.Add((playerId, candidate));
            }
            else
            {
                otherOptions.Add(candidate);
            }
        }

        if (targetOptions.Count > 0)
        {
            ShowPlayBar($"{option.Prompt} · 点击高亮座位选择目标");
            RenderChoiceTargetOverlays(view, targetOptions);
            foreach (var other in otherOptions)
            {
                var capturedOther = other;
                AddPlayBarAction(
                    ChoiceDisplayLabel(capturedOther),
                    () => ResolveDecision(PlayerDecision.Option(capturedOther.Id)));
            }

            if (option.AllowCancel)
            {
                AddPlayBarAction("取消", () => ResolveDecision(PlayerDecision.Cancel()));
            }

            return;
        }

        // 开局手气卡：只有「使用手气卡」「保留当前手牌」两个短选项，始终走手牌上方的快捷操作栏，
        // 让玩家看着起手牌直接决定是否换牌。
        var isLuckCardPrompt = option.Options.Any(candidate => candidate.Id == "use_luck");
        var useBar = isLuckCardPrompt ||
                     (option.Options.Count <= 4 &&
                      option.Options.All(candidate => candidate.Label.Length <= 18));
        if (useBar)
        {
            ShowPlayBar(option.Prompt);
            foreach (var decisionOption in option.Options)
            {
                var captured = decisionOption;
                if (isLuckCardPrompt && captured.Id == "use_luck")
                {
                    // 明确使用手气卡：洗牌音效在独立播放器上播放，随后 ResolveDecision 的点击音不会将其截断。
                    AddPlayBarAction(
                        ChoiceDisplayLabel(captured),
                        () =>
                        {
                            PlayLuckCardShuffleSfx();
                            ResolveDecision(PlayerDecision.Option("use_luck"));
                        });
                }
                else if (isLuckCardPrompt && captured.Id == "keep_hand")
                {
                    AddPlayBarAction(
                        ChoiceDisplayLabel(captured),
                        () => ResolveDecision(PlayerDecision.Option("keep_hand")));
                }
                else
                {
                    AddPlayBarAction(
                        ChoiceDisplayLabel(captured),
                        () => ResolveDecision(PlayerDecision.Option(captured.Id)));
                }
            }

            // 手气卡请求自带明确的「保留当前手牌」，不再额外追加语义重复的「取消」按钮。
            if (option.AllowCancel && !isLuckCardPrompt)
            {
                AddPlayBarAction("取消", () => ResolveDecision(PlayerDecision.Cancel()));
            }

            return;
        }

        ShowPromptPanel();
        _promptLabel.Text = option.Prompt;
        var grid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 8);
        _promptOptions.AddChild(grid);
        foreach (var decisionOption in option.Options)
        {
            var captured = decisionOption;
            var button = new Button
            {
                Text = ChoiceDisplayLabel(captured),
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(360, 42),
            };
            StyleSkillButton(button);
            button.AddThemeFontSizeOverride("font_size", 16);
            button.Pressed += () => ResolveDecision(PlayerDecision.Option(captured.Id));
            grid.AddChild(button);
        }

        if (option.AllowCancel)
        {
            var cancel = new Button
            {
                Text = "取消",
                CustomMinimumSize = new Vector2(180, 36),
            };
            StyleSkillButton(cancel);
            cancel.Pressed += () => ResolveDecision(PlayerDecision.Cancel());
            _promptOptions.AddChild(cancel);
        }
    }

    private void RenderChoiceTargetOverlays(
        GameView view,
        List<(int PlayerId, DecisionOption Option)> targets)
    {
        foreach (var target in targets)
        {
            if (!_seatPanels.TryGetValue(target.PlayerId, out var seat))
            {
                continue;
            }

            var compact = target.PlayerId != _humanPlayerId;
            var seatSize = compact ? OpponentSeatSize : SelfSeatSize;
            var overlay = new Button
            {
                Position = seat.Position,
                Size = seatSize,
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                ZIndex = 50,
            };
            var normal = MakePanelStyle(
                new Color(0.05f, 0.2f, 0.13f, 0.16f),
                new Color(0.55f, 0.95f, 0.62f, 0.95f));
            normal.BorderWidthLeft = 3;
            normal.BorderWidthTop = 3;
            normal.BorderWidthRight = 3;
            normal.BorderWidthBottom = 3;
            normal.CornerRadiusTopLeft = 6;
            normal.CornerRadiusTopRight = 6;
            normal.CornerRadiusBottomLeft = 6;
            normal.CornerRadiusBottomRight = 6;
            var hover = MakePanelStyle(
                new Color(0.15f, 0.24f, 0.13f, 0.35f),
                new Color(0.94f, 0.86f, 0.56f, 1f));
            hover.BorderWidthLeft = 4;
            hover.BorderWidthTop = 4;
            hover.BorderWidthRight = 4;
            hover.BorderWidthBottom = 4;
            overlay.AddThemeStyleboxOverride("normal", normal);
            overlay.AddThemeStyleboxOverride("hover", hover);
            overlay.AddThemeStyleboxOverride("pressed", hover);
            overlay.AddThemeStyleboxOverride("focus", normal);
            overlay.AddThemeColorOverride("font_color", new Color(0f, 0f, 0f, 0f));
            overlay.AddThemeColorOverride("font_hover_color", new Color(0f, 0f, 0f, 0f));
            overlay.AddThemeColorOverride("font_pressed_color", new Color(0f, 0f, 0f, 0f));
            var marker = new Label
            {
                Text = "选择目标",
                Position = compact
                    ? new Vector2(seatSize.X - 62 - 5, 34)
                    : new Vector2(48, 10),
                Size = new Vector2(62, compact ? 20 : 22),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            marker.AddThemeFontSizeOverride("font_size", 13);
            marker.AddThemeColorOverride("font_color", new Color(0.82f, 1f, 0.86f));
            marker.AddThemeConstantOverride("outline_size", 5);
            marker.AddThemeColorOverride("font_outline_color", new Color(0.015f, 0.03f, 0.025f, 0.95f));
            overlay.AddChild(marker);
            var capturedOption = target.Option;
            overlay.Pressed += () => ResolveDecision(PlayerDecision.Option(capturedOption.Id));
            _seatLayer.AddChild(overlay);
        }
    }

    private void RenderChooseTargetCardPrompt(GameView view, ChooseTargetCardRequest target)
    {
        ShowPromptPanel();
        var targetName = PlayerName(view, target.TargetPlayerId);
        _promptLabel.Text = $"{target.Prompt}（目标：{targetName}）";
        var flow = new HFlowContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        flow.AddThemeConstantOverride("h_separation", 12);
        flow.AddThemeConstantOverride("v_separation", 8);
        _promptOptions.AddChild(flow);
        foreach (var cardOption in target.Options)
        {
            var capturedOption = cardOption;
            flow.AddChild(BuildTargetCardChoice(view, cardOption, () =>
                ResolveDecision(PlayerDecision.Option(capturedOption.Id))));
        }
    }

    private Control BuildTargetCardChoice(GameView view, TargetCardOption option, Action onPick)
    {
        const float tileWidth = 104f;
        const float tileHeight = 146f;
        var tile = new PanelContainer
        {
            CustomMinimumSize = new Vector2(tileWidth, tileHeight),
            Size = new Vector2(tileWidth, tileHeight),
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = option.Label,
        };
        var style = MakePanelStyle(
            new Color(0.025f, 0.035f, 0.04f, 0.98f),
            new Color(0.78f, 0.62f, 0.34f, 0.95f));
        style.BorderWidthLeft = 2;
        style.BorderWidthTop = 2;
        style.BorderWidthRight = 2;
        style.BorderWidthBottom = 2;
        style.CornerRadiusTopLeft = 6;
        style.CornerRadiusTopRight = 6;
        style.CornerRadiusBottomLeft = 6;
        style.CornerRadiusBottomRight = 6;
        style.ContentMarginLeft = 4;
        style.ContentMarginTop = 4;
        style.ContentMarginRight = 4;
        style.ContentMarginBottom = 4;
        tile.AddThemeStyleboxOverride("panel", style);

        Texture2D? texture = null;
        var caption = option.Label;
        if (option.Zone != TargetCardZone.Hand &&
            option.CardId is int cardId &&
            view.KnownCards.TryGetValue(cardId, out var knownCard))
        {
            texture = GetCardArt(knownCard.DefinitionId);
            caption = knownCard.Name;
        }

        if (texture is null && option.Zone == TargetCardZone.Hand)
        {
            texture = _uiCardBack;
        }

        texture ??= _uiCardFace;
        if (texture is not null)
        {
            tile.AddChild(new TextureRect
            {
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }

        var label = new Label
        {
            Text = caption,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 13);
        label.AddThemeConstantOverride("outline_size", 5);
        label.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.025f, 0.025f, 0.96f));
        label.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.7f));
        tile.AddChild(label);
        tile.MouseEntered += () => tile.SelfModulate = new Color(1.18f, 1.12f, 0.88f);
        tile.MouseExited += () => tile.SelfModulate = new Color(1f, 1f, 1f, 1f);
        tile.GuiInput += evt =>
        {
            if (evt is InputEventMouseButton mouseButton &&
                mouseButton.Pressed &&
                mouseButton.ButtonIndex == MouseButton.Left)
            {
                onPick();
            }
        };
        return tile;
    }

    private void RenderPrompt(GameView view)
    {
        ClearChildren(_promptOptions);
        if (_skillBar is not null)
        {
            ClearChildren(_skillBar);
        }

        var playRequest = _pendingRequest as PlayPhaseRequest;
        if (!ReferenceEquals(playRequest, _activePlayRequest))
        {
            _activePlayRequest = playRequest;
            ResetPlaySelection();
        }

        if (_errorText is not null)
        {
            ShowPromptPanel();
            _promptLabel.Text = "规则引擎发生错误：\n" + _errorText;
            return;
        }

        if (view.Winner != (int)GameWinner.None)
        {
            ShowPromptPanel();
            var resultLines = view.Players.Select(player =>
            {
                var identity = player.Identity is null
                    ? "？"
                    : Enum.TryParse<Identity>(player.Identity, out var parsedIdentity)
                        ? IdentityName(parsedIdentity)
                        : player.Identity;
                var status = player.Alive ? $"体力 {player.Hp}/{player.MaxHp}" : "阵亡";
                return $"{player.Name} · {player.GeneralName} · {identity} · {status}";
            });
            _promptLabel.Text =
                WinnerText((GameWinner)view.Winner) +
                "\n\n—— 本局结算 ——\n" +
                string.Join("\n", resultLines) +
                "\n\n本局结算完成，可点击「主菜单」更换模式或武将。";
            if (_mode == UiMode.Local)
            {
                var again = new Button { Text = "再来一局（单机）" };
                again.Pressed += StartLocalGame;
                _promptOptions.AddChild(again);
            }

            return;
        }

        if (_pendingRequest is null)
        {
            ShowPlayBar(_activePlayRequest is not null ? "出牌阶段已结束，等待下一步……" : "等待行动……");
            return;
        }

        if (_pendingRequest is ChooseCardsRequest pendingNullification &&
            IsNullificationPrompt(pendingNullification) &&
            _skipNullificationTurnNumber == view.TurnNumber)
        {
            ShowPlayBar("本轮不再询问【无懈可击】，等待结算……");
            var requestRef = _pendingRequest;
            if (!ReferenceEquals(_autoDeclinedRequest, requestRef))
            {
                _autoDeclinedRequest = requestRef;
                Callable.From(() =>
                {
                    if (ReferenceEquals(_pendingRequest, requestRef))
                    {
                        ResolveDecision(PlayerDecision.Cancel());
                    }
                }).CallDeferred();
            }

            return;
        }

        if (_pendingRequest is PlayPhaseRequest play)
        {
            RenderPlayPhase(view, play);
            return;
        }

        switch (_pendingRequest)
        {
            case ChooseCardsRequest choose:
            {
                RenderChooseCardsPrompt(view, choose);
                break;
            }

            case ChooseOptionRequest option:
            {
                RenderChooseOptionPrompt(view, option);
                break;
            }

            case ChooseTargetCardRequest target:
            {
                RenderChooseTargetCardPrompt(view, target);
                break;
            }

            default:
                ShowPromptPanel();
                _promptLabel.Text = $"未支持的决策类型：{_pendingRequest.GetType().Name}";
                break;
        }
    }

    // ---------------------------------------------------------------------
    // Small helpers
    // ---------------------------------------------------------------------

    private static void ClearChildren(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static string PlayerName(GameView view, int playerId) =>
        view.Players.FirstOrDefault(player => player.Id == playerId)?.Name ?? $"玩家{playerId}";

    private static string FormatLogLineForDisplay(string line, GameView view)
    {
        var display = Regex.Replace(
            line,
            @"\bPlayer (\d+)\b",
            match => PlayerName(view, int.Parse(match.Groups[1].Value)));
        display = Regex.Replace(
            display,
            @"\bplayer (\d+)\b",
            match => PlayerName(view, int.Parse(match.Groups[1].Value)));
        display = Regex.Replace(
            display,
            @"\bon (\d+)(?=[.,;:]|\s|$)",
            match => "on " + PlayerName(view, int.Parse(match.Groups[1].Value)));
        display = display.Replace("'s ", " 的 ");
        display = Regex.Replace(
            display,
            @"^Turn (\d+) starts: (.+?) \(\2\)\.$",
            "Turn $1 starts: $2.");
        return TranslateEngineLogToChinese(display);
    }

    private static string ShortPlayerName(GameView view, int playerId)
    {
        var name = PlayerName(view, playerId);
        const string computerPrefix = "电脑·";
        return name.StartsWith(computerPrefix, StringComparison.Ordinal)
            ? name[computerPrefix.Length..]
            : name;
    }

    private static bool TryParsePort(string text, out int port)
    {
        port = 0;
        var trimmed = (text ?? string.Empty).Trim();
        var portPart = trimmed.Contains(':') ? trimmed[(trimmed.LastIndexOf(':') + 1)..] : trimmed;
        return int.TryParse(portPart, out port) && port is > 0 and <= 65535;
    }

    private static bool TryParseAddress(string text, out string host, out int port)
    {
        host = "127.0.0.1";
        port = 7777;
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return false;
        }

        var separator = trimmed.LastIndexOf(':');
        if (separator >= 0)
        {
            host = trimmed[..separator].Trim();
            var portText = trimmed[(separator + 1)..];
            if (host.Length == 0 || !int.TryParse(portText, out port) || port is < 1 or > 65535)
            {
                return false;
            }

            return true;
        }

        return int.TryParse(trimmed, out port) && port is > 0 and <= 65535;
    }

    private static string IdentityName(Identity identity) => identity switch
    {
        Identity.Lord => "主公",
        Identity.Loyalist => "忠臣",
        Identity.Rebel => "反贼",
        Identity.Renegade => "内奸",
        _ => "？",
    };

    private static string PhaseName(GamePhase phase) => phase switch
    {
        GamePhase.Prepare => "准备阶段",
        GamePhase.Judgment => "判定阶段",
        GamePhase.Draw => "摸牌阶段",
        GamePhase.Play => "出牌阶段",
        GamePhase.Discard => "弃牌阶段",
        GamePhase.Finish => "结束阶段",
        _ => "回合切换",
    };

    private static string WinnerText(GameWinner winner) => winner switch
    {
        GameWinner.LordSide => "主公与忠臣获胜！",
        GameWinner.RebelSide => "反贼获胜！",
        GameWinner.Renegade => "内奸获胜！",
        _ => "本局结束",
    };

    private static string SlotName(string? slot) => slot switch
    {
        "Weapon" => "武器",
        "Armor" => "防具",
        "Treasure" => "宝物",
        "OffensiveHorse" => "进攻马",
        "DefensiveHorse" => "防御马",
        _ => slot ?? "装备",
    };

    private static string SuitSymbol(Suit suit) => suit switch
    {
        Suit.Spade => "♠",
        Suit.Heart => "♥",
        Suit.Club => "♣",
        Suit.Diamond => "♦",
        _ => "?",
    };

    private static string RankName(int rank) => rank switch
    {
        1 => "A",
        11 => "J",
        12 => "Q",
        13 => "K",
        _ => rank.ToString(),
    };
}

/// <summary>Draws gold arrow lines from table cards to their target seat panels, fading out automatically.</summary>
internal sealed partial class TableGuideLayer : Control
{
    private const float HoldSeconds = 1.6f;
    private const float FadeSeconds = 0.45f;
    private const float TotalSeconds = HoldSeconds + FadeSeconds;

    private sealed class GuideEntry
    {
        public required Control Card { get; init; }
        public required int TargetId { get; init; }
        public float Age { get; set; }
    }

    private readonly List<GuideEntry> _guides = [];

    public Func<int, Control?>? SeatLookup { get; set; }

    public void AddGuides(Control card, IEnumerable<int> targetIds)
    {
        foreach (var targetId in targetIds.Distinct())
        {
            _guides.Add(new GuideEntry { Card = card, TargetId = targetId, Age = 0f });
        }

        QueueRedraw();
    }

    public void ClearGuides()
    {
        if (_guides.Count == 0)
        {
            return;
        }

        _guides.Clear();
        QueueRedraw();
    }

    public void Tick(float delta)
    {
        if (_guides.Count == 0)
        {
            return;
        }

        for (var i = _guides.Count - 1; i >= 0; i--)
        {
            var entry = _guides[i];
            entry.Age += delta;
            if (!IsInstanceValid(entry.Card) || entry.Age >= TotalSeconds)
            {
                _guides.RemoveAt(i);
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var entry in _guides)
        {
            if (!IsInstanceValid(entry.Card))
            {
                continue;
            }

            var seat = SeatLookup?.Invoke(entry.TargetId);
            if (seat is null || !IsInstanceValid(seat))
            {
                continue;
            }

            var alpha = entry.Age <= HoldSeconds
                ? 1f
                : Math.Clamp(1f - (entry.Age - HoldSeconds) / FadeSeconds, 0f, 1f);
            if (alpha <= 0.01f)
            {
                continue;
            }

            var start = entry.Card.Position + entry.Card.Size / 2f;
            var end = seat.Position + seat.Size / 2f;
            var delta = end - start;
            if (delta.LengthSquared() < 1f)
            {
                continue;
            }

            var direction = delta.Normalized();
            var side = new Vector2(-direction.Y, direction.X);
            var tip = end - direction * 8f;
            DrawLine(start, tip, new Color(0.02f, 0.018f, 0.012f, 0.62f * alpha), 6f, true);
            DrawLine(start, tip, new Color(1f, 0.8f, 0.42f, 0.92f * alpha), 2.6f, true);
            DrawColoredPolygon(
                new[]
                {
                    tip + direction * 18f,
                    tip - direction * 4f + side * 9f,
                    tip - direction * 4f - side * 9f,
                },
                new Color(0.02f, 0.018f, 0.012f, 0.7f * alpha));
            DrawColoredPolygon(
                new[]
                {
                    tip + direction * 13f,
                    tip - direction * 1f + side * 5.5f,
                    tip - direction * 1f - side * 5.5f,
                },
                new Color(1f, 0.84f, 0.48f, 0.98f * alpha));
        }
    }
}
