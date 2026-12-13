using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Utils;
using osu.Game.Rulesets.Sentakki.Extensions;
using osu.Game.Rulesets.Sentakki.Objects;
using osu.Game.Rulesets.Sentakki.Objects.Drawables;
using osu.Game.Rulesets.Sentakki.Objects.Drawables.Pieces.Slides;
using osu.Game.Rulesets.Sentakki.Skinning;
using osu.Game.Rulesets.Sentakki.Skinning.Default;
using osu.Game.Rulesets.Sentakki.UI;
using osu.Game.Screens.Edit;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Sentakki.Edit.Blueprints.Slides;

public partial class SlideSelectionBlueprint : SentakkiSelectionBlueprint<Slide, DrawableSlide>
{
    private readonly SlideBodyHighlight? slideBodyHighlight;

    [Cached]
    private readonly SlideTapPiece slideTapHighlight;

    private readonly SkinnableDrawable tapHighlight;

    public override Quad SelectionQuad => slideTapHighlight.ScreenSpaceDrawQuad;

    public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        => slideTapHighlight.ReceivePositionalInputAt(screenSpacePos) || DrawableObject.SlideBodies.Select(s => s.Slidepath).Any(s => s.ReceivePositionalInputAt(screenSpacePos));

    public SlideSelectionBlueprint(Slide item)
        : base(item)
    {
        Anchor = Anchor.Centre;
        Origin = Anchor.Centre;

        if (item.SlideInfoList.Count == 1)
            AddInternal(slideBodyHighlight = new SlideBodyHighlight(item, item.SlideInfoList[0]));

        AddInternal(
            new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Colour = Color4.YellowGreen,
                Children =
                [
                    slideTapHighlight = new SlideTapPiece(),
                    tapHighlight = new SkinnableDrawable(new SentakkiSkinComponentLookup(SentakkiSkinComponents.Tap), _ => new TapRing())
                    {
                        RelativeSizeAxes = Axes.None,
                        Size = new Vector2(TapRing.CIRCLE_RADIUS * 2),
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                    }
                ]
            }
        );
    }

    [Resolved]
    private EditorClock editorClock { get; set; } = null!;

    private readonly Bindable<double> animationSpeed = new Bindable<double>(5);

    [BackgroundDependencyLoader]
    private void load(SentakkiHitObjectComposer composer)
    {
        animationSpeed.BindTo(composer.DrawableRuleset.AdjustedAnimDuration);
    }

    protected override void Update()
    {
        base.Update();

        Rotation = SentakkiExtensions.GetRotationForLane(HitObject.Lane);

        float targetScale = Interpolation.ValueAt(HitObject.StartTime, 1f, 0f, editorClock.CurrentTime + (animationSpeed.Value / 2), editorClock.CurrentTime + animationSpeed.Value);
        targetScale = Math.Clamp(targetScale, 0, 1);

        tapHighlight.Scale = slideTapHighlight.Scale = new Vector2(targetScale);

        slideTapHighlight.Y = -Interpolation.ValueAt(
            HitObject.StartTime,
            SentakkiPlayfield.INTERSECTDISTANCE,
            SentakkiPlayfield.NOTESTARTDISTANCE,
            editorClock.CurrentTime,
            editorClock.CurrentTime + (animationSpeed.Value / 2)
        );

        slideTapHighlight.Y = Math.Clamp(slideTapHighlight.Y, -SentakkiPlayfield.INTERSECTDISTANCE, -SentakkiPlayfield.NOTESTARTDISTANCE);
        tapHighlight.Y = slideTapHighlight.Y;

        switch (Item.TapType)
        {
            case Slide.TapTypeEnum.None:
                slideTapHighlight.Alpha = 0.5f;
                tapHighlight.Alpha = 0;
                slideTapHighlight.Stars.Rotation = 0;
                slideTapHighlight.SecondStar.Alpha = 0;
                break;

            // While there is no way to manually make this in the editor, it could still appear due to converts/imports.
            case Slide.TapTypeEnum.Tap:
                slideTapHighlight.Alpha = 0f;
                tapHighlight.Alpha = 1;
                break;

            default:
                SlideTapPiece tapVisual = (SlideTapPiece)DrawableObject.SlideTaps.Child.TapVisual;

                slideTapHighlight.Stars.Rotation = tapVisual.Stars.Rotation;
                slideTapHighlight.SecondStar.Alpha = tapVisual.SecondStar.Alpha;

                slideTapHighlight.Alpha = 1f;
                tapHighlight.Alpha = 0;
                break;
        }

        foreach (var s in DrawableObject.SlideBodies)
        {
            if (IsSelected)
                s.Hide();
            else
                s.Show();
        }

        slideBodyHighlight?.UpdateFrom(DrawableObject.SlideBodies[0]);
    }
}
