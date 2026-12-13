using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Telestrip.Core;
using Telestrip.Native;

namespace Telestrip;

/// <summary>
/// Follows the PowerPoint that is already open: its speaker notes become the script (one section
/// per slide) and the strip jumps with the slide on show, or the slide selected while editing.
/// Read-only: never starts PowerPoint, never changes a deck.
/// </summary>
public sealed class PowerPointWatcher : IDisposable
{
    private const int MsoPlaceholder = 14;
    private const int PpPlaceholderBody = 2;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly List<object> _held = new();   // COM objects touched this tick, released at its end
    private string? _deckKey;
    private string _currentNotes = "";
    private int _slide = -1;
    private bool _sawPowerPoint;

    /// <summary>The deck's notes, freshly read: on open, on switching decks, or after notes were edited.</summary>
    public event Action<Script, IReadOnlyList<ScriptSection>>? DeckLoaded;
    /// <summary>Zero-based slide now showing (or selected while editing).</summary>
    public event Action<int>? SlideChanged;

    public PowerPointWatcher() => _timer.Tick += (_, _) => Tick();

    public bool IsRunning => _timer.IsEnabled;
    public void Start() { _deckKey = null; _slide = -1; _timer.Start(); Tick(); }
    public void Stop() { _timer.Stop(); Release(); }

    private void Tick()
    {
        try
        {
            object? app = Hold(Com.Running("PowerPoint.Application"));
            if (app is null)
            {
                if (_sawPowerPoint) { _sawPowerPoint = false; GC.Collect(); }   // let a closed PowerPoint really exit
                return;
            }
            _sawPowerPoint = true;
            if (!TryCurrent(app, out dynamic pres, out int slideIndex)) return;

            string name = pres.FullName;
            int count = pres.Slides.Count;
            var key = $"{name}|{count}";
            string notesNow = Notes(pres, slideIndex);
            if (key != _deckKey || notesNow != _currentNotes)
            {
                _deckKey = key;
                var sections = new List<ScriptSection>();
                for (var i = 1; i <= count; i++) sections.Add(new ScriptSection($"Slide {i}", Notes(pres, i)));
                _currentNotes = notesNow;
                _slide = -1;
                DeckLoaded?.Invoke(Script.FromSections(sections).From(Path.GetFileName(name)), sections);
            }
            if (slideIndex - 1 != _slide)
            {
                _slide = slideIndex - 1;
                _currentNotes = notesNow;
                SlideChanged?.Invoke(_slide);
            }
        }
        catch (COMException) { /* PowerPoint busy (a dialog open, mid-save): try again next tick */ }
        catch (InvalidCastException) { }
        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        finally { Release(); }
    }

    /// <summary>The slide show if one is running, otherwise the slide selected in the active editing window.</summary>
    private bool TryCurrent(object appObject, out dynamic pres, out int slideIndex)
    {
        dynamic app = appObject;
        pres = null!;
        slideIndex = 0;
        dynamic shows = Hold(app.SlideShowWindows);
        if (shows.Count > 0)
        {
            dynamic show = Hold(shows.Item(1));
            dynamic view = Hold(show.View);
            try { slideIndex = Hold(view.Slide).SlideIndex; }
            catch (COMException) { return false; }          // black "end of show" screen has no slide
            pres = Hold(show.Presentation);
            return true;
        }
        dynamic windows = Hold(app.Windows);
        if (windows.Count == 0) return false;
        dynamic window = Hold(app.ActiveWindow);
        try { slideIndex = Hold(Hold(window.View).Slide).SlideIndex; }
        catch (COMException) { return false; }              // e.g. notes master or nothing selected
        pres = Hold(window.Presentation);
        return true;
    }

    /// <summary>Text of a slide's notes placeholder; PowerPoint uses \r between paragraphs and \v for line breaks.</summary>
    private string Notes(dynamic pres, int slideIndex)
    {
        dynamic slide = Hold(Hold(pres.Slides).Item(slideIndex));
        dynamic shapes = Hold(Hold(slide.NotesPage).Shapes);
        int n = shapes.Count;
        for (var j = 1; j <= n; j++)
        {
            dynamic shape = Hold(shapes.Item(j));
            if ((int)shape.Type != MsoPlaceholder) continue;
            if ((int)Hold(shape.PlaceholderFormat).Type != PpPlaceholderBody) continue;
            if ((int)shape.HasTextFrame == 0) return "";
            string text = Hold(Hold(shape.TextFrame).TextRange).Text;
            return text.Replace('\v', ' ').Replace("\r", "\n\n").Trim();
        }
        return "";
    }

    private dynamic Hold(object? com)
    {
        if (com is not null && Marshal.IsComObject(com)) _held.Add(com);
        return com!;
    }

    private void Release()
    {
        for (var i = _held.Count - 1; i >= 0; i--)
        {
            try { Marshal.ReleaseComObject(_held[i]); } catch { /* already gone */ }
        }
        _held.Clear();
    }

    public void Dispose() => Stop();
}
