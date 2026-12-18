using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LadybugGame;

/// <summary>Векторная божья коровка (вид сверху), смотрит вверх (−Y) при угле 0.</summary>
public sealed class LadybugVisual
{
    private readonly RotateTransform _rotate = new();
    private readonly TranslateTransform _translate = new();
    private readonly List<RotateTransform> _legRotations = new();
    private readonly List<int> _legGroup = new();

    public Canvas Root { get; } = new() { IsHitTestVisible = false };

    public LadybugVisual()
    {
        var group = new TransformGroup();
        group.Children.Add(_rotate);
        group.Children.Add(_translate);
        Root.RenderTransform = group;

        // Тень
        Add(new Ellipse
        {
            Width = 34, Height = 40,
            Fill = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)),
        }, -14, -16);

        // Лапки: по три с каждой стороны, две группы «треножника» шагают поочерёдно.
        double[] legY = { -6, 3, 11 };
        double[] legBend = { -7, 0, 7 };
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 3; i++)
            {
                double ax = side * 9, ay = legY[i];
                var leg = new Polyline
                {
                    Points = new PointCollection
                    {
                        new(ax, ay),
                        new(ax + side * 9, ay + legBend[i] * 0.4),
                        new(ax + side * 14, ay + legBend[i]),
                    },
                    Stroke = Brushes.Black,
                    StrokeThickness = 2,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                };
                var rot = new RotateTransform(0, ax, ay);
                leg.RenderTransform = rot;
                _legRotations.Add(rot);
                _legGroup.Add((i + (side > 0 ? 1 : 0)) % 2);
                Root.Children.Add(leg);
            }
        }

        // Усики
        for (int side = -1; side <= 1; side += 2)
        {
            var fig = new PathFigure { StartPoint = new Point(side * 3, -25) };
            fig.Segments.Add(new QuadraticBezierSegment(new Point(side * 6, -33), new Point(side * 11, -34), true));
            var path = new Path
            {
                Data = new PathGeometry(new[] { fig }),
                Stroke = Brushes.Black,
                StrokeThickness = 1.5,
                StrokeEndLineCap = PenLineCap.Round,
            };
            Root.Children.Add(path);
            Add(new Ellipse { Width = 4, Height = 4, Fill = Brushes.Black }, side * 11 - 2, -36);
        }

        // Голова
        Add(new Ellipse { Width = 18, Height = 13, Fill = new SolidColorBrush(Color.FromRgb(25, 25, 25)) }, -9, -27);
        Add(new Ellipse { Width = 4, Height = 4, Fill = Brushes.White }, -6, -25);
        Add(new Ellipse { Width = 4, Height = 4, Fill = Brushes.White }, 2, -25);

        // Переднеспинка с белыми пятнами
        Add(new Ellipse { Width = 24, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(15, 15, 15)) }, -12, -20);
        Add(new Ellipse { Width = 5, Height = 4, Fill = new SolidColorBrush(Color.FromRgb(240, 240, 230)) }, -10, -17);
        Add(new Ellipse { Width = 5, Height = 4, Fill = new SolidColorBrush(Color.FromRgb(240, 240, 230)) }, 5, -17);

        // Надкрылья
        var shell = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.35, 0.3),
            Center = new Point(0.45, 0.4),
            RadiusX = 0.7,
            RadiusY = 0.7,
        };
        shell.GradientStops.Add(new GradientStop(Color.FromRgb(255, 90, 70), 0));
        shell.GradientStops.Add(new GradientStop(Color.FromRgb(215, 25, 20), 0.6));
        shell.GradientStops.Add(new GradientStop(Color.FromRgb(140, 10, 10), 1));
        Add(new Ellipse
        {
            Width = 32, Height = 36,
            Fill = shell,
            Stroke = new SolidColorBrush(Color.FromRgb(70, 0, 0)),
            StrokeThickness = 1,
        }, -16, -14);

        // Шов между надкрыльями
        Root.Children.Add(new Line
        {
            X1 = 0, Y1 = -13, X2 = 0, Y2 = 21,
            Stroke = new SolidColorBrush(Color.FromRgb(30, 0, 0)),
            StrokeThickness = 1.5,
        });

        // Пятна
        var spot = new SolidColorBrush(Color.FromRgb(20, 15, 15));
        (double x, double y, double r)[] spots =
        {
            (-7, -4, 4.5), (7, -4, 4.5),
            (-10, 7, 4), (10, 7, 4),
            (-5, 15, 3), (5, 15, 3),
            (0, -11, 3.5),
        };
        foreach (var (x, y, r) in spots)
            Add(new Ellipse { Width = r * 2, Height = r * 2, Fill = spot }, x - r, y - r);

        // Блик
        Add(new Ellipse
        {
            Width = 9, Height = 5,
            Fill = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)),
            RenderTransform = new RotateTransform(-35, 4.5, 2.5),
        }, -11, -8);
    }

    public void Update(double x, double y, double angle, double walkPhase, bool moving)
    {
        _translate.X = x;
        _translate.Y = y;
        _rotate.Angle = angle;

        for (int i = 0; i < _legRotations.Count; i++)
        {
            double sign = _legGroup[i] == 0 ? 1 : -1;
            _legRotations[i].Angle = moving ? Math.Sin(walkPhase) * 22 * sign : 0;
        }
    }

    private void Add(UIElement e, double left, double top)
    {
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        Root.Children.Add(e);
    }
}

