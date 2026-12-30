using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.ViewModels;

/// <content>LINIEN UND FLÄCHEN (#1102): drawn by tapping their points, and the card of a finished one.</content>
public sealed partial class LagekarteViewModel
{
    // Finished on this joined device and not yet back from the host: still drawn, so that nothing
    // vanishes meanwhile, and kept, so that no point has to be tapped again if it never arrives.
    private readonly List<SentSketch> _sentSketches = [];

    // Refused, and waiting until nothing else is being drawn or placed. They stay on the map too.
    private readonly List<SentSketch> _refusedSketches = [];

    // What was changed on any sketch and the host has not answered yet, in the order sent. Kept when
    // the card closes: opened again, it must not build the next change on what these replace.
    private readonly List<SketchChange> _unansweredChanges = [];

    // What the map draws for the Einsatz's sketches. Kept while none of them changed, so that an
    // unrelated change does not redraw the map.
    private List<OverlayShape> _sketchShapes = [];

    // The refused one that is open to be finished again. The answer may only have been late.
    private SentSketch? _returnedSketch;

    /// <summary>Every kind of line and area that can be drawn.</summary>
    public IReadOnlyList<SketchDefinition> SketchKinds { get; } = SketchCatalogue.All;

    /// <summary>Whether the kinds are unfolded beside the map.</summary>
    [ObservableProperty]
    private bool _isSketchesExpanded;

    /// <summary>The line or area being drawn; null while none is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDrawing))]
    [NotifyPropertyChangedFor(nameof(DrawingHint))]
    [NotifyPropertyChangedFor(nameof(DrawingDetail))]
    [NotifyPropertyChangedFor(nameof(MapShapes))]
    [NotifyCanExecuteChangedFor(nameof(FinishSketchCommand))]
    [NotifyCanExecuteChangedFor(nameof(UndoSketchPointCommand))]
    private SketchDraft? _draft;

    /// <summary>The card of the line or area last tapped; null while none is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedSketch))]
    private SketchCard? _selectedSketch;

    /// <summary>
    /// A handle on every point of the open card's line or area, to drag it by; none while something
    /// is being drawn, or in a closed Einsatz.
    /// </summary>
    public ObservableCollection<LagekarteMarker> SketchHandles { get; } = [];

    /// <summary>The name on the open card as it is being typed.</summary>
    [ObservableProperty]
    private string _sketchLabel = string.Empty;

    public bool IsDrawing => Draft is not null;

    public string? DrawingHint => Draft?.Hint;

    /// <summary>What the kind being drawn means, for a device that cannot hover over it.</summary>
    public string? DrawingDetail => Draft?.Definition.Meaning;

    public bool HasSelectedSketch => SelectedSketch is not null;

    private bool CanFinishSketch => Draft is { CanFinish: true };

    private bool CanUndoSketchPoint => Draft is { Points.Count: > 0 };

    // A name another device gave replaces the typed one; any other change leaves the typing alone.
    partial void OnSelectedSketchChanged(SketchCard? oldValue, SketchCard? newValue)
    {
        if (oldValue?.SketchId != newValue?.SketchId || oldValue?.Label != newValue?.Label)
        {
            SketchLabel = newValue?.Label ?? string.Empty;
        }

        ShowHandles(oldValue?.SketchId == newValue?.SketchId);
        ShowSketches();
    }

    partial void OnDraftChanged(SketchDraft? value)
    {
        ShowHandles(isSameSketch: true);
        ShowSketches();
    }

    // A handle that stays is only moved, and the one under the finger not even that: a change from
    // another device does not end a drag.
    private void ShowHandles(bool isSameSketch)
    {
        var points = CanEdit && !IsDrawing && SelectedSketch is { } card ? card.Points : [];
        if (isSameSketch && points.Count == SketchHandles.Count)
        {
            foreach (var (handle, point) in SketchHandles.Zip(points))
            {
                if (!ReferenceEquals(handle, _draggedMarker))
                {
                    handle.Position = point;
                }
            }

            return;
        }

        // Before its control goes, which would lose the pointer and put back a mark that is no more.
        if (_draggedMarker is { PointIndex: not null })
        {
            _draggedMarker = null;
        }

        SketchHandles.Clear();
        for (var i = 0; i < points.Count; i++)
        {
            SketchHandles.Add(LagekarteMarker.ForPoint(points[i], i, points.Count));
        }
    }

