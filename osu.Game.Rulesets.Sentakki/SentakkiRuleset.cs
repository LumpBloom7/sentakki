using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Bindings;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Localisation;
using osu.Game.Online.Placeholders;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Configuration;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Replays.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Sentakki.Beatmaps;
using osu.Game.Rulesets.Sentakki.Configuration;
using osu.Game.Rulesets.Sentakki.Difficulty;
using osu.Game.Rulesets.Sentakki.Edit;
using osu.Game.Rulesets.Sentakki.Extensions;
using osu.Game.Rulesets.Sentakki.Localisation;
using osu.Game.Rulesets.Sentakki.Mods;
using osu.Game.Rulesets.Sentakki.Objects;
using osu.Game.Rulesets.Sentakki.Replays;
using osu.Game.Rulesets.Sentakki.Scoring;
using osu.Game.Rulesets.Sentakki.Skinning.Argon;
using osu.Game.Rulesets.Sentakki.Skinning.Default;
using osu.Game.Rulesets.Sentakki.Skinning.Legacy;
using osu.Game.Rulesets.Sentakki.Statistics;
using osu.Game.Rulesets.Sentakki.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Edit.Setup;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Sentakki;

public partial class SentakkiRuleset : Ruleset
{
    public override string RulesetAPIVersionSupported => CURRENT_RULESET_API_VERSION;

    private static readonly Lazy<bool> is_development_build
        = new Lazy<bool>(() => typeof(SentakkiRuleset).Assembly.GetCustomAttributes(false).OfType<DebuggableAttribute>().Any(da => da.IsJITTrackingEnabled));

    public static bool IsDevelopmentBuild => is_development_build.Value;

    public override string Description => IsDevelopmentBuild ? "sentakki (Dev build)" : "sentakki";
    public override string PlayingVerb => "Washing laundry";

    public const string SHORT_NAME = "Sentakki";
    public override string ShortName => SHORT_NAME;

    #region Editor

    public override bool EditorShowScrollSpeed => false;

    public override HitObjectComposer CreateHitObjectComposer()
        => new SentakkiHitObjectComposer(this);

    public override IEnumerable<Drawable> CreateEditorSetupSections()
    {
        return
        [
            new MetadataSection(),
            new FillFlowContainer
            {
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(25),
                Children =
                [
                    new ResourcesSection { RelativeSizeAxes = Axes.X },
                    new DesignSection { RelativeSizeAxes = Axes.X },
                ]
            }
        ];
    }

    #endregion

    public override IEnumerable<RulesetBeatmapAttribute> GetBeatmapAttributesForDisplay(IBeatmapInfo beatmapInfo, IReadOnlyCollection<Mod> mods) => [];

    public override ScoreProcessor CreateScoreProcessor() => new SentakkiScoreProcessor(this);
    public override HealthProcessor CreateHealthProcessor(double drainStartTime) => new SentakkiHealthProcessor();

