using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace LadybugGame;

/// <summary>
/// Заставка конца игры.
/// Победа: ночное небо с салютом и конфетти, весёлая прыгающая божья коровка и грустный муравей.
/// Поражение: пасмурное небо с тучами и дождём, весёлый прыгающий муравей и грустная божья коровка.
/// Всё анимируется из игрового цикла через <see cref="Update"/>.
/// </summary>
public sealed class Celebration
{
    private const double W = World.ScreenW;
    private const double H = World.ScreenH;
    private const double Gravity = 130;
    private const double LadybugX = 330;
    private const double AntX = 650;

    private static readonly Color[] Palette =
    {
        Color.FromRgb(255, 80, 80), Color.FromRgb(255, 200, 60), Color.FromRgb(90, 230, 120),
        Color.FromRgb(80, 180, 255), Color.FromRgb(220, 120, 255), Color.FromRgb(255, 150, 200),
        Color.FromRgb(255, 255, 255), Color.FromRgb(120, 255, 240),
    };

    private sealed class Particle
    {
        public required Shape Shape;
        public double X, Y, VX, VY, Life, MaxLife, Spin;
        public double BurstY;   // высота, на которой ракета взрывается
        public bool Rocket;
        public Color Color;
    }

    private readonly bool _victory;
    private readonly Random _rnd = new();
    private readonly Canvas _sky = new() { IsHitTestVisible = false };
    private readonly Canvas _fireworks = new() { IsHitTestVisible = false };
    private readonly Canvas _confettiLayer = new() { IsHitTestVisible = false };
    private readonly List<Particle> _particles = new();
    private readonly List<Particle> _confetti = new();
    private readonly List<(Ellipse star, double phase)> _stars = new();
    private readonly List<(Canvas cloud, double speed)> _clouds = new();

    private readonly ScaleTransform _titleScale = new(1, 1);
    private readonly TextBlock _subtitle;
    private readonly TextBlock _stats;

    // Весёлый персонаж: прыгает, приседает, машет лапками.
    private readonly TranslateTransform _jumpMove = new();
    private readonly RotateTransform _jumpTilt = new();
    private readonly ScaleTransform _jumpSquash = new(1, 1);
    private readonly RotateTransform _armL = new(), _armR = new();
    private readonly Ellipse _jumperShadow;
    private readonly double _jumperX, _jumperShadowW;

    // Грустный персонаж: покачивается, понурил голову, плачет.
    private readonly RotateTransform _sadSway = new();
    private readonly TranslateTransform _sadHead = new();
    private readonly List<(Path tear, TranslateTransform move, double offset)> _tears = new();

    private double _time;
    private double _nextRocket;

    public Grid Root { get; } = new() { Visibility = Visibility.Collapsed };

    public bool IsShown => Root.Visibility == Visibility.Visible;