/// <summary>Векторный муравей (вид сверху), смотрит вверх (−Y) при угле 0.</summary>
public sealed class AntVisual
{
    private readonly RotateTransform _rotate = new();
    private readonly TranslateTransform _translate = new();
    private readonly List<(RotateTransform rot, double sign)> _legs = new();

    public Canvas Root { get; } = new() { IsHitTestVisible = false };

    public AntVisual()
    {
        var group = new TransformGroup();
        group.Children.Add(new ScaleTransform(1.3, 1.3));
        group.Children.Add(_rotate);
        group.Children.Add(_translate);
        Root.RenderTransform = group;

        var body = Art.Frozen(Color.FromRgb(45, 25, 15));
        var legBrush = Art.Frozen(Color.FromRgb(30, 15, 8));

        // Тень
        AddEllipse(14, 30, Art.Frozen(Color.FromArgb(55, 0, 0, 0)), -5, -12);

        // Лапки: три пары от груди
        double[] legY = { -4, -1, 2 };
        double[] legEnd = { -10, 0, 10 };
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 3; i++)
            {
                double ax = side * 2, ay = legY[i];
                var leg = new Polyline
                {
                    Points = new PointCollection
                    {
                        new(ax, ay),
                        new(ax + side * 6, ay + legEnd[i] * 0.3 - 2),
                        new(ax + side * 10, ay + legEnd[i]),
                    },
                    Stroke = legBrush,
                    StrokeThickness = 1.4,
                    StrokeLineJoin = PenLineJoin.Round,
                };
                var rot = new RotateTransform(0, ax, ay);
                leg.RenderTransform = rot;
                _legs.Add((rot, ((i + (side > 0 ? 1 : 0)) % 2) == 0 ? 1 : -1));
                Root.Children.Add(leg);
            }
        }

        // Усики
        for (int side = -1; side <= 1; side += 2)
        {
            Root.Children.Add(new Polyline
            {
                Points = new PointCollection { new(side * 1.5, -13), new(side * 4, -18), new(side * 7, -21) },
                Stroke = legBrush,
                StrokeThickness = 1.1,
            });
        }

        // Брюшко, грудь, голова
        var abdomen = new RadialGradientBrush(Color.FromRgb(110, 60, 35), Color.FromRgb(40, 20, 10))
        {
            GradientOrigin = new Point(0.35, 0.3),
        };
        abdomen.Freeze();
        AddEllipse(11, 14, abdomen, -5.5, 3);
        AddEllipse(6, 9, body, -3, -5);
        AddEllipse(9, 8, body, -4.5, -14);

        // Жвалы
        Root.Children.Add(new Polyline
        {
            Points = new PointCollection { new(-2.5, -13.5), new(-1, -16.5) },
            Stroke = legBrush,
            StrokeThickness = 1.2,
        });
        Root.Children.Add(new Polyline
        {
            Points = new PointCollection { new(2.5, -13.5), new(1, -16.5) },
            Stroke = legBrush,
            StrokeThickness = 1.2,
        });

        // Блик на брюшке
        AddEllipse(4, 3, Art.Frozen(Color.FromArgb(90, 255, 255, 255)), -3, 6);
    }

    public void Update(double x, double y, double angle, double walkPhase)
    {
        _translate.X = x;
        _translate.Y = y;
        _rotate.Angle = angle;
        foreach (var (rot, sign) in _legs)
            rot.Angle = Math.Sin(walkPhase) * 25 * sign;
    }

    private void AddEllipse(double w, double h, Brush fill, double left, double top)
    {
        var e = new Ellipse { Width = w, Height = h, Fill = fill };
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        Root.Children.Add(e);
    }
}

