using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Sentakki.Extensions;
using osu.Game.Rulesets.Sentakki.Objects;
using osu.Game.Rulesets.Sentakki.Objects.Drawables.Pieces;
using osu.Game.Rulesets.Sentakki.Objects.Drawables.Pieces.Slides;
using osu.Game.Rulesets.Sentakki.Objects.SlidePath;
using osu.Game.Rulesets.Sentakki.UI;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Rulesets.Sentakki.Edit.Blueprints.Slides;

public partial class SlideSegmentHighlight : CompositeDrawable, IHasContextMenu
{
    [Resolved]
    private EditorBeatmap beatmap { get; set; } = null!;

    private readonly Slide slide;
    public int SegmentIndex { get; }

    private SlideBodyInfo slideBodyInfo => slide.SlideInfoList[0];
    private SlideSegment segment => slideBodyInfo.Segments[SegmentIndex];

    private readonly SlideVisual visual;
    private readonly Drawable dragDotContainer;
    private readonly DotPiece dragDot;

    [UsedImplicitly]
    private readonly IBindable<int> versionBindable;

    [Resolved]
    private SlideTapPiece slideTapPiece { get; set; } = null!;

    [Resolved]
    private OsuContextMenuContainer? contextMenuContainer { get; set; }

    [UsedImplicitly]
    private readonly Bindable<int> slideLaneBindable;

    public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
    {
        // HACK: We really only want to allow interactivity iff this is the only hitobject selected
        if (beatmap.SelectedHitObjects.Count != 1)
            return false;

        if (IsDragged)
            return true;

        // Special behaviour: We don't want to allow the slide segment to take control when the target is actually the tap.
        if (slideTapPiece.ReceivePositionalInputAt(screenSpacePos))
            return false;

        return visual.ReceivePositionalInputAt(screenSpacePos) || dragDot.ReceivePositionalInputAt(screenSpacePos);
    }

    public SlideSegmentHighlight(Slide slide, int segmentIndex)
    {
        this.slide = slide;
        slideLaneBindable = slide.LaneBindable.GetBoundCopy();

        // When the start lane changes, we forcefully close the context menu to avoid the endLane dropdown making no
        slideLaneBindable.BindValueChanged(_ => contextMenuContainer?.CloseMenu());

        SegmentIndex = segmentIndex;

        InternalChildren =
        [
            visual = new SlideVisual(),
            dragDotContainer = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Children =
                [
                    dragDot = new DotPiece
                    {
                        Y = -SentakkiPlayfield.INTERSECTDISTANCE,
                    },
                ]
            },
        ];