    public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null) =>
        new DrawableSentakkiRuleset(this, beatmap, mods);

    public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap) =>
        new CompositeBeatmapConverter(beatmap, this);

    public override IBeatmapProcessor CreateBeatmapProcessor(IBeatmap beatmap) =>
        new SentakkiBeatmapProcessor(beatmap);

    public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) =>
        new SentakkiDifficultyCalculator(RulesetInfo, beatmap);

    public override IConvertibleReplayFrame CreateConvertibleReplayFrame() => new SentakkiReplayFrame();

    public override PerformanceCalculator CreatePerformanceCalculator() => new SentakkiPerformanceCalculator(this);

    public override IEnumerable<Mod> GetModsFor(ModType type)
    {
        switch (type)
        {
            case ModType.DifficultyReduction:
                return
                [
                    new MultiMod(new SentakkiModHalfTime(), new SentakkiModDaycore())
                ];

            case ModType.DifficultyIncrease:
                return
                [
                    new SentakkiModHardRock(),
                    new MultiMod(new SentakkiModSuddenDeath(), new SentakkiModPerfect()),
                    new MultiMod(new SentakkiModChallenge(), new SentakkiModAccuracyChallenge()),
                    new MultiMod(new SentakkiModDoubleTime(), new SentakkiModNightcore()),
                    new SentakkiModHidden()
                ];

            case ModType.Automation:
                return
                [
                    new SentakkiModAutoplay(),
                    new SentakkiModNoTouch(),
                    new SentakkiModRelax()
                ];

            case ModType.Conversion:
                return
                [
                    new SentakkiModExperimental(),
                    new SentakkiModClassic(),
                    new SentakkiModMirror(),
                    new SentakkiModDifficultyAdjust()
                ];

            case ModType.Fun:
                return
                [
                    new MultiMod(new ModWindUp(), new ModWindDown()),
                    new SentakkiModBarrelRoll(),
                    new SentakkiModMuted(),
                    new ModAdaptiveSpeed(),
                    new SentakkiModSynesthesia()
                ];

            case ModType.System:
                return
                [
                    new SentakkiModTouchDevice()
                ];

            default:
                return [];
        }
    }

    public override ScoreMultiplierCalculator CreateScoreMultiplierCalculator(ScoreMultiplierContext context)
        => new SentakkiScoreMultiplierCalculator(context);

    public override RulesetSettingsSubsection CreateSettings() => new SentakkiSettingsSubsection(this);

    public override IRulesetConfigManager CreateConfig(SettingsStore? settings) => new SentakkiRulesetConfigManager(settings, RulesetInfo);

    public override IEnumerable<KeyBinding> GetDefaultKeyBindings(int variant = 0)
    {
        switch (variant)
        {
            default:
                return
                [
                    new KeyBinding(InputKey.Z, SentakkiAction.Button1),
                    new KeyBinding(InputKey.X, SentakkiAction.Button2),
                    new KeyBinding(InputKey.MouseLeft, SentakkiAction.Button1),
                    new KeyBinding(InputKey.MouseRight, SentakkiAction.Button2),
                    new KeyBinding(InputKey.Number1, SentakkiAction.Key1),
                    new KeyBinding(InputKey.Number2, SentakkiAction.Key2),
                    new KeyBinding(InputKey.Number3, SentakkiAction.Key3),
                    new KeyBinding(InputKey.Number4, SentakkiAction.Key4),
                    new KeyBinding(InputKey.Number5, SentakkiAction.Key5),
                    new KeyBinding(InputKey.Number6, SentakkiAction.Key6),
                    new KeyBinding(InputKey.Number7, SentakkiAction.Key7),
                    new KeyBinding(InputKey.Number8, SentakkiAction.Key8)
                ];

            case EDITOR_VARIANT:
                return
                [
                    new KeyBinding(InputKey.Number2, SentakkiAction.EditorTapTool),
                    new KeyBinding(InputKey.Number3, SentakkiAction.EditorHoldTool),
                    new KeyBinding(InputKey.Number4, SentakkiAction.EditorSlideTool),
                    new KeyBinding(InputKey.Number5, SentakkiAction.EditorTouchTool),
                    new KeyBinding(InputKey.Number6, SentakkiAction.EditorTouchHoldTool),

                    new KeyBinding(InputKey.T, SentakkiAction.EditorToggleBreak),
                    new KeyBinding(InputKey.Y, SentakkiAction.EditorToggleEx),

                    // Not supported yet, hide these for now
                    //new KeyBinding(new KeyCombination(InputKey.Alt, InputKey.T), SentakkiAction.EditorToggleBreakSlide),
                    //new KeyBinding(new KeyCombination(InputKey.Alt, InputKey.Y), SentakkiAction.EditorToggleExSlide),

                    new KeyBinding(InputKey.U, SentakkiAction.EditorToggleLaneSnapGrid),
                    new KeyBinding(InputKey.I, SentakkiAction.EditorToggleTouchSnapGrid),
                ];
        }
    }

    public override StatisticItem[] CreateStatisticsForScore(ScoreInfo score, IBeatmap playableBeatmap) =>
    [
        new StatisticItem(SentakkiStatisticsStrings.TimingDistribution, () => new HitEventTimingDistributionGraph(score.HitEvents)
        {
            RelativeSizeAxes = Axes.X,
            Height = 250
        }, true),

        new StatisticItem(SentakkiStatisticsStrings.JudgementChart, () => new JudgementChart([.. score.HitEvents.Where(e => e.HitObject is SentakkiHitObject)])
        {
            RelativeSizeAxes = Axes.X,
            Size = new Vector2(1, 250)
        }, true),

        new StatisticItem(string.Empty, () => new SimpleStatisticTable(2, [
            new AverageHitError(score.HitEvents),
            new UnstableRate(score.HitEvents)
        ]), true)
    ];

    public override ExtendedRankingRulesetContent CreateStatisticsForResults(IScoreInfo score, IBeatmap playableBeatmap)
    {
        IEnumerable<Drawable> leftColumn()
        {
            if (score is IScoreWithReplayData scoreWithReplayData)
                yield return new TimingStatisticsPanel(scoreWithReplayData);
        }

        IEnumerable<Drawable> rightColumn()
        {
            if (score is not IScoreWithReplayData scoreWithReplayData || scoreWithReplayData.HitEvents.Count == 0)
            {
                yield return new MessagePlaceholder(ResultsScreenStrings.NoReplayDataPlaceholder)
                {
                    AutoSizeAxes = Axes.None,
                    Height = 300,
                };

                yield break;
            }

            yield return new StatisticItemPanel(SentakkiStatisticsStrings.JudgementChart)
            {
                Child = new JudgementChart([.. scoreWithReplayData.HitEvents.Where(e => e.HitObject is SentakkiHitObject)])
                {
                    RelativeSizeAxes = Axes.X,
                    Size = new Vector2(1, 200)
                }
            };
            yield return new StatisticItemPanel(ResultsScreenStrings.TimingDistributionGraphPanelHeader)
            {
                Child = new HitEventTimingDistributionGraph(scoreWithReplayData.HitEvents)
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 100,
                },
            };
        }

        return new ExtendedRankingRulesetContent(
            LeftColumn: leftColumn,
            RightColumn: rightColumn);
    }


    public override Drawable CreateIcon() =>
        new ConstrainedIconContainer
        {
            Icon = new SentakkiIcon(this),
            Size = new Vector2(100, 100)
        };

    public override IEnumerable<HitResult> GetValidHitResults()
        => [HitResult.Perfect, HitResult.Great, HitResult.Good, HitResult.Meh, HitResult.Miss];

    public override LocalisableString GetDisplayNameForHitResult(HitResult result) => result.GetDisplayNameForSentakkiResult();

    public override ISkin? CreateSkinTransformer(ISkin skin, IBeatmap beatmap)
    {
        return skin switch
        {
            ArgonSkin => new SentakkiArgonSkinTransformer(skin),
            LegacySkin => new SentakkiLegacySkinTransformer(skin),
            _ => new SentakkiDefaultSkinTransformer(skin),
        };
    }

    public partial class SentakkiIcon : CompositeDrawable
    {
        private readonly Ruleset ruleset;

        public SentakkiIcon(Ruleset ruleset)
        {
            Anchor = Origin = Anchor.Centre;
            this.ruleset = ruleset;
            FillAspectRatio = 1;
            FillMode = FillMode.Fit;
            Size = new Vector2(100, 100);
        }

        // We don't want to generate a new texture store everytime this used, so we create a single texture store for all usages of this icon.
        private static LargeTextureStore? textureStore;

        [BackgroundDependencyLoader]
        private void load(GameHost host)
        {
            textureStore ??= new LargeTextureStore(host.Renderer, host.CreateTextureLoaderStore(ruleset.CreateResourceStore()));

            AddInternal(new Sprite
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                RelativeSizeAxes = Axes.Both,
                Texture = textureStore.Get("Textures/SentakkiIcon.png"),
            });

            if (IsDevelopmentBuild)
            {
                AddInternal(new Container
                {
                    Anchor = Anchor.BottomRight,
                    Origin = Anchor.BottomRight,
                    Size = new Vector2(60, 35),
                    Children =
                    [
                        // Used to offset the fonts being misaligned
                        new Container
                        {
                            Anchor = Anchor.BottomCentre,
                            Origin = Anchor.BottomCentre,
                            Size = new Vector2(60, 32),
                            CornerRadius = 8f,
                            CornerExponent = 2.5f,
                            Masking = true,
                            Child = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                            },
                        },
                        new SpriteText
                        {
                            Text = "DEV",
                            Colour = Color4.Gray,
                            Font = OsuFont.Torus.With(size: 32, weight: FontWeight.Bold),
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                        }
                    ]
                });
            }
        }
    }
}
