using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EdgeNotes.Interop;
using EdgeNotes.Models;

namespace EdgeNotes.Deck;

/// <summary>
/// "Note deleted · Undo" message. Shows for 10 seconds (paused while the mouse is
/// on it). Clicking Undo runs the undo action. A new message replaces the old one,
/// which makes the old change final.
/// </summary>
public partial class UndoToast : Window
{
    private static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(10);

    private readonly DispatcherTimer _timer;
    private Action? _undo;
    private DeckSide _side;

    public UndoToast()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = ShowFor };
        _timer.Tick += (_, _) => Dismiss();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMethods.MakeToolWindow(new WindowInteropHelper(this).Handle, noActivate: true);
    }

    /// <summary>Shows a message with an Undo button near the bottom corner on the deck's side.</summary>
    public void Present(string message, Action undo, DeckSide side)
    {
        _undo = undo;
        _side = side;
        MessageText.Text = message;

        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        if (!IsVisible) Show();
        UpdateLayout();
        PlaceInCorner();

        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        StartCountdown();
    }

    private void PlaceInCorner()
    {
        Rect area = SystemParameters.WorkArea;
        Left = _side == DeckSide.Left ? area.Left + 4 : area.Right - ActualWidth - 4;
        Top = area.Bottom - ActualHeight - 4;
    }

    private void StartCountdown()
    {
        _timer.Stop();
        _timer.Start();

        double fullWidth = Math.Max(0, Body.ActualWidth - Body.Padding.Left - Body.Padding.Right);
        TimeBar.BeginAnimation(WidthProperty, new DoubleAnimation(fullWidth, 0, ShowFor));
    }

    // Hovering pauses the countdown so you have time to decide; leaving restarts it.
    private void Body_MouseEnter(object sender, MouseEventArgs e)
    {
        _timer.Stop();
        TimeBar.BeginAnimation(WidthProperty, null);
        TimeBar.Width = 0;
    }

    private void Body_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_undo is not null) StartCountdown();
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        var undo = _undo;
        Dismiss();
        undo?.Invoke();
    }

    /// <summary>Fades out. After this the change can no longer be undone.</summary>
    public void Dismiss()
    {
        _timer.Stop();
        _undo = null;
        if (!IsVisible) return;

        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
        fade.Completed += (_, _) =>
        {
            if (_undo is null) Hide();   // a newer message may have arrived meanwhile
        };
        BeginAnimation(OpacityProperty, fade);
    }
}