        versionBindable = slideBodyInfo.Version.GetBoundCopy();
        versionBindable.BindValueChanged(_ => updateSelf(), true);
    }

    private void updateSelf()
    {
        int offset = slideBodyInfo.Segments.Take(SegmentIndex).Sum(s => s.RelativeEndLane);
        Rotation = offset * 45;
        visual.SlideBodyInfo = new SlideBodyInfo
        {
            Segments = [segment]
        };

        dragDotContainer.Rotation = (segment.RelativeEndLane * 45) + 22.5f;
    }

    [Resolved]
    private SentakkiBlueprintContainer blueprintContainer { get; set; } = null!;

    #region Context menu updates

    private List<(PathShape Shape, TernaryStateRadioMenuItem MenuItem)>? shapeMenuItems;
    private (int RelativeEndLane, TernaryStateRadioMenuItem MenuItem)[]? endLaneMenuItems;
    private TernaryStateToggleMenuItem? mirrorMenuItem;

    private void updateContextMenuItems()
    {
        if (shapeMenuItems is null)
            return;

        // If shapeMenuItems is not null, we know these are not null as well
        Debug.Assert(endLaneMenuItems is not null);
        Debug.Assert(mirrorMenuItem is not null);

        foreach (var (shape, menuItem) in shapeMenuItems)
            menuItem.State.Value = segment.Shape == shape ? TernaryState.True : TernaryState.False;

        foreach (var (endLane, menuItem) in endLaneMenuItems)
        {
            menuItem.State.Value = segment.RelativeEndLane == endLane ? TernaryState.True : TernaryState.False;
            menuItem.Action.Disabled = !SlidePaths.CheckSlideValidity(segment with { RelativeEndLane = endLane });
        }

        mirrorMenuItem.State.Value = segment.Mirrored ? TernaryState.True : TernaryState.False;
    }

    #endregion

    private IEnumerable<MenuItem> createContextMenuItems()
    {
        // Add the items present in the SelectionHandler context menu
        foreach (var item in blueprintContainer.SelectionHandler.GetContextMenuItemsForSelection())
            yield return item;

        yield return new OsuMenuItemSpacer();

        shapeMenuItems = [.. Enum.GetValues<PathShape>().Select(s => (s, new TernaryStateRadioMenuItem($"{s}", action: _ => changeShape(s))))];


        int currentEndLane = slide.Lane + slideBodyInfo.Segments.Take(SegmentIndex + 1).Sum(s => s.RelativeEndLane);
        currentEndLane = SentakkiExtensions.NormalizeLaneNumber(currentEndLane);

        int startLane = SentakkiExtensions.NormalizeLaneNumber(currentEndLane - segment.RelativeEndLane);

        endLaneMenuItems =
        [
            .. Enumerable.Range(0, 8)
                         .Select(i => (
                             i,
                             new TernaryStateRadioMenuItem($"{SentakkiExtensions.NormalizeLaneNumber(i + startLane) + 1}",
                                 action: _ => changeEndLane(i))))
        ];

        yield return new OsuMenuItem("Shape")
        {
            Items = [.. shapeMenuItems.Select(kvp => kvp.MenuItem)],
        };

        yield return new OsuMenuItem("End Lane")
        {
            Items =
            [
                .. endLaneMenuItems.OrderBy(kvp => SentakkiExtensions.NormalizeLaneNumber(kvp.RelativeEndLane + startLane))
                                   .Select(kvp => kvp.MenuItem)
            ]
        };

        mirrorMenuItem = new TernaryStateToggleMenuItem("Mirrored", action: _ => mirrorSegment());

        yield return mirrorMenuItem;

        yield return new OsuMenuItem("Duplicate segment", MenuItemType.Standard, action: duplicateSegment);

        if (slideBodyInfo.Segments.Count > 1)
            yield return new OsuMenuItem("Delete segment", MenuItemType.Destructive, deleteSegment);

        yield return new OsuMenuItemSpacer();

        yield return new OsuMenuItem("Delete slide", MenuItemType.Destructive, deleteSlide);

        // Let's ensure the initial state is correct
        updateContextMenuItems();
    }

    public MenuItem[] ContextMenuItems => [.. createContextMenuItems()];

    private void deleteSlide()
    {
        beatmap.Remove(slide);
    }

    private void deleteSegment()
    {
        slideBodyInfo.Segments = [.. slideBodyInfo.Segments.Where((v, i) => i != SegmentIndex)];
        beatmap.Update(slide);
    }

    private void duplicateSegment()
    {
        List<SlideSegment> updatedSegments = [.. slideBodyInfo.Segments];

        updatedSegments.Insert(SegmentIndex, segment);

        slideBodyInfo.Segments = updatedSegments;
        beatmap.Update(slide);
    }

    private void mirrorSegment()
    {
        var segments = slideBodyInfo.Segments.ToList();

        segments[SegmentIndex] = segment with { Mirrored = !segment.Mirrored };

        slideBodyInfo.Segments = segments;
        beatmap.Update(slide);
    }

    private void changeShape(PathShape shape)
    {
        if (segment.Shape == shape)
            return;

        var segments = slideBodyInfo.Segments.ToList();

        var candidateSegment = segment with { Shape = shape };
        int relativeEnd = segment.RelativeEndLane;

        int offset = 1;
        while (!SlidePaths.CheckSlideValidity(candidateSegment))
        {
            candidateSegment.RelativeEndLane = SentakkiExtensions.NormalizeLaneNumber(relativeEnd + offset);
            if (SlidePaths.CheckSlideValidity(candidateSegment))
                break;

            candidateSegment.RelativeEndLane = SentakkiExtensions.NormalizeLaneNumber(relativeEnd - offset);
            if (SlidePaths.CheckSlideValidity(candidateSegment))
                break;

            ++offset;
        }

        segments[SegmentIndex] = candidateSegment;

        slideBodyInfo.Segments = segments;
        beatmap.Update(slide);

        updateContextMenuItems();
    }

    private void changeEndLane(int lane)
    {
        if (segment.RelativeEndLane == lane)
            return;

        var candidateSegment = segment with { RelativeEndLane = lane };

        if (!SlidePaths.CheckSlideValidity(candidateSegment))
            return;

        var segments = slideBodyInfo.Segments.ToList();

        segments[SegmentIndex] = candidateSegment;

        slideBodyInfo.Segments = segments;
        beatmap.Update(slide);

        updateContextMenuItems();
    }

    protected override bool OnMouseDown(MouseDownEvent e)
    {
        if (e.Button != MouseButton.Middle)
            return base.OnMouseDown(e);

        if (slideBodyInfo.Segments.Count == 1)
            deleteSlide();
        else
            deleteSegment();

        return true;
    }

    private bool dragOccured;

    protected override bool OnDragStart(DragStartEvent e)
    {
        if (e.Button is not MouseButton.Left)
            return false;

        dragOccured = true;
        return true;
    }

    protected override void OnDrag(DragEvent e)
    {
        if (!IsPresent)
            return;

        var localMousePosition = ToLocalSpace(e.ScreenSpaceMousePosition);

        float angle = OriginPosition.AngleTo(localMousePosition) - 22.5f;

        int lane = (int)Math.Round(angle / 45);

        int normalisedLane = SentakkiExtensions.NormalizeLaneNumber(lane);

        // Special QOL handling to change circle slide direction based on drag direction
        if (segment.Shape is PathShape.Circle)
        {
            var previousMousePosition = ToLocalSpace(e.ScreenSpaceLastMousePosition);
            float previousAngle = OriginPosition.AngleTo(previousMousePosition) - 22.5f;

            float angleDelta = MathExtensions.AngleDelta(previousAngle, angle);

            // Only attempt mirroring the circle if the mouse angle crosses over 0
            if (Math.Abs(angle) < Math.Abs(angleDelta))
            {
                switch (angleDelta)
                {
                    case > 0 when segment.Mirrored: // Mouse is moving clockwise while slide is counter-clockwise
                    case < 0 when !segment.Mirrored: // Mouse is moving counter-clockwise while slide is clockwise
                        mirrorSegment();
                        break;
                }
            }
        }

        changeEndLane(normalisedLane);
    }

    protected override void OnMouseUp(MouseUpEvent e)
    {
        // HACK: Blueprint container will attempt to perform selection actions, jankily supress it.
        if (dragOccured)
            blueprintContainer.SuppressMouseUp();

        base.OnMouseUp(e);
    }

    protected override bool OnHover(HoverEvent e)
    {
        Colour = Color4.Orange;
        dragDot.ScaleTo(1.3f, 50);

        // We don't "handle" the hover, allowing the blueprint container to accept click events
        return false;
    }

    protected override void OnHoverLost(HoverLostEvent e)
    {
        Colour = Color4.White;
        dragDot.ScaleTo(1.0f, 100);
    }
}