/// <summary>Фабрика визуальных элементов: трава, фон экрана.</summary>
public static class Art
{
    private static readonly SolidColorBrush[] BladeBrushes =
    {
        Frozen(Color.FromRgb(60, 150, 40)),
        Frozen(Color.FromRgb(80, 175, 50)),
        Frozen(Color.FromRgb(45, 125, 35)),
        Frozen(Color.FromRgb(105, 190, 60)),
    };

    /// <summary>
    /// Распылитель от муравьёв; точка (0,0) — основание баллона. Возвращает и ореол, чтобы его можно было пульсировать.
    /// Габариты должны укладываться в <see cref="World.SprayBounds"/>.
    /// </summary>
    public static (Canvas visual, Ellipse halo) CreateSpray()
    {
        var c = new Canvas { IsHitTestVisible = false };

        // Пульсирующий ореол, чтобы редкую находку было видно издалека.
        var haloBrush = new RadialGradientBrush(Color.FromArgb(170, 255, 250, 170), Color.FromArgb(0, 255, 250, 170));
        haloBrush.Freeze();
        var halo = new Ellipse { Width = 44, Height = 44, Fill = haloBrush };
        Canvas.SetLeft(halo, -22);
        Canvas.SetTop(halo, -40);
        c.Children.Add(halo);

        // Тень
        var shadow = new Ellipse { Width = 22, Height = 8, Fill = Frozen(Color.FromArgb(70, 0, 0, 0)) };
        Canvas.SetLeft(shadow, -11);
        Canvas.SetTop(shadow, -4);
        c.Children.Add(shadow);

        // Баллон с металлическим отливом
        var body = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        body.GradientStops.Add(new GradientStop(Color.FromRgb(20, 90, 170), 0));
        body.GradientStops.Add(new GradientStop(Color.FromRgb(90, 170, 240), 0.35));
        body.GradientStops.Add(new GradientStop(Color.FromRgb(15, 70, 140), 1));
        body.Freeze();
        var can = new Rectangle
        {
            Width = 16, Height = 26, RadiusX = 3, RadiusY = 3,
            Fill = body,
            Stroke = Frozen(Color.FromRgb(10, 40, 80)),
            StrokeThickness = 1,
        };
        Canvas.SetLeft(can, -8);
        Canvas.SetTop(can, -28);
        c.Children.Add(can);

        // Плечики и колпачок с распылителем
        var shoulder = new Ellipse { Width = 16, Height = 6, Fill = Frozen(Color.FromRgb(200, 205, 215)) };
        Canvas.SetLeft(shoulder, -8);
        Canvas.SetTop(shoulder, -31);
        c.Children.Add(shoulder);
        var cap = new Rectangle
        {
            Width = 9, Height = 6, RadiusX = 1.5, RadiusY = 1.5,
            Fill = Frozen(Color.FromRgb(220, 40, 40)),
            Stroke = Frozen(Color.FromRgb(120, 10, 10)),
            StrokeThickness = 0.8,
        };
        Canvas.SetLeft(cap, -4.5);
        Canvas.SetTop(cap, -36);
        c.Children.Add(cap);
        var nozzle = new Rectangle { Width = 4, Height = 2.5, Fill = Frozen(Color.FromRgb(60, 60, 60)) };
        Canvas.SetLeft(nozzle, 4.5);
        Canvas.SetTop(nozzle, -35);
        c.Children.Add(nozzle);

        // Облачко распыления
        foreach (var (mx, my, mr) in new[] { (11.0, -36.0, 2.2), (14.5, -38.5, 1.7), (15.0, -34.0, 1.5), (18.0, -37.0, 1.2) })
        {
            var mist = new Ellipse { Width = mr * 2, Height = mr * 2, Fill = Frozen(Color.FromArgb(200, 235, 245, 255)) };
            Canvas.SetLeft(mist, mx - mr);
            Canvas.SetTop(mist, my - mr);
            c.Children.Add(mist);
        }

        // Этикетка: перечёркнутый муравей
        var label = new Ellipse { Width = 12, Height = 12, Fill = Brushes.White };
        Canvas.SetLeft(label, -6);
        Canvas.SetTop(label, -21);
        c.Children.Add(label);
        var antBrush = Frozen(Color.FromRgb(40, 20, 10));
        foreach (var (ax, ay, ar) in new[] { (0.0, -18.5, 1.6), (0.0, -15.5, 1.2), (0.0, -12.5, 2.0) })
        {
            var seg = new Ellipse { Width = ar * 2, Height = ar * 2, Fill = antBrush };
            Canvas.SetLeft(seg, ax - ar);
            Canvas.SetTop(seg, ay - ar);
            c.Children.Add(seg);
        }
        var ban = new Ellipse { Width = 12, Height = 12, Stroke = Frozen(Color.FromRgb(220, 30, 30)), StrokeThickness = 1.6 };
        Canvas.SetLeft(ban, -6);
        Canvas.SetTop(ban, -21);
        c.Children.Add(ban);
        c.Children.Add(new Line
        {
            X1 = -4, Y1 = -19, X2 = 4, Y2 = -11,
            Stroke = Frozen(Color.FromRgb(220, 30, 30)),
            StrokeThickness = 1.6,
        });

        return (c, halo);
    }