    public Celebration(bool victory, Action onRestart, Action onMenu)
    {
        _victory = victory;

        // Небо
        var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        if (victory)
        {
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(8, 10, 40), 0));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(40, 20, 80), 0.6));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(90, 30, 80), 1));
        }
        else
        {
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(45, 52, 68), 0));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(80, 90, 110), 0.6));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(120, 120, 130), 1));
        }
        sky.Freeze();
        Root.Children.Add(new Rectangle { Fill = sky });

        if (victory)
        {
            for (int i = 0; i < 70; i++)
            {
                double r = 1 + _rnd.NextDouble() * 1.8;
                var star = new Ellipse { Width = r, Height = r, Fill = Brushes.White };
                Canvas.SetLeft(star, _rnd.NextDouble() * W);
                Canvas.SetTop(star, _rnd.NextDouble() * H * 0.7);
                _sky.Children.Add(star);
                _stars.Add((star, _rnd.NextDouble() * Math.PI * 2));
            }
        }
        else
        {
            for (int i = 0; i < 6; i++)
            {
                var cloud = BuildCloud(0.7 + _rnd.NextDouble() * 0.7);
                Canvas.SetLeft(cloud, _rnd.NextDouble() * W - 100);
                Canvas.SetTop(cloud, 10 + _rnd.NextDouble() * 140);
                _sky.Children.Add(cloud);
                _clouds.Add((cloud, 8 + _rnd.NextDouble() * 14));
            }
        }
        Root.Children.Add(_sky);
        Root.Children.Add(_fireworks);   // при поражении здесь идёт дождь

        // Холм, на котором стоят герои
        var hillBrush = victory
            ? new LinearGradientBrush(Color.FromRgb(70, 160, 60), Color.FromRgb(30, 90, 35), 90)
            : new LinearGradientBrush(Color.FromRgb(70, 120, 65), Color.FromRgb(35, 70, 40), 90);
        hillBrush.Freeze();
        var hillCanvas = new Canvas { IsHitTestVisible = false };
        var hill = new Ellipse { Width = 1500, Height = 300, Fill = hillBrush };
        Canvas.SetLeft(hill, (W - 1500) / 2);
        Canvas.SetTop(hill, 520);
        hillCanvas.Children.Add(hill);
        AddHillGrass(hillCanvas, victory ? Color.FromRgb(110, 200, 80) : Color.FromRgb(90, 150, 80));
        Root.Children.Add(hillCanvas);

        // Герои: весёлый — победитель, грустный — проигравший.
        var heroes = new Canvas { IsHitTestVisible = false };
        _jumperX = victory ? LadybugX : AntX;
        _jumperShadowW = victory ? 130 : 110;
        _jumperShadow = new Ellipse { Width = _jumperShadowW, Height = 18, Fill = Art.Frozen(Color.FromArgb(80, 0, 0, 0)) };
        Canvas.SetLeft(_jumperShadow, _jumperX - _jumperShadowW / 2);
        Canvas.SetTop(_jumperShadow, 562);
        heroes.Children.Add(_jumperShadow);

        var ladybug = BuildLadybug(happy: victory);
        Canvas.SetLeft(ladybug, LadybugX);
        Canvas.SetTop(ladybug, 570);
        heroes.Children.Add(ladybug);
        var ant = BuildAnt(happy: !victory);
        Canvas.SetLeft(ant, AntX);
        Canvas.SetTop(ant, 572);
        heroes.Children.Add(ant);
        Root.Children.Add(heroes);

        Root.Children.Add(_confettiLayer);

        // Текст и кнопки
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 34, 0, 0) };
        var titleBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        Color[] tc = victory
            ? new[] { Color.FromRgb(255, 90, 90), Color.FromRgb(255, 200, 60), Color.FromRgb(120, 240, 120),
                      Color.FromRgb(90, 190, 255), Color.FromRgb(220, 130, 255) }
            : new[] { Color.FromRgb(170, 200, 235), Color.FromRgb(230, 235, 245), Color.FromRgb(150, 175, 215) };
        for (int i = 0; i < tc.Length; i++)
            titleBrush.GradientStops.Add(new GradientStop(tc[i], i / (double)(tc.Length - 1)));
        titleBrush.Freeze();
        panel.Children.Add(new TextBlock
        {
            Text = victory ? "Поздравляем!" : "Игра окончена",
            FontSize = 68,
            FontWeight = FontWeights.Black,
            Foreground = titleBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _titleScale,
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 3, Opacity = 0.8 },
        });
        _subtitle = new TextBlock
        {
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 6),
            Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.9 },
        };
        panel.Children.Add(_subtitle);
        _stats = new TextBlock
        {
            FontSize = 17,
            Foreground = Art.Frozen(victory ? Color.FromRgb(255, 235, 160) : Color.FromRgb(220, 230, 245)),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1, Opacity = 0.9 },
        };
        panel.Children.Add(_stats);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 16, 0, 0),
        };
        buttons.Children.Add(MakeButton(victory ? "Ещё раз" : "Попробовать ещё", onRestart, Color.FromRgb(230, 60, 50)));
        buttons.Children.Add(MakeButton("Выбрать сложность", onMenu, Color.FromRgb(60, 140, 220)));
        panel.Children.Add(buttons);
        Root.Children.Add(panel);
    }

    /// <summary>Показать заставку с итогами игры.</summary>
    public void Show(int score, int lives, int screens, int collected, int totalGrass)
    {
        if (_victory)
        {
            _subtitle.Text = "Вся трава собрана — божья коровка победила!";
            _stats.Text = $"Очки: {score}   •   Жизни: {lives}   •   Экранов: {screens}   •   Травы: {totalGrass}";
        }
        else
        {
            _subtitle.Text = "Жизни закончились — на этот раз победили муравьи…";
            _stats.Text = $"Очки: {score}   •   Собрано травы: {collected} из {totalGrass}   •   Экранов: {screens}";
        }

        ClearParticles();
        _time = 0;
        _nextRocket = 0;
        if (_victory)
        {
            for (int i = 0; i < 3; i++)
                Explode(150 + _rnd.NextDouble() * (W - 300), 90 + _rnd.NextDouble() * 160);
            SpawnConfetti();
        }
        else
        {
            SpawnRain();
        }
        Root.Visibility = Visibility.Visible;
    }

    public void Hide()
    {
        Root.Visibility = Visibility.Collapsed;
        ClearParticles();
    }

    public void Update(double dt)
    {
        if (!IsShown) return;
        _time += dt;
        double t = _time;

        foreach (var (star, phase) in _stars)
            star.Opacity = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * 2.5 + phase));

        foreach (var (cloud, speed) in _clouds)
        {
            double x = Canvas.GetLeft(cloud) + speed * dt;
            Canvas.SetLeft(cloud, x > W + 50 ? -300 : x);
        }

        _titleScale.ScaleX = _titleScale.ScaleY = _victory
            ? 1 + 0.05 * Math.Sin(t * 3)
            : 1 + 0.015 * Math.Sin(t * 1.2);

        // Весёлый персонаж прыгает от радости, покачивается и машет лапками.
        double jump = Math.Abs(Math.Sin(t * 4));
        _jumpMove.Y = -jump * 38;
        double squash = jump < 0.15 ? 1 - (0.15 - jump) * 0.8 : 1;   // приседает перед прыжком
        _jumpSquash.ScaleY = squash;
        _jumpSquash.ScaleX = 2 - squash;
        _jumpTilt.Angle = Math.Sin(t * 2) * 8;
        _armL.Angle = -20 + Math.Sin(t * 12) * 30;
        _armR.Angle = 20 - Math.Sin(t * 12) * 30;
        _jumperShadow.Opacity = 1 - jump * 0.6;
        _jumperShadow.Width = _jumperShadowW - jump * 40;
        Canvas.SetLeft(_jumperShadow, _jumperX - _jumperShadow.Width / 2);

        // Грустный персонаж покачивается, вздыхает и роняет слёзы.
        _sadSway.Angle = Math.Sin(t * 1.3) * 4;
        _sadHead.Y = 3 + Math.Sin(t * 0.9) * 3;
        foreach (var (tear, move, offset) in _tears)
        {
            double phase = (t * 0.7 + offset) % 1.0;
            move.Y = phase * 55;
            tear.Opacity = phase < 0.1 ? phase * 10 : 1 - (phase - 0.1) / 0.9;
        }

        if (_victory)
        {
            UpdateFireworks(dt);
            UpdateConfetti(dt);
        }
        else
        {
            UpdateRain(dt);
        }
    }

    // ---------- Салют ----------

    private void UpdateFireworks(double dt)
    {
        _nextRocket -= dt;
        if (_nextRocket <= 0)
        {
            LaunchRocket();
            _nextRocket = 0.35 + _rnd.NextDouble() * 0.6;
        }

        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Life -= dt;
            p.VY += Gravity * dt * (p.Rocket ? 0.6 : 1);
            if (!p.Rocket)
            {
                p.VX *= 1 - 1.2 * dt;   // сопротивление воздуха
                p.VY *= 1 - 1.2 * dt;
            }
            p.X += p.VX * dt;
            p.Y += p.VY * dt;

            if (p.Rocket)
            {
                // След ракеты
                if (_rnd.NextDouble() < 0.7)
                    AddSpark(p.X, p.Y, 0, 30, 0.35, Color.FromRgb(255, 220, 150), 2.5);
                if (p.Y <= p.BurstY || p.VY > -70 || p.Life <= 0)
                {
                    Explode(p.X, p.Y, p.Color);
                    Sound.Play(Sfx.Firework, 0.3, 0.8 + _rnd.NextDouble() * 0.5);
                    RemoveAt(i);
                    continue;
                }
            }
            else if (p.Life <= 0)
            {
                RemoveAt(i);
                continue;
            }

            double k = Math.Clamp(p.Life / p.MaxLife, 0, 1);
            p.Shape.Opacity = p.Rocket ? 1 : k * (0.75 + 0.25 * Math.Sin(_time * 40 + i));
            Canvas.SetLeft(p.Shape, p.X - p.Shape.Width / 2);
            Canvas.SetTop(p.Shape, p.Y - p.Shape.Height / 2);
        }
    }

    private void LaunchRocket()
    {
        var shape = new Ellipse { Width = 5, Height = 5, Fill = Art.Frozen(Color.FromRgb(255, 240, 200)) };
        _fireworks.Children.Add(shape);
        _particles.Add(new Particle
        {
            Shape = shape,
            X = 80 + _rnd.NextDouble() * (W - 160),
            Y = H - 40,
            VX = (_rnd.NextDouble() - 0.5) * 60,
            VY = -(420 + _rnd.NextDouble() * 160),
            Life = 3,
            MaxLife = 3,
            Rocket = true,
            BurstY = 70 + _rnd.NextDouble() * 230,
            Color = Palette[_rnd.Next(Palette.Length)],
        });
    }

    private void Explode(double x, double y, Color? color = null)
    {
        var c1 = color ?? Palette[_rnd.Next(Palette.Length)];
        var c2 = Palette[_rnd.Next(Palette.Length)];
        bool ring = _rnd.NextDouble() < 0.35;
        int n = _rnd.Next(45, 70);
        double baseSpeed = 140 + _rnd.NextDouble() * 80;

        for (int i = 0; i < n; i++)
        {
            double a = ring ? i * Math.PI * 2 / n : _rnd.NextDouble() * Math.PI * 2;
            double speed = ring ? baseSpeed : baseSpeed * (0.25 + _rnd.NextDouble() * 0.85);
            double life = 1.1 + _rnd.NextDouble() * 0.9;
            AddSpark(x, y, Math.Cos(a) * speed, Math.Sin(a) * speed, life, i % 3 == 0 ? c2 : c1, 4);
        }

        // Яркая вспышка в центре
        AddSpark(x, y, 0, 0, 0.25, Colors.White, 26);
    }

    private void AddSpark(double x, double y, double vx, double vy, double life, Color color, double size)
    {
        if (_particles.Count > 900) return;
        var shape = new Ellipse { Width = size, Height = size, Fill = Art.Frozen(color) };
        _fireworks.Children.Add(shape);
        _particles.Add(new Particle
        {
            Shape = shape, X = x, Y = y, VX = vx, VY = vy, Life = life, MaxLife = life, Color = color,
        });
    }

    private void RemoveAt(int i)
    {
        _fireworks.Children.Remove(_particles[i].Shape);
        _particles.RemoveAt(i);
    }

    // ---------- Конфетти ----------

    private void SpawnConfetti()
    {
        for (int i = 0; i < 60; i++)
        {
            var rect = new Rectangle
            {
                Width = 6 + _rnd.NextDouble() * 5,
                Height = 3 + _rnd.NextDouble() * 3,
                Fill = Art.Frozen(Palette[_rnd.Next(Palette.Length - 2)]),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(_rnd.NextDouble() * 360),
            };
            _confettiLayer.Children.Add(rect);
            _confetti.Add(new Particle
            {
                Shape = rect,
                X = _rnd.NextDouble() * W,
                Y = -_rnd.NextDouble() * H,
                VX = (_rnd.NextDouble() - 0.5) * 40,
                VY = 50 + _rnd.NextDouble() * 60,
                Spin = (_rnd.NextDouble() - 0.5) * 600,
            });
        }
    }

    private void UpdateConfetti(double dt)
    {
        foreach (var p in _confetti)
        {
            p.X += (p.VX + Math.Sin(_time * 2 + p.Spin) * 25) * dt;
            p.Y += p.VY * dt;
            if (p.Y > H + 10)
            {
                p.Y = -10;
                p.X = _rnd.NextDouble() * W;
            }
            ((RotateTransform)p.Shape.RenderTransform).Angle += p.Spin * dt;
            Canvas.SetLeft(p.Shape, p.X);
            Canvas.SetTop(p.Shape, p.Y);
        }
    }

    // ---------- Дождь ----------

    private void SpawnRain()
    {
        var brush = Art.Frozen(Color.FromArgb(150, 200, 220, 255));
        for (int i = 0; i < 140; i++)
        {
            double len = 10 + _rnd.NextDouble() * 10;
            var drop = new Line { X1 = 0, Y1 = 0, X2 = -len * 0.25, Y2 = len, Stroke = brush, StrokeThickness = 1.5 };
            _fireworks.Children.Add(drop);
            _particles.Add(new Particle
            {
                Shape = drop,
                X = _rnd.NextDouble() * (W + 100),
                Y = _rnd.NextDouble() * H,
                VX = -110,
                VY = 480 + _rnd.NextDouble() * 160,
            });
        }
    }

    private void UpdateRain(double dt)
    {
        foreach (var p in _particles)
        {
            p.X += p.VX * dt;
            p.Y += p.VY * dt;
            if (p.Y > H || p.X < -20)
            {
                p.Y = -20 - _rnd.NextDouble() * 40;
                p.X = _rnd.NextDouble() * (W + 100);
            }
            Canvas.SetLeft(p.Shape, p.X);
            Canvas.SetTop(p.Shape, p.Y);
        }
    }

    private Canvas BuildCloud(double scale)
    {
        var c = new Canvas { RenderTransform = new ScaleTransform(scale, scale), Opacity = 0.9 };
        var dark = Art.Frozen(Color.FromRgb(95, 100, 115));
        var light = Art.Frozen(Color.FromRgb(130, 135, 150));
        foreach (var (x, y, w, h, b) in new[]
                 {
                     (0.0, 30.0, 110.0, 60.0, dark), (60.0, 0.0, 120.0, 90.0, light),
                     (150.0, 25.0, 110.0, 65.0, dark), (40.0, 40.0, 170.0, 55.0, light),
                 })
        {
            var e = new Ellipse { Width = w, Height = h, Fill = b };
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            c.Children.Add(e);
        }
        return c;
    }

    private void ClearParticles()
    {
        _particles.Clear();
        _fireworks.Children.Clear();
        _confetti.Clear();
        _confettiLayer.Children.Clear();
    }

    // ---------- Персонажи ----------

    /// <summary>Подключает «прыгающие» трансформации к весёлому персонажу.</summary>
    private void MakeJumper(Canvas c)
    {
        var group = new TransformGroup();
        group.Children.Add(_jumpSquash);
        group.Children.Add(_jumpTilt);
        group.Children.Add(_jumpMove);
        c.RenderTransform = group;
    }

    /// <summary>Божья коровка (вид спереди), точка (0,0) — между лапками на земле.</summary>
    private Canvas BuildLadybug(bool happy)
    {
        var c = new Canvas();
        if (happy) MakeJumper(c);
        else c.RenderTransform = _sadSway;

        var black = Art.Frozen(Color.FromRgb(25, 20, 20));

        if (!happy)
            AddEllipse(c, -65, -8, 130, 18, Art.Frozen(Color.FromArgb(80, 0, 0, 0)));

        // Ножки
        AddEllipse(c, -42, -16, 26, 16, black);
        AddEllipse(c, 16, -16, 26, 16, black);

        // Лапки: машут от радости или безвольно висят
        if (happy)
        {
            c.Children.Add(Arm(-62, -88, -1, _armL, black, 6));
            c.Children.Add(Arm(62, -88, 1, _armR, black, 6));
        }
        else
        {
            for (int side = -1; side <= 1; side += 2)
            {
                c.Children.Add(new Polyline
                {
                    Points = new PointCollection { new(side * 66, -90), new(side * 84, -66), new(side * 82, -40) },
                    Stroke = black, StrokeThickness = 6,
                    StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                });
            }
        }

        // Тело
        var shell = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.35, 0.3),
            Center = new Point(0.45, 0.4),
            RadiusX = 0.75,
            RadiusY = 0.75,
        };
        shell.GradientStops.Add(new GradientStop(happy ? Color.FromRgb(255, 110, 90) : Color.FromRgb(225, 95, 85), 0));
        shell.GradientStops.Add(new GradientStop(happy ? Color.FromRgb(225, 30, 25) : Color.FromRgb(185, 35, 35), 0.6));
        shell.GradientStops.Add(new GradientStop(Color.FromRgb(130, 10, 10), 1));
        shell.Freeze();
        var body = new Ellipse { Width = 150, Height = 135, Fill = shell, Stroke = black, StrokeThickness = 3 };
        Canvas.SetLeft(body, -75);
        Canvas.SetTop(body, -145);
        c.Children.Add(body);
        c.Children.Add(new Line { X1 = 0, Y1 = -140, X2 = 0, Y2 = -12, Stroke = black, StrokeThickness = 3 });
        foreach (var (x, y, r) in new[] { (-42.0, -105.0, 13.0), (40.0, -108.0, 12.0), (-48.0, -60.0, 11.0),
                                          (46.0, -62.0, 13.0), (-20.0, -35.0, 9.0), (22.0, -36.0, 9.0) })
            AddEllipse(c, x - r, y - r, r * 2, r * 2, black);
        AddEllipse(c, -55, -125, 26, 14, Art.Frozen(Color.FromArgb(120, 255, 255, 255)));

        // Голова (у грустной — опущена и двигается отдельно)
        var head = new Canvas();
        if (!happy) head.RenderTransform = _sadHead;
        c.Children.Add(head);

        for (int side = -1; side <= 1; side += 2)
        {
            var fig = new PathFigure { StartPoint = new Point(side * 14, -188) };
            if (happy)   // усики торчат вверх
                fig.Segments.Add(new QuadraticBezierSegment(new Point(side * 20, -228), new Point(side * 44, -232), true));
            else         // поникшие усики
                fig.Segments.Add(new QuadraticBezierSegment(new Point(side * 30, -222), new Point(side * 58, -190), true));
            head.Children.Add(new Path { Data = new PathGeometry(new[] { fig }), Stroke = black, StrokeThickness = 4,
                                         StrokeStartLineCap = PenLineCap.Round });
            if (happy) AddEllipse(head, side * 44 - 8, -240, 16, 16, black);
            else AddEllipse(head, side * 58 - 8, -194, 16, 16, black);
        }

        AddEllipse(head, -45, -200, 90, 78, black);

        if (happy)
        {
            // Глаза смотрят вверх — на салют
            for (int side = -1; side <= 1; side += 2)
            {
                double ex = side * 17;
                AddEllipse(head, ex - 13, -190, 26, 30, Brushes.White);
                AddEllipse(head, ex - 6, -187, 12, 14, black);
                AddEllipse(head, ex - 3, -185, 5, 5, Brushes.White);
            }
            AddEllipse(head, -40, -158, 16, 9, Art.Frozen(Color.FromArgb(200, 255, 110, 140)));
            AddEllipse(head, 24, -158, 16, 9, Art.Frozen(Color.FromArgb(200, 255, 110, 140)));
            AddSmile(head, -152, -124, 20, Art.Frozen(Color.FromRgb(255, 100, 120)), Brushes.White);
        }
        else
        {
            AddSadFace(head, eyeY: -184, lidColor: Art.Frozen(Color.FromRgb(70, 60, 60)),
                       browColor: Art.Frozen(Color.FromRgb(200, 200, 205)), pupil: black,
                       mouthY: -140, mouthColor: Art.Frozen(Color.FromRgb(235, 225, 225)));
        }
        return c;
    }

    /// <summary>Муравей (вид спереди), точка (0,0) — на земле.</summary>
    private Canvas BuildAnt(bool happy)
    {
        var c = new Canvas();
        if (happy) MakeJumper(c);
        else c.RenderTransform = _sadSway;

        var dark = Art.Frozen(Color.FromRgb(60, 30, 15));
        var bodyBrush = new RadialGradientBrush(
            happy ? Color.FromRgb(175, 100, 50) : Color.FromRgb(150, 85, 45),
            Color.FromRgb(80, 40, 18))
        {
            GradientOrigin = new Point(0.35, 0.3),
        };
        bodyBrush.Freeze();

        if (!happy)
            AddEllipse(c, -55, -10, 110, 16, Art.Frozen(Color.FromArgb(80, 0, 0, 0)));

        // Брюшко позади, грудь
        AddEllipse(c, 0, -92, 82, 70, bodyBrush, dark);
        AddEllipse(c, -24, -100, 46, 58, bodyBrush, dark);

        // Ножки. У весёлого передняя пара поднята и машет.
        for (int side = -1; side <= 1; side += 2)
        {
            foreach (var (y, spread) in happy
                         ? new[] { (-74.0, 38.0), (-60.0, 30.0) }
                         : new[] { (-88.0, 30.0), (-74.0, 38.0), (-60.0, 30.0) })
            {
                c.Children.Add(new Polyline
                {
                    Points = new PointCollection { new(side * 14, y), new(side * (spread + 6), y + 18), new(side * spread, 0) },
                    Stroke = dark,
                    StrokeThickness = 4,
                    StrokeLineJoin = PenLineJoin.Round,
                });
            }
        }
        if (happy)
        {
            c.Children.Add(Arm(-20, -90, -1, _armL, dark, 4.5));
            c.Children.Add(Arm(20, -90, 1, _armR, dark, 4.5));
        }

        var head = new Canvas();
        if (!happy) head.RenderTransform = _sadHead;
        c.Children.Add(head);

        for (int side = -1; side <= 1; side += 2)
        {
            var fig = new PathFigure { StartPoint = new Point(side * 12, -170) };
            if (happy)   // бодрые усики вверх
                fig.Segments.Add(new QuadraticBezierSegment(new Point(side * 18, -210), new Point(side * 40, -222), true));
            else         // поникшие усики
                fig.Segments.Add(new QuadraticBezierSegment(new Point(side * 28, -205), new Point(side * 52, -172), true));
            head.Children.Add(new Path { Data = new PathGeometry(new[] { fig }), Stroke = dark, StrokeThickness = 3.5 });
            if (happy) AddEllipse(head, side * 40 - 6, -228, 12, 12, dark);
            else AddEllipse(head, side * 52 - 6, -174, 12, 12, dark);
        }

        AddEllipse(head, -42, -176, 84, 76, bodyBrush, dark);

        if (happy)
        {
            // Радостные глаза с бликами, румянец и широкая улыбка
            for (int side = -1; side <= 1; side += 2)
            {
                double ex = side * 16;
                AddEllipse(head, ex - 11, -160, 22, 26, Brushes.White);
                AddEllipse(head, ex - 5, -157, 10, 12, Art.Frozen(Color.FromRgb(20, 10, 5)));
                AddEllipse(head, ex - 2, -155, 4, 4, Brushes.White);
            }
            AddEllipse(head, -36, -130, 14, 8, Art.Frozen(Color.FromArgb(170, 255, 120, 120)));
            AddEllipse(head, 22, -130, 14, 8, Art.Frozen(Color.FromArgb(170, 255, 120, 120)));
            AddSmile(head, -126, -100, 18, Art.Frozen(Color.FromRgb(200, 60, 70)), Art.Frozen(Color.FromRgb(40, 15, 5)));
        }
        else
        {
            AddSadFace(head, eyeY: -150, lidColor: Art.Frozen(Color.FromRgb(110, 60, 30)),
                       browColor: dark, pupil: Art.Frozen(Color.FromRgb(20, 10, 5)),
                       mouthY: -112, mouthColor: Art.Frozen(Color.FromRgb(40, 15, 5)));
        }
        return c;
    }

    /// <summary>Грустное лицо: глаза смотрят вниз, тяжёлые веки, брови домиком, печальный рот и слёзы.</summary>
    private void AddSadFace(Canvas head, double eyeY, Brush lidColor, Brush browColor, Brush pupil, double mouthY, Brush mouthColor)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            double ex = side * 16;
            AddEllipse(head, ex - 11, eyeY, 22, 24, Brushes.White);
            AddEllipse(head, ex - 5, eyeY + 12, 10, 11, pupil);
            var lid = new PathFigure { StartPoint = new Point(ex - 12, eyeY + 10), IsClosed = true };
            lid.Segments.Add(new QuadraticBezierSegment(new Point(ex, eyeY - 8), new Point(ex + 12, eyeY + 10), true));
            head.Children.Add(new Path { Data = new PathGeometry(new[] { lid }), Fill = lidColor });
            head.Children.Add(new Line
            {
                X1 = side * 30, Y1 = eyeY - 2, X2 = side * 8, Y2 = eyeY - 12,
                Stroke = browColor, StrokeThickness = 4,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            });
        }

        var frown = new PathFigure { StartPoint = new Point(-14, mouthY) };
        frown.Segments.Add(new QuadraticBezierSegment(new Point(0, mouthY - 12), new Point(14, mouthY), true));
        head.Children.Add(new Path
        {
            Data = new PathGeometry(new[] { frown }),
            Stroke = mouthColor,
            StrokeThickness = 3.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        });

        foreach (var (x, offset) in new[] { (-22.0, 0.0), (22.0, 0.5) })
        {
            double ty = eyeY + 22;
            var drop = new PathFigure { StartPoint = new Point(x, ty), IsClosed = true };
            drop.Segments.Add(new BezierSegment(new Point(x - 7, ty + 10), new Point(x - 5, ty + 18), new Point(x, ty + 18), true));
            drop.Segments.Add(new BezierSegment(new Point(x + 5, ty + 18), new Point(x + 7, ty + 10), new Point(x, ty), true));
            var move = new TranslateTransform();
            var tear = new Path
            {
                Data = new PathGeometry(new[] { drop }),
                Fill = Art.Frozen(Color.FromRgb(120, 200, 255)),
                Stroke = Brushes.White,
                StrokeThickness = 1,
                RenderTransform = move,
            };
            head.Children.Add(tear);
            _tears.Add((tear, move, offset));
        }
    }

    /// <summary>Широкая открытая улыбка: уголки на высоте cornerY, низ на bottomY.</summary>
    private static void AddSmile(Canvas c, double cornerY, double bottomY, double halfW, Brush fill, Brush stroke)
    {
        var smile = new PathFigure { StartPoint = new Point(-halfW, cornerY), IsClosed = true };
        smile.Segments.Add(new QuadraticBezierSegment(new Point(0, bottomY), new Point(halfW, cornerY), true));
        smile.Segments.Add(new QuadraticBezierSegment(new Point(0, cornerY + 6), new Point(-halfW, cornerY), true));
        c.Children.Add(new Path
        {
            Data = new PathGeometry(new[] { smile }),
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = 2.5,
            StrokeLineJoin = PenLineJoin.Round,
        });
    }

    private static Shape Arm(double sx, double sy, int side, RotateTransform rot, Brush brush, double thickness)
    {
        rot.CenterX = sx;
        rot.CenterY = sy;
        return new Polyline
        {
            Points = new PointCollection { new(sx, sy), new(sx + side * 22, sy - 18), new(sx + side * 30, sy - 42) },
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeStartLineCap = PenLineCap.Round,
            RenderTransform = rot,
        };
    }

    private void AddHillGrass(Canvas canvas, Color color)
    {
        var tufts = new GeometryGroup();
        for (int i = 0; i < 90; i++)
        {
            double x = _rnd.NextDouble() * W;
            double y = 560 + _rnd.NextDouble() * 80;
            if (y < 540 + Math.Pow((x - W / 2) / 750, 2) * 150) continue;
            for (int b = -1; b <= 1; b++)
                tufts.Children.Add(new LineGeometry(new Point(x, y), new Point(x + b * 4, y - 8 - _rnd.Next(6))));
        }
        canvas.Children.Add(new Path { Data = tufts, Stroke = Art.Frozen(color), StrokeThickness = 2 });
    }

    private static void AddEllipse(Canvas c, double left, double top, double w, double h, Brush fill, Brush? stroke = null)
    {
        var e = new Ellipse { Width = w, Height = h, Fill = fill };
        if (stroke != null)
        {
            e.Stroke = stroke;
            e.StrokeThickness = 2.5;
        }
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        c.Children.Add(e);
    }

    private static Button MakeButton(string text, Action onClick, Color color)
    {
        var b = new Button
        {
            Content = text,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(22, 8, 22, 8),
            Margin = new Thickness(8, 0, 8, 0),
            Foreground = Brushes.White,
            Background = Art.Frozen(color),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(2),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        b.Click += (_, _) => onClick();
        return b;
    }
}
