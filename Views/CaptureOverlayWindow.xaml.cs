using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using CypherOverlay.Native;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfPoint = System.Windows.Point;

namespace CypherOverlay.Views;

public partial class CaptureOverlayWindow : Window
{
    private WpfPoint _startPoint;
    private bool _isDragging;

    public Rectangle? SelectedScreenRegion { get; private set; }

    public CaptureOverlayWindow()
    {
        InitializeComponent();

        // Apply WDA_EXCLUDEFROMCAPTURE as soon as HWND is created, before first frame renders
        SourceInitialized += (_, _) =>
        {
            var helper = new WindowInteropHelper(this);
            Win32Interop.SetWindowDisplayAffinity(helper.Handle, Win32Interop.WDA_EXCLUDEFROMCAPTURE);
        };

        // Span across all connected monitors using WinForms VirtualScreen bounds (converted after Loaded)
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        Win32Interop.SetWindowDisplayAffinity(helper.Handle, Win32Interop.WDA_EXCLUDEFROMCAPTURE);

        var vs = SystemInformation.VirtualScreen;
        var source = PresentationSource.FromVisual(this);
        double scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        Left = vs.Left / scaleX;
        Top = vs.Top / scaleY;
        Width = vs.Width / scaleX;
        Height = vs.Height / scaleY;

        Activate();
        Focus();
    }

    private void Window_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SelectedScreenRegion = null;
            DialogResult = false;
            Close();
        }
    }

    private void Window_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        SelectedScreenRegion = null;
        DialogResult = false;
        Close();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _startPoint = e.GetPosition(OverlayCanvas);
        _isDragging = true;
        SelectionRect.Visibility = Visibility.Visible;
        SizeBadge.Visibility = Visibility.Visible;
        UpdateSelection(_startPoint);
        CaptureMouse();
    }

    private void Window_MouseMove(object sender, WpfMouseEventArgs e)
    {
        if (!_isDragging)
            return;

        UpdateSelection(e.GetPosition(OverlayCanvas));
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        ReleaseMouseCapture();

        var endPoint = e.GetPosition(OverlayCanvas);
        var topLeft = PointToScreen(new WpfPoint(
            Math.Min(_startPoint.X, endPoint.X),
            Math.Min(_startPoint.Y, endPoint.Y)));
        var bottomRight = PointToScreen(new WpfPoint(
            Math.Max(_startPoint.X, endPoint.X),
            Math.Max(_startPoint.Y, endPoint.Y)));

        int width = (int)Math.Round(bottomRight.X - topLeft.X);
        int height = (int)Math.Round(bottomRight.Y - topLeft.Y);

        if (width >= 10 && height >= 10)
        {
            SelectedScreenRegion = new Rectangle(
                (int)Math.Round(topLeft.X),
                (int)Math.Round(topLeft.Y),
                width,
                height);
            DialogResult = true;
        }
        else
        {
            SelectedScreenRegion = null;
            DialogResult = false;
        }

        Close();
    }

    private void UpdateSelection(WpfPoint current)
    {
        double x = Math.Min(_startPoint.X, current.X);
        double y = Math.Min(_startPoint.Y, current.Y);
        double w = Math.Abs(current.X - _startPoint.X);
        double h = Math.Abs(current.Y - _startPoint.Y);

        Canvas.SetLeft(SelectionRect, x);
        Canvas.SetTop(SelectionRect, y);
        SelectionRect.Width = w;
        SelectionRect.Height = h;

        SizeText.Text = $"{(int)w} × {(int)h}";
        Canvas.SetLeft(SizeBadge, x);
        Canvas.SetTop(SizeBadge, Math.Max(4, y - 24));
    }
}