    /// <summary>Пучок травы; точка (0,0) — основание, вокруг неё он и покачивается.</summary>
    public static Canvas CreateGrass(GrassItem g, Random rnd)
    {
        var c = new Canvas { IsHitTestVisible = false };

        // Тень у основания
        var shadow = new Ellipse
        {
            Width = g.Kind == 1 ? 30 : 24,
            Height = 9,
            Fill = Frozen(Color.FromArgb(55, 0, 0, 0)),
        };
        Canvas.SetLeft(shadow, -shadow.Width / 2);
        Canvas.SetTop(shadow, -4);
        c.Children.Add(shadow);

        if (g.Kind == 2)
        {
            AddClover(c, rnd);
            return c;
        }

        int blades = g.Kind == 0 ? rnd.Next(5, 8) : rnd.Next(8, 12);
        double maxH = g.Kind == 0 ? 22 : 38;
        for (int i = 0; i < blades; i++)
        {
            double bx = (rnd.NextDouble() - 0.5) * (g.Kind == 0 ? 12 : 18);
            double h = maxH * (0.6 + rnd.NextDouble() * 0.4);
            double lean = (rnd.NextDouble() - 0.5) * (g.Kind == 0 ? 16 : 26) + bx * 0.6;
            double w = g.Kind == 0 ? 2.2 : 2.8;
            c.Children.Add(Blade(bx, h, lean, w, BladeBrushes[rnd.Next(BladeBrushes.Length)]));
        }

        if (g.Kind == 1)
        {
            // Метёлки на высокой траве
            for (int i = 0; i < 2; i++)
            {
                var seed = new Ellipse { Width = 4, Height = 7, Fill = Frozen(Color.FromRgb(200, 190, 110)) };
                Canvas.SetLeft(seed, (rnd.NextDouble() - 0.5) * 20 - 2);
                Canvas.SetTop(seed, -maxH - 2 + rnd.NextDouble() * 6);
                c.Children.Add(seed);
            }
        }

        return c;
    }

