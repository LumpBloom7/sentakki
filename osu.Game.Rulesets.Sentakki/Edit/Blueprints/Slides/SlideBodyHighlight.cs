using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Events;
using osu.Game.Rulesets.Sentakki.Objects;
using osu.Game.Rulesets.Sentakki.Objects.Drawables;
using osu.Game.Rulesets.Sentakki.Objects.Drawables.Pieces.Slides;
using osu.Game.Rulesets.Sentakki.Objects.SlidePath;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Sentakki.Edit.Blueprints.Slides;

public partial class SlideBodyHighlight : CompositeDrawable
{
    private readonly StarPiece[] starPieces;
    private readonly Container<SlideSegmentHighlight> slideSegments;

    private readonly SlideBodyInfo slideBodyInfo;
    private readonly Slide slide;

    [UsedImplicitly]
    private readonly IBindable<int> versionBindable;

    public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        => slideSegments.Children.Any(c => c.IsHovered);

    public SlideBodyHighlight(Slide slide, SlideBodyInfo slideBodyInfo)
    {
        Anchor = Anchor.Centre;
        Origin = Anchor.Centre;

        this.slideBodyInfo = slideBodyInfo;
        this.slide = slide;

        versionBindable = slideBodyInfo.Version.GetBoundCopy();

        starPieces = new StarPiece[3];

        for (int i = 0; i < 3; ++i)
            starPieces[i] = new StarPiece();

        InternalChildren =
        [
            new Container
            {
                Colour = Color4.YellowGreen,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                // Slide paths are built with the assumption that it will always start from Lane 0
                // We apply a counter rotation so that the visuals line up when lane rotation is applied at a higher level.
                Rotation = -22.5f,
                Children =
                [
                    slideSegments = new Container<SlideSegmentHighlight>
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                    },
                    new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Children = starPieces,
                    },
                ]
            },
            new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Rotation = 5f,
                // Slide paths are built with the assumption that it will always start from Lane 0
                // We apply a counter rotation so that the visuals line up when lane rotation is applied at a higher level.
                Children =
                [
                    new SlideOffsetTool(slide, slideBodyInfo)
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.TopCentre,
                    }
                ]
            },
        ];

        versionBindable.BindValueChanged(_ => createSegmentHighlights(), true);
    }

    private void createSegmentHighlights()
    {
        if (slideSegments.Count == slideBodyInfo.Segments.Count)
            return;

        List<SlideSegmentHighlight> newSegments = [];

        int offset = 0;
        for (int i = 0; i < slideBodyInfo.Segments.Count; ++i)
        {
            newSegments.Add(new(slide, i) { Rotation = offset * 45 });

            offset += slideBodyInfo.Segments[i].RelativeEndLane;
        }

        newSegments.Reverse();

        slideSegments.Children = newSegments;
        lastHovered = null;
    }

    public void UpdateFrom(DrawableSlideBody drawableObject)
    {
        for (int i = 0; i < starPieces.Length; ++i)
        {
            var localStar = starPieces[i];
            var dhoStar = drawableObject.SlideStars[i];

            localStar.Alpha = dhoStar.Alpha;
            localStar.Scale = dhoStar.Scale;
            localStar.Rotation = dhoStar.Rotation;
            localStar.Position = dhoStar.Position;
        }
    }

    private SlideSegmentHighlight? lastHovered;

    [Resolved]
    private EditorBeatmap beatmap { get; set; } = null!;

    private void applySegmentHighlighting(bool releasing = false)
    {
        SlideSegmentHighlight? hoverTarget = null;
        bool targetIsDragDot = false;

        foreach (var item in slideSegments.Reverse())
        {
            // Any dragged segments is considered "hovered", which gets absolute priority
            if (item.IsDragged)
            {
                hoverTarget = item;
                break;
            }

            if (!item.IsHovered)
                continue;

            // If the user is explicitly pointing at the drag dot, prioritise that intent
            // This can get overriden by any dragged segment if encountered later
            if (item.DragDotHovered && !targetIsDragDot)
            {
                hoverTarget = item;
                targetIsDragDot = true;
            }

            // Pick the topmost item otherwise
            hoverTarget ??= item;
        }

        // Decrease opacity of slide segments that aren't being targeted, so the targetted one is better shown
        foreach (var item in slideSegments)
        {
            if (item == hoverTarget || slideBodyInfo.Segments.Count == 1)
                item.Alpha = 1f;
            else if (!releasing && (hoverTarget?.IsDragged ?? false))
                item.Alpha = 0.15f;
            else
                item.Alpha = 0.3f;
        }

        if (lastHovered == hoverTarget)
            return;

        hoverTarget?.Hover();
        lastHovered?.Unhover();

        lastHovered = hoverTarget;
    }

    protected override bool OnMouseMove(MouseMoveEvent e)
    {
        // HACK: We really only want to allow interactivity iff this is the only hitobject selected
        if (beatmap.SelectedHitObjects.Count == 1)
            applySegmentHighlighting();

        return base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseUpEvent e)
    {
        if (beatmap.SelectedHitObjects.Count == 1)
            applySegmentHighlighting(true);

        base.OnMouseUp(e);
    }

    protected override bool OnHover(HoverEvent e)
    {
        // HACK: We really only want to allow interactivity iff this is the only hitobject selected
        if (beatmap.SelectedHitObjects.Count == 1)
            applySegmentHighlighting();

        return base.OnHover(e);
    }

    protected override void OnHoverLost(HoverLostEvent e)
    {
        lastHovered?.Unhover();
        lastHovered = null;

        foreach (var item in slideSegments)
            item.Alpha = 1;
    }
}