    // Stores the point where its handle was let go; null puts it back.
    private void MoveSketchPoint(int index, GeoPoint? position)
    {
        if (SelectedSketch is not { } card)
        {
            return;
        }

        if (position is not null)
        {
            ChangeSelectedSketch(card, new SketchChange(card.SketchId, Points: [.. card.Points.Select((p, i) => i == index ? position : p)]));
        }

        // Refused or abandoned: the handle goes back to where the card has the point.
        ShowHandles(isSameSketch: true);
        ShowSketches();
    }

    // A joined device gets the change only with the host's answer. The card and the map show already
    // what was asked for, so that the next change builds on it.
    private void ChangeSelectedSketch(SketchCard card, SketchChange change)
    {
        var answer = Task.CompletedTask;
        if (Run(() => answer = _session.ChangeMapSketchAsync(card.SketchId, null, change.Points, change.IsPlanned, change.IsReversed, change.HasArrows))
            && !answer.IsCompleted)
        {
            _unansweredChanges.Add(change);
            RefreshSketches();
            _ = SettleAsync(change, answer);
        }
    }

    // Taken or refused, the Einsatz has the last word from here on. Comparing its values with the
    // change instead would miss an answer that another device's change has overtaken.
    private async Task SettleAsync(SketchChange change, Task answer)
    {
        await answer;
        _unansweredChanges.Remove(change);
        RefreshSketches();
    }

    // The sketch with what this device changed on it and the host has not answered yet.
    private MapSketch AsChanged(MapSketch sketch) =>
        _unansweredChanges.Where(c => c.SketchId == sketch.Id).Aggregate(sketch, (s, change) => change.On(s));

    [RelayCommand]
    private void TogglePlanned()
    {
        if (CanEdit && SelectedSketch is { } card)
        {
            ChangeSelectedSketch(card, new SketchChange(card.SketchId, IsPlanned: !card.IsPlanned));
        }
    }

    [RelayCommand]
    private void ToggleArrows()
    {
        if (CanEdit && SelectedSketch is { } card)
        {
            ChangeSelectedSketch(card, new SketchChange(card.SketchId, HasArrows: !card.HasArrows));
        }
    }

    /// <summary>Puts the strokes on the other side of the line, or lets the arrows point the other way.</summary>
    [RelayCommand]
    private void ReverseSketch()
    {
        if (CanEdit && SelectedSketch is { } card)
        {
            ChangeSelectedSketch(card, new SketchChange(card.SketchId, IsReversed: !card.IsReversed));
        }
    }

    [RelayCommand]
    private void ToggleSketches() => IsSketchesExpanded = !IsSketchesExpanded;

    [RelayCommand]
    private void DrawSketch(SketchDefinition? kind)
    {
        if (kind is null || !CanEdit)
        {
            return;
        }

        ActionError = null;
        LeaveSketch();
        SelectedSign = null;
        SelectedWaterPoint = null;
        DropPick();
        Draft = new SketchDraft(kind, []);
    }

    private void AddSketchPoint(SketchDraft draft, GeoPoint point)
    {
        // A double tap means one corner.
        if (!draft.IsFull && !(draft.Points.Count > 0 && IsSameSpot(draft.Points[^1], point)))
        {
            Draft = draft with { Points = [.. draft.Points, point] };
        }
    }

    private bool IsSameSpot(GeoPoint a, GeoPoint b)
    {
        var (ax, ay) = WebMercator.ToWorldPixel(a, Map.Zoom);
        var (bx, by) = WebMercator.ToWorldPixel(b, Map.Zoom);
        return Math.Abs(ax - bx) < 1 && Math.Abs(ay - by) < 1;
    }