    private static Path Blade(double bx, double h, double lean, double w, Brush fill)
    {
        var tip = new Point(bx + lean, -h);
        var fig = new PathFigure { StartPoint = new Point(bx - w, 0), IsClosed = true };
        fig.Segments.Add(new QuadraticBezierSegment(new Point(bx - w * 0.5 + lean * 0.2, -h * 0.6), tip, true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(bx + w * 0.5 + lean * 0.2, -h * 0.6), new Point(bx + w, 0), true));
        return new Path
        {
            Data = new PathGeometry(new[] { fig }),
            Fill = fill,
            Stroke = Frozen(Color.FromArgb(90, 20, 70, 10)),
            StrokeThickness = 0.6,
        };
    }

    private static void AddClover(Canvas c, Random rnd)
    {
        var leaf = Frozen(Color.FromRgb(50, 160, 70));
        var leafLight = Frozen(Color.FromRgb(150, 220, 150));
        double baseAngle = rnd.NextDouble() * 360;

        c.Children.Add(new Line
        {
            X1 = 0, Y1 = 0, X2 = 0, Y2 = -10,
            Stroke = Frozen(Color.FromRgb(40, 120, 40)),
            StrokeThickness = 2,
        });

        for (int i = 0; i < 3; i++)
        {
            double a = (baseAngle + i * 120) * Math.PI / 180;
            double cx = Math.Cos(a) * 8, cy = -12 + Math.Sin(a) * 8;
            var e = new Ellipse
            {
                Width = 15, Height = 15,
                Fill = leaf,
                Stroke = Frozen(Color.FromRgb(30, 110, 45)),
                StrokeThickness = 1,
            };
            Canvas.SetLeft(e, cx - 7.5);
            Canvas.SetTop(e, cy - 7.5);
            c.Children.Add(e);

            var mark = new Ellipse { Width = 6, Height = 3, Fill = leafLight, Opacity = 0.7 };
            Canvas.SetLeft(mark, cx - 3);
            Canvas.SetTop(mark, cy - 1.5);
            c.Children.Add(mark);
        }

        // Цветок клевера
        var flower = new Ellipse { Width = 8, Height = 8, Fill = Frozen(Color.FromRgb(240, 170, 210)) };
        Canvas.SetLeft(flower, -4);
        Canvas.SetTop(flower, -16);
        c.Children.Add(flower);
    }

    /// <summary>Строит фон экрана. Декорации зависят только от зерна экрана, поэтому при возврате экран выглядит так же.</summary>
    public static void BuildBackground(Canvas bg, MapScreen screen, bool openL, bool openR, bool openU, bool openD)
    {
        bg.Children.Clear();
        var rnd = new Random(screen.Seed);
        double W = World.ScreenW, H = World.ScreenH;

        var baseColor = Color.FromRgb(
            (byte)rnd.Next(95, 125),
            (byte)rnd.Next(155, 185),
            (byte)rnd.Next(60, 85));
        bg.Children.Add(new Rectangle { Width = W, Height = H, Fill = Frozen(baseColor) });

        // Пятна земли и светлые проплешины
        for (int i = 0; i < 7; i++)
        {
            bool dirt = rnd.NextDouble() < 0.5;
            var e = new Ellipse
            {
                Width = rnd.Next(80, 220),
                Height = rnd.Next(50, 140),
                Fill = Frozen(dirt ? Color.FromArgb(50, 120, 85, 40) : Color.FromArgb(40, 200, 230, 120)),
            };
            Canvas.SetLeft(e, rnd.NextDouble() * W - 60);
            Canvas.SetTop(e, rnd.NextDouble() * H - 40);
            bg.Children.Add(e);
        }

        // Мелкая текстура травы
        var tex = new GeometryGroup();
        for (int i = 0; i < 260; i++)
        {
            double x = rnd.NextDouble() * W, y = rnd.NextDouble() * H;
            tex.Children.Add(new LineGeometry(new Point(x, y), new Point(x + rnd.Next(-3, 4), y - rnd.Next(3, 7))));
        }
        bg.Children.Add(new Path
        {
            Data = tex,
            Stroke = Frozen(Color.FromArgb(70, 40, 100, 30)),
            StrokeThickness = 1.2,
        });

        // Цветочки (декор, не собираются)
        Color[] petals = { Colors.White, Color.FromRgb(255, 230, 90), Color.FromRgb(180, 160, 255), Color.FromRgb(255, 170, 190) };
        for (int i = 0, n = rnd.Next(4, 10); i < n; i++)
        {
            double fx = 30 + rnd.NextDouble() * (W - 60), fy = 30 + rnd.NextDouble() * (H - 60);
            if (screen.Rocks.Any(r => World.Dist(r.X, r.Y, fx, fy) < World.RockVisualRadius(r) + 6))
                continue;
            var pb = Frozen(petals[rnd.Next(petals.Length)]);
            for (int p = 0; p < 5; p++)
            {
                double a = p * Math.PI * 2 / 5;
                var petal = new Ellipse { Width = 5, Height = 5, Fill = pb };
                Canvas.SetLeft(petal, fx + Math.Cos(a) * 3.5 - 2.5);
                Canvas.SetTop(petal, fy + Math.Sin(a) * 3.5 - 2.5);
                bg.Children.Add(petal);
            }
            var center = new Ellipse { Width = 4, Height = 4, Fill = Frozen(Color.FromRgb(240, 180, 40)) };
            Canvas.SetLeft(center, fx - 2);
            Canvas.SetTop(center, fy - 2);
            bg.Children.Add(center);
        }

        // Камни-препятствия
        foreach (var rock in screen.Rocks)
            AddRock(bg, rock, rnd);

        // Края: живая изгородь там, где нет соседнего экрана, и подсказка-проход там, где он есть.
        AddEdge(bg, rnd, 0, 0, W, true, openU, isTopOrLeft: true);
        AddEdge(bg, rnd, 0, H, W, true, openD, isTopOrLeft: false);
        AddEdge(bg, rnd, 0, 0, H, false, openL, isTopOrLeft: true);
        AddEdge(bg, rnd, W, 0, H, false, openR, isTopOrLeft: false);
    }

