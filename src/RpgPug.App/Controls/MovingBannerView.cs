using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using RpgPug.Core.Build;

namespace RpgPug.App.Controls;

/// <summary>
/// The HOME Menu's top screen with a moving banner: the picture on a card, seen through the HOME Menu's banner camera
/// and moved by the template's own keyframes, so it moves as it will on the 3DS. Size it 400 × 240 for actual size.
/// </summary>
public sealed class MovingBannerView : ContentControl
{
    // HOME Menu banner camera: at (0, 1, 44.786) with a 30° vertical field of view on a 400 × 240 screen.
    private const double CameraY = 1, CameraZ = 44.786, VerticalFov = 30, Aspect = 400.0 / 240;
    private const double Thickness = 0.5;

    public static readonly DependencyProperty PictureProperty = DependencyProperty.Register(
        nameof(Picture), typeof(ImageSource), typeof(MovingBannerView),
        new PropertyMetadata(null, (d, _) => ((MovingBannerView)d).UpdatePicture()));

    public static readonly DependencyProperty AnimationProperty = DependencyProperty.Register(
        nameof(Animation), typeof(BannerTemplate), typeof(MovingBannerView),
        new PropertyMetadata(null, (d, _) => ((MovingBannerView)d).UpdateRunning()));

    public ImageSource? Picture { get => (ImageSource?)GetValue(PictureProperty); set => SetValue(PictureProperty, value); }

    /// <summary>The moving-banner template whose animation to play. Idle when null.</summary>
    public BannerTemplate? Animation { get => (BannerTemplate?)GetValue(AnimationProperty); set => SetValue(AnimationProperty, value); }

    private readonly DiffuseMaterial _picture = new();
    private readonly AxisAngleRotation3D _pitch = new(new Vector3D(1, 0, 0), 0);
    private readonly AxisAngleRotation3D _yaw = new(new Vector3D(0, 1, 0), 0);
    private readonly TranslateTransform3D _rise = new(0, CameraY, 0);
    private TimeSpan? _start;
    private bool _hooked;

    public MovingBannerView()
    {
        // WPF's field of view is horizontal.
        double horizontalFov = 2 * Math.Atan(Math.Tan(VerticalFov * Math.PI / 360) * Aspect) * 180 / Math.PI;
        var camera = new PerspectiveCamera(new Point3D(0, CameraY, CameraZ), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), horizontalFov)
        {
            NearPlaneDistance = 1,
            FarPlaneDistance = 1000,
        };

        // Same card as tools/banner/make_templates.py: the front is shrunk so it covers exactly 256 × 128 pixels at rest.
        double k = (CameraZ - Thickness / 2) / CameraZ;
        double w = 12.8 * k, h = 6.4 * k, d = Thickness / 2;
        var front = Quad(new(-w, h, d), new(-w, -h, d), new(w, -h, d), new(w, h, d));
        var back = Quad(new(w, h, -d), new(w, -h, -d), new(-w, -h, -d), new(-w, h, -d));   // U flipped: reads right from behind
        var rim = new MeshGeometry3D();
        foreach (var q in new[]
                 {
                     Quad(new(-w, h, -d), new(-w, h, d), new(w, h, d), new(w, h, -d)),
                     Quad(new(-w, -h, d), new(-w, -h, -d), new(w, -h, -d), new(w, -h, d)),
                     Quad(new(-w, h, -d), new(-w, -h, -d), new(-w, -h, d), new(-w, h, d)),
                     Quad(new(w, h, d), new(w, -h, d), new(w, -h, -d), new(w, h, -d)),
                 })
            Append(rim, q);
        var picture = new MeshGeometry3D();
        Append(picture, front);
        Append(picture, back);

        var rimMaterial = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(43, 48, 59)));
        var transform = new Transform3DGroup();
        transform.Children.Add(new RotateTransform3D(_pitch));
        transform.Children.Add(new RotateTransform3D(_yaw));
        transform.Children.Add(_rise);

        var card = new Model3DGroup { Transform = transform };
        card.Children.Add(new GeometryModel3D(picture, _picture));
        card.Children.Add(new GeometryModel3D(rim, rimMaterial));

        var scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Colors.White));   // unlit: the picture keeps its own colours
        scene.Children.Add(card);

        var viewport = new Viewport3D { Camera = camera, ClipToBounds = true };
        viewport.Children.Add(new ModelVisual3D { Content = scene });
        RenderOptions.SetEdgeMode(viewport, EdgeMode.Unspecified);
        Content = viewport;

        Loaded += (_, _) => UpdateRunning();
        Unloaded += (_, _) => Unhook();
        IsVisibleChanged += (_, _) => UpdateRunning();
    }

    private void UpdatePicture() =>
        _picture.Brush = Picture is null ? Brushes.Black : new ImageBrush(Picture);

    private void UpdateRunning()
    {
        if (Animation is not null && IsVisible && IsLoaded)
        {
            if (_hooked) return;
            _start = null;
            CompositionTarget.Rendering += OnRendering;
            _hooked = true;
        }
        else
        {
            Unhook();
        }
    }

    private void Unhook()
    {
        if (!_hooked) return;
        CompositionTarget.Rendering -= OnRendering;
        _hooked = false;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (Animation is not { } template || e is not RenderingEventArgs args) return;
        _start ??= args.RenderingTime;
        double frame = (args.RenderingTime - _start.Value).TotalSeconds * template.Fps;
        var key = template.Sample(frame);
        _pitch.Angle = key.Pitch * 180 / Math.PI;
        _yaw.Angle = key.Yaw * 180 / Math.PI;
        _rise.OffsetY = CameraY + key.Rise;
    }

    private static MeshGeometry3D Quad(Point3D a, Point3D b, Point3D c, Point3D d) => new()
    {
        Positions = [a, b, c, d],
        TextureCoordinates = [new(0, 0), new(0, 1), new(1, 1), new(1, 0)],
        TriangleIndices = [0, 1, 2, 0, 2, 3],
    };

    private static void Append(MeshGeometry3D into, MeshGeometry3D quad)
    {
        int b = into.Positions.Count;
        foreach (var p in quad.Positions) into.Positions.Add(p);
        foreach (var t in quad.TextureCoordinates) into.TextureCoordinates.Add(t);
        foreach (int i in quad.TriangleIndices) into.TriangleIndices.Add(b + i);
    }
}