    /// <summary>Sets a point in the middle of the map, for a keyboard or a hand that cannot tap precisely.</summary>
    [RelayCommand]
    private void AddSketchPointAtCenter()
    {
        if (Draft is { } draft)
        {
            AddSketchPoint(draft, Map.Center);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUndoSketchPoint))]
    private void UndoSketchPoint()
    {
        if (Draft is { Points.Count: > 0 } draft)
        {
            Draft = draft with { Points = [.. draft.Points.SkipLast(1)] };
        }
    }

    /// <summary>
    /// Puts the drawing into the Einsatz and opens its card, to give it a name. A refused one stays
    /// on the map, so that no point has to be tapped again.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFinishSketch))]
    private void FinishSketch()
    {
        if (Draft is not { CanFinish: true } draft)
        {
            return;
        }

        var known = _session.Incident.MapSketches.Select(s => s.Id).ToHashSet();
        if (Run(() => _session.AddMapSketch(draft.Definition.Key, draft.Definition.Name, draft.Definition.IsArea, draft.Points)))
        {
            // A joined device has it only once the host answers, and then opens no card on its own.
            SelectedSketch = _session.Incident.MapSketches.Where(s => !known.Contains(s.Id)).Select(s => new SketchCard(s)).FirstOrDefault();
            if (SelectedSketch is null)
            {
                _sentSketches.Add(new SentSketch(draft, known));
            }

            _returnedSketch = null;
            Draft = null;
            OfferRefusedSketch();
        }
    }

    [RelayCommand]
    private void CancelDrawing()
    {
        _returnedSketch = null;
        Draft = null;
        OfferRefusedSketch();
    }

    private void SelectSketchAt(GeoPoint point) =>
        SelectedSketch = SketchLayer.At([.. _session.Incident.MapSketches.Select(AsChanged)], point, Map.Zoom) is { } sketch ? new SketchCard(sketch) : null;

    /// <summary>Stores the name typed on the open card.</summary>
    [RelayCommand]
    private void RenameSketch()
    {
        if (CanEdit && SelectedSketch is { } card && SketchLabel.Trim() != (card.Label ?? string.Empty))
        {
            Run(() => _session.ChangeMapSketchAsync(card.SketchId, label: SketchLabel));
        }
    }

    /// <summary>Takes the open card's line or area off the map, once confirmed as for a taktisches Zeichen.</summary>
    [RelayCommand]
    private void RemoveSketch()
    {
        if (SelectedSketch is not { } card || !CanEdit)
        {
            return;
        }

        void Remove() => Run(() => _session.RemoveMapSketch(card.SketchId));
        if (_requestConfirm is null)
        {
            Remove();
            return;
        }

        _requestConfirm("Von der Karte nehmen?", $"„{card.Title}“ wird von der Lagekarte genommen. Fortfahren?", Remove);
    }

    [RelayCommand]
    private void CloseSketch() => LeaveSketch();

    // A tap on the map takes no focus from the name's field, so leaving the card stores what was typed.
    private void LeaveSketch()
    {
        RenameSketch();
        SelectedSketch = null;
    }

    // The refusal does not say what was refused, so every drawing still on its way is offered again.
    // One that arrives after all is withdrawn.
    private void BringBackSentSketch()
    {
        _refusedSketches.AddRange(_sentSketches);
        _sentSketches.Clear();
        OfferRefusedSketch();
    }

    private void OfferRefusedSketch()
    {
        if (_refusedSketches.Count == 0 || IsDrawing || IsPlacing || IsChoosingBereitstellung || _awaitedBereitstellung is not null)
        {
            return;
        }

        _returnedSketch = _refusedSketches[0];
        _refusedSketches.RemoveAt(0);
        Draft = _returnedSketch.Draft;
    }

    private void SettleSentSketches(IReadOnlyList<MapSketch> sketches)
    {
        bool HasArrived(SentSketch sent) => sketches.Any(s =>
            !sent.Known.Contains(s.Id) && s.Key == sent.Draft.Definition.Key && s.Points.SequenceEqual(sent.Draft.Points));

        if (_sentSketches.RemoveAll(HasArrived) + _refusedSketches.RemoveAll(HasArrived) > 0)
        {
            OnPropertyChanged(nameof(MapShapes));
        }

        if (_returnedSketch is { } returned && HasArrived(returned))
        {
            _returnedSketch = null;
            if (ReferenceEquals(Draft, returned.Draft))
            {
                Draft = null;
            }
        }
    }

    private void RefreshSketches()
    {
        var sketches = _session.Incident.MapSketches;
        SettleSentSketches(sketches);

        // The open card follows its sketch, and closes when another device took it off.
        if (SelectedSketch is { } card)
        {
            SelectedSketch = sketches.FirstOrDefault(s => s.Id == card.SketchId) is { } sketch ? new SketchCard(AsChanged(sketch)) : null;
        }

        ShowSketches();
    }

    // The open one as its card has it, with a point still under the finger where the finger is.
    private void ShowSketches()
    {
        var card = SelectedSketch;
        var shapes = _session.Incident.MapSketches
            .Select(s => s.Id == card?.SketchId ? card.Shape(HandledPoints(card)) : SketchLayer.Shape(AsChanged(s)))
            .ToList();
        if (!shapes.SequenceEqual(_sketchShapes, SketchLayer.SameLook))
        {
            _sketchShapes = shapes;
            OnPropertyChanged(nameof(MapShapes));
        }
    }

    private IReadOnlyList<GeoPoint> HandledPoints(SketchCard card) =>
        SketchHandles.Count == card.Points.Count ? [.. SketchHandles.Select(h => h.Position)] : card.Points;

    /// <summary>A drawing on its way to the host, and the sketches there were before it: none of those is the answer.</summary>
    private sealed record SentSketch(SketchDraft Draft, IReadOnlySet<Guid> Known);
}