    private static void AddRock(Canvas bg, Rock rock, Random rnd)
    {
        // Неровный многоугольник чуть больше круга коллизии.
        int n = rnd.Next(9, 13);
        double phase = rnd.NextDouble() * Math.PI * 2;
        var outline = new PointCollection();
        for (int i = 0; i < n; i++)
        {
            double a = phase + i * Math.PI * 2 / n;
            double rr = (rock.R + 3) * (0.9 + rnd.NextDouble() * 0.2);
            outline.Add(new Point(rock.X + Math.Cos(a) * rr, rock.Y + Math.Sin(a) * rr * 0.92));
        }

        // Тень
        var shadowPts = new PointCollection(outline.Select(p => new Point(p.X + 5, p.Y + 7)));
        bg.Children.Add(new Polygon { Points = shadowPts, Fill = Frozen(Color.FromArgb(70, 0, 0, 0)) });

        byte g0 = (byte)rnd.Next(125, 160);
        var fill = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.3, 0.25),
            Center = new Point(0.4, 0.35),
            RadiusX = 0.8,
            RadiusY = 0.8,
        };
        fill.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(g0 + 60), (byte)(g0 + 58), (byte)(g0 + 50)), 0));
        fill.GradientStops.Add(new GradientStop(Color.FromRgb(g0, g0, (byte)(g0 - 8)), 0.55));
        fill.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(g0 - 60), (byte)(g0 - 60), (byte)(g0 - 65)), 1));
        fill.Freeze();
        bg.Children.Add(new Polygon
        {
            Points = outline,
            Fill = fill,
            Stroke = Frozen(Color.FromRgb(60, 60, 58)),
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
        });

        // Трещины
        var cracks = new GeometryGroup();
        for (int i = 0, k = rnd.Next(1, 3); i < k; i++)
        {
            double a = rnd.NextDouble() * Math.PI * 2;
            var p1 = new Point(rock.X + Math.Cos(a) * rock.R * 0.2, rock.Y + Math.Sin(a) * rock.R * 0.2);
            var p2 = new Point(rock.X + Math.Cos(a + 0.4) * rock.R * 0.55, rock.Y + Math.Sin(a + 0.4) * rock.R * 0.55);
            var p3 = new Point(rock.X + Math.Cos(a + 0.1) * rock.R * 0.85, rock.Y + Math.Sin(a + 0.1) * rock.R * 0.85);
            cracks.Children.Add(new LineGeometry(p1, p2));
            cracks.Children.Add(new LineGeometry(p2, p3));
        }
        bg.Children.Add(new Path { Data = cracks, Stroke = Frozen(Color.FromArgb(120, 50, 50, 50)), StrokeThickness = 1.2 });

        // Мох
        var moss = new Ellipse
        {
            Width = rock.R * 0.7,
            Height = rock.R * 0.35,
            Fill = Frozen(Color.FromArgb(110, 90, 140, 50)),
        };
        Canvas.SetLeft(moss, rock.X + rock.R * 0.05);
        Canvas.SetTop(moss, rock.Y + rock.R * 0.4);
        bg.Children.Add(moss);
    }

    private static void AddEdge(Canvas bg, Random rnd, double x, double y, double length, bool horizontal, bool open, bool isTopOrLeft)
    {
        const double thick = 16;
        if (open)
        {
            // Светлая полоса-проход со стрелкой
            var stripBrush = new LinearGradientBrush
            {
                StartPoint = horizontal ? new Point(0, isTopOrLeft ? 0 : 1) : new Point(isTopOrLeft ? 0 : 1, 0),
                EndPoint = horizontal ? new Point(0, isTopOrLeft ? 1 : 0) : new Point(isTopOrLeft ? 1 : 0, 0),
            };
            stripBrush.GradientStops.Add(new GradientStop(Color.FromArgb(90, 255, 255, 200), 0));
            stripBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 200), 1));
            stripBrush.Freeze();
            var strip = new Rectangle
            {
                Width = horizontal ? length : 28,
                Height = horizontal ? 28 : length,
                Fill = stripBrush,
            };
            Canvas.SetLeft(strip, horizontal ? x : (isTopOrLeft ? x : x - 28));
            Canvas.SetTop(strip, horizontal ? (isTopOrLeft ? y : y - 28) : y);
            bg.Children.Add(strip);

            // Стрелка по центру края
            double cx = horizontal ? length / 2 : (isTopOrLeft ? 14 : x - 14);
            double cy = horizontal ? (isTopOrLeft ? 14 : y - 14) : length / 2;
            double dir = isTopOrLeft ? -1 : 1;
            var arrow = new Polygon
            {
                Fill = Frozen(Color.FromArgb(150, 255, 255, 220)),
                Points = horizontal
                    ? new PointCollection { new(cx - 10, cy - dir * 4), new(cx + 10, cy - dir * 4), new(cx, cy + dir * 7) }
                    : new PointCollection { new(cx - dir * 4, cy - 10), new(cx - dir * 4, cy + 10), new(cx + dir * 7, cy) },
            };
            bg.Children.Add(arrow);
            return;
        }

        // Изгородь
        var hedge = new Rectangle
        {
            Width = horizontal ? length : thick,
            Height = horizontal ? thick : length,
            Fill = Frozen(Color.FromRgb(35, 95, 30)),
        };
        Canvas.SetLeft(hedge, horizontal ? x : (isTopOrLeft ? x : x - thick));
        Canvas.SetTop(hedge, horizontal ? (isTopOrLeft ? y : y - thick) : y);
        bg.Children.Add(hedge);

        for (double p = -10; p < length + 10; p += rnd.Next(16, 26))
        {
            double r = rnd.Next(13, 20);
            var bush = new Ellipse
            {
                Width = r * 2, Height = r * 2,
                Fill = Frozen(Color.FromRgb((byte)rnd.Next(30, 55), (byte)rnd.Next(100, 135), (byte)rnd.Next(30, 50))),
                Stroke = Frozen(Color.FromArgb(90, 10, 50, 10)),
                StrokeThickness = 1.5,
            };
            double bx = horizontal ? x + p : (isTopOrLeft ? x + 4 : x - 4);
            double by = horizontal ? (isTopOrLeft ? y + 4 : y - 4) : y + p;
            Canvas.SetLeft(bush, bx - r);
            Canvas.SetTop(bush, by - r);
            bg.Children.Add(bush);
        }
    }

    public static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
