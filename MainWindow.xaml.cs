using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LadybugGame;

/// <summary>Уровень сложности: сколько экранов будет на карте (случайно в диапазоне).</summary>
public sealed record Difficulty(string Name, int MinScreens, int MaxScreens)
{
    public string ScreensLabel => MinScreens == MaxScreens
        ? $"{MinScreens} экран"
        : $"{MinScreens}–{MaxScreens} экранов";
}

public partial class MainWindow : Window
{
    private static readonly Difficulty[] Difficulties =
    {
        new("Очень лёгкий", 1, 1),
        new("Лёгкий", 2, 5),
        new("Средний", 6, 10),
        new("Сложнее", 11, 15),
        new("Сложный", 16, 20),
    };

    private const double W = World.ScreenW;
    private const double H = World.ScreenH;
    private const double Speed = 210;          // скорость движения вперёд, пикс/сек
    private const double TurnSpeed = 210;      // скорость поворота, град/сек
    private const double BugRadius = 16;
    private const double WallMargin = 30;      // не даём заползти в изгородь
    private const double PickRadius = 26;

    private const int StartLives = 3;
    private const double PanelFadedOpacity = 0.15;  // прозрачность панели, под которой божья коровка
    private const double BugVisualRadius = 26;      // радиус рисунка героя с лапками и усиками
    private const int MaxHealth = 100;         // шкала здоровья в начале игры и после потери жизни
    private const int SprayHealthCost = 25;    // столько HP стоит использование распылителя
    private const int SprayScoreCost = 20;     // столько очков отнимает использование распылителя
    private const int PointsPerLife = 50;      // каждые 50 очков — дополнительная жизнь
    private const double AntRadius = 11;
    private const double AntTurnSpeed = 180;   // град/сек
    private const double AntApproachFar = 600;  // дистанция подхода к герою в начале игры (вся трава на месте)
    private const double AntApproachNear = 0;   // ... и когда трава почти собрана — муравьи преследуют вплотную
    private const double AntMaxSpeedBoost = 0.35; // к концу игры муравьи быстрее на 35 %
    private const double HitInvulnerability = 2.0;
    private const double EnterInvulnerability = 1.0;

    private readonly Canvas _bgLayer = new() { IsHitTestVisible = false };
    private readonly Canvas _grassLayer = new() { IsHitTestVisible = false };
    private readonly Canvas _antLayer = new() { IsHitTestVisible = false };
    private readonly Canvas _fxLayer = new() { IsHitTestVisible = false };
    private readonly Rectangle _fadeRect = new() { Width = W, Height = H, Fill = Brushes.Black, IsHitTestVisible = false };
    private readonly LadybugVisual _bug = new();
    private readonly Dictionary<GrassItem, (Canvas visual, RotateTransform sway, double phase)> _grassVisuals = new();
    private readonly Dictionary<Ant, AntVisual> _antVisuals = new();
    private readonly Dictionary<SprayItem, (Canvas visual, Ellipse halo)> _sprayVisuals = new();
    private readonly List<(TextBlock text, double x, double y, double life)> _floats = new();
    private readonly Random _rnd = new();
    private readonly Celebration _victoryScreen;
    private readonly Celebration _defeatScreen;

    private World _world = null!;
    private MapScreen _current = null!;
    private int _score;
    private int _nextLifeAt;   // порог очков для следующей бонусной жизни (не уменьшается при штрафах)
    private int _collected;
    private int _lives;
    private int _health;
    private bool _won;
    private bool _gameOver;
    private bool _inMenu;
    private Difficulty _difficulty = Difficulties[2];
    private double _invulnerable;

    // Угол героя в градусах: 0 — вверх, по часовой стрелке.
    private double _bx, _by, _angle, _walkPhase, _time, _fade;
    private TimeSpan _lastFrame;

    private bool Playing => !_won && !_gameOver && !_inMenu;

    public MainWindow()
    {
        InitializeComponent();
        Sound.Init();

        _bgLayer.CacheMode = new BitmapCache();
        GameCanvas.Children.Add(_bgLayer);
        GameCanvas.Children.Add(_grassLayer);
        GameCanvas.Children.Add(_antLayer);
        GameCanvas.Children.Add(_bug.Root);
        GameCanvas.Children.Add(_fxLayer);
        GameCanvas.Children.Add(_fadeRect);

        PreviewKeyDown += OnKeyDown;
        BuildDifficultyButtons();

        // Заставки конца игры — над игрой, но под меню выбора сложности.
        _victoryScreen = new Celebration(victory: true, onRestart: NewGame, onMenu: ShowMenu);
        _defeatScreen = new Celebration(victory: false, onRestart: NewGame, onMenu: ShowMenu);
        var root = RootGrid;
        root.Children.Insert(root.Children.IndexOf(MenuOverlay), _victoryScreen.Root);
        root.Children.Insert(root.Children.IndexOf(MenuOverlay), _defeatScreen.Root);

        // Окно подстраивается под поле 960×640, после чего поле масштабируется вместе с окном.
        Loaded += (_, _) =>
        {
            SizeToContent = SizeToContent.Manual;
            ScaleBox.Width = double.NaN;
            ScaleBox.Height = double.NaN;
        };

        ShowMenu();
        CompositionTarget.Rendering += OnRendering;
    }

    private bool _fullscreen;
    private Rect _windowedBounds;

    /// <summary>
    /// Полноэкранный режим: окно без рамки на весь экран (поверх панели задач),
    /// игровое поле масштабируется Viewbox'ом с сохранением пропорций.
    /// </summary>
    private void ToggleFullscreen()
    {
        _fullscreen = !_fullscreen;
        if (_fullscreen)
        {
            _windowedBounds = new Rect(Left, Top, ActualWidth, ActualHeight);
            SizeToContent = SizeToContent.Manual;
            // Стиль меняем в обычном состоянии окна — иначе развёрнутое окно не закроет панель задач.
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            Left = _windowedBounds.Left;
            Top = _windowedBounds.Top;
            Width = _windowedBounds.Width;
            Height = _windowedBounds.Height;
        }
        Activate();
    }

    private void BuildDifficultyButtons()
    {
        for (int i = 0; i < Difficulties.Length; i++)
        {
            var d = Difficulties[i];
            var content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.Children.Add(new TextBlock { Text = $"{i + 1}. {d.Name}", FontWeight = FontWeights.SemiBold });
            var label = new TextBlock { Text = d.ScreensLabel, Foreground = Brushes.DimGray };
            Grid.SetColumn(label, 1);
            content.Children.Add(label);
            DifficultyButtons.Children.Add(new Button { Content = content, Tag = d });
        }
    }

    private void Difficulty_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Difficulty d })
            StartGame(d);
    }

    /// <summary>Меню выбора сложности; на фоне — живой экран-заставка.</summary>
    private void ShowMenu()
    {
        _inMenu = true;
        Sound.StopAll();
        ResetState(new World(Environment.TickCount, 1));
        _victoryScreen.Hide();
        _defeatScreen.Hide();
        MenuOverlay.Visibility = Visibility.Visible;
        DifficultyText.Text = "";
        Dispatcher.BeginInvoke(() => (DifficultyButtons.Children[0] as Button)?.Focus(),
            System.Windows.Threading.DispatcherPriority.Input);
    }

    private void StartGame(Difficulty d)
    {
        _difficulty = d;
        NewGame();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // F11 или Alt+Enter — переключение полноэкранного режима (в любом состоянии игры).
        if (e.Key == Key.F11 || (e.Key == Key.System && e.SystemKey == Key.Enter))
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }

        // M — включить / выключить звук (тоже в любом состоянии игры).
        if (e.Key == Key.M)
        {
            if (!e.IsRepeat)
            {
                Sound.Muted = !Sound.Muted;
                SoundText.Text = Sound.Muted ? "Звук: выкл" : "Звук: вкл";
            }
            e.Handled = true;
            return;
        }

        if (_inMenu)
        {
            // Быстрый выбор сложности клавишами 1–5.
            int idx = e.Key is >= Key.D1 and <= Key.D5 ? e.Key - Key.D1
                : e.Key is >= Key.NumPad1 and <= Key.NumPad5 ? e.Key - Key.NumPad1
                : -1;
            if (idx >= 0)
            {
                StartGame(Difficulties[idx]);
                e.Handled = true;
            }
            return;
        }

        if (e.Key == Key.R)
        {
            NewGame();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ShowMenu();
            e.Handled = true;
        }
        else if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right)
        {
            // Стрелки управляют героем и не должны двигать фокус по кнопкам окна.
            e.Handled = true;
        }
    }

    /// <summary>Новая игра с текущей сложностью: число экранов — случайное в диапазоне уровня.</summary>
    private void NewGame()
    {
        int screens = _rnd.Next(_difficulty.MinScreens, _difficulty.MaxScreens + 1);
        _inMenu = false;
        MenuOverlay.Visibility = Visibility.Collapsed;
        ResetState(new World(Environment.TickCount, screens));
        DifficultyText.Text = $"Сложность: {_difficulty.Name} ({_world.Screens.Count} экр.)";
        Sound.StopAll();
        Sound.Play(Sfx.Start);
        Focus();
    }

    private void ResetState(World world)
    {
        _world = world;
        _score = 0;
        _nextLifeAt = PointsPerLife;
        _collected = 0;
        _lives = StartLives;
        _health = MaxHealth;
        _won = false;
        _gameOver = false;
        _invulnerable = 0;
        _bx = W / 2;
        _by = H / 2;
        _angle = 0;
        _bug.Root.Opacity = 1;
        _victoryScreen.Hide();
        _defeatScreen.Hide();
        EnterScreen(_world.Get(0, 0)!);
        _bug.Update(_bx, _by, _angle, 0, false);
    }

    private bool HasNeighbor(int dx, int dy) => _world.Get(_current.GX + dx, _current.GY + dy) != null;

    private void EnterScreen(MapScreen screen)
    {
        _current = screen;
        screen.Visited = true;

        Art.BuildBackground(_bgLayer, screen,
            openL: HasNeighbor(-1, 0), openR: HasNeighbor(1, 0),
            openU: HasNeighbor(0, -1), openD: HasNeighbor(0, 1));

        // Трава: показываем только не собранную. Визуал строится из зерна экрана — выглядит так же при возврате.
        _grassLayer.Children.Clear();
        _grassVisuals.Clear();
        var rnd = new Random(screen.Seed ^ 0x5A5A5A);
        foreach (var g in screen.Grass)
        {
            var visual = Art.CreateGrass(g, rnd);
            double phase = rnd.NextDouble() * Math.PI * 2;
            if (g.Collected)
                continue;

            var sway = new RotateTransform();
            visual.RenderTransform = sway;
            Canvas.SetLeft(visual, g.X);
            Canvas.SetTop(visual, g.Y);
            _grassLayer.Children.Add(visual);
            _grassVisuals[g] = (visual, sway, phase);
        }

        // Распылители (собранные не показываем).
        _sprayVisuals.Clear();
        foreach (var sp in screen.Sprays.Where(sp => !sp.Collected))
        {
            var (visual, halo) = Art.CreateSpray();
            Canvas.SetLeft(visual, sp.X);
            Canvas.SetTop(visual, sp.Y);
            _grassLayer.Children.Add(visual);
            _sprayVisuals[sp] = (visual, halo);
        }

        // Муравьи: продолжают с того места, где были, когда герой ушёл с экрана.
        _antLayer.Children.Clear();
        _antVisuals.Clear();
        foreach (var ant in screen.Ants)
        {
            var av = new AntVisual();
            av.Update(ant.X, ant.Y, ant.Angle, ant.WalkPhase);
            _antLayer.Children.Add(av.Root);
            _antVisuals[ant] = av;
        }

        _fxLayer.Children.Clear();
        _floats.Clear();
        _fade = 0.6;

        // Короткая защита при входе, чтобы муравей у края не «встречал» героя сразу.
        _invulnerable = Math.Max(_invulnerable, EnterInvulnerability);

        DrawMiniMap();
        UpdateHud();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return;
        double dt = _lastFrame == TimeSpan.Zero ? 0 : (now - _lastFrame).TotalSeconds;
        _lastFrame = now;
        dt = Math.Min(dt, 0.05);
        _time += dt;

        if (Playing)
            UpdateBug(dt);
        UpdateAnts(dt);
        if (Playing)
            CheckAntHits();
        UpdateEffects(dt);
        _victoryScreen.Update(dt);
        _defeatScreen.Update(dt);
        UpdatePanelsTransparency(dt);
    }

    /// <summary>
    /// Игровые панели (информация, мини-карта, подсказка) становятся прозрачными,
    /// когда божья коровка заходит под них, — чтобы её и траву было видно.
    /// </summary>
    private void UpdatePanelsTransparency(double dt)
    {
        foreach (FrameworkElement panel in new FrameworkElement[] { HudPanel, MapPanel, HintText })
        {
            bool overlaps = false;
            if (!_inMenu && panel.IsVisible)
            {
                var bounds = panel.TransformToVisual(GameCanvas)
                    .TransformBounds(new Rect(panel.RenderSize));
                double cx = Math.Clamp(_bx, bounds.Left, bounds.Right);
                double cy = Math.Clamp(_by, bounds.Top, bounds.Bottom);
                double dx = _bx - cx, dy = _by - cy;
                overlaps = dx * dx + dy * dy < BugVisualRadius * BugVisualRadius;
            }

            double target = overlaps ? PanelFadedOpacity : 1.0;
            panel.Opacity += (target - panel.Opacity) * Math.Min(1, dt * 10);
        }
    }

    private static bool IsDown(Key a, Key b) => Keyboard.IsKeyDown(a) || Keyboard.IsKeyDown(b);

    private void UpdateBug(double dt)
    {
        bool openL = HasNeighbor(-1, 0), openR = HasNeighbor(1, 0);
        bool openU = HasNeighbor(0, -1), openD = HasNeighbor(0, 1);

        bool active = IsActive;
        bool left = active && IsDown(Key.Left, Key.A);
        bool right = active && IsDown(Key.Right, Key.D);
        bool forward = active && IsDown(Key.Up, Key.W);

        // ← → меняют угол поворота, ↑ — движение вперёд по направлению взгляда.
        if (left && !right) _angle -= TurnSpeed * dt;
        if (right && !left) _angle += TurnSpeed * dt;
        _angle = (_angle % 360 + 360) % 360;

        bool moving = false;
        if (forward)
        {
            double rad = _angle * Math.PI / 180;
            double oldX = _bx, oldY = _by;
            _bx += Math.Sin(rad) * Speed * dt;
            _by -= Math.Cos(rad) * Speed * dt;
            ResolveRockCollisions();
            moving = Math.Abs(_bx - oldX) + Math.Abs(_by - oldY) > 0.01;
        }

        if (moving || left != right)
        {
            int step = (int)(_walkPhase / Math.PI);
            _walkPhase += dt * 20;
            if ((int)(_walkPhase / Math.PI) != step)
                Sound.Play(Sfx.Step, 0.25, 0.85 + _rnd.NextDouble() * 0.3);
        }

        // Закрытые края — изгородь.
        if (!openL) _bx = Math.Max(_bx, WallMargin);
        if (!openR) _bx = Math.Min(_bx, W - WallMargin);
        if (!openU) _by = Math.Max(_by, WallMargin);
        if (!openD) _by = Math.Min(_by, H - WallMargin);

        // Переход на соседний экран, когда центр героя пересёк край.
        MapScreen? next = null;
        if (_bx < 0 && openL) { next = _world.Get(_current.GX - 1, _current.GY); _bx = W - BugRadius; }
        else if (_bx > W && openR) { next = _world.Get(_current.GX + 1, _current.GY); _bx = BugRadius; }
        else if (_by < 0 && openU) { next = _world.Get(_current.GX, _current.GY - 1); _by = H - BugRadius; }
        else if (_by > H && openD) { next = _world.Get(_current.GX, _current.GY + 1); _by = BugRadius; }

        if (next != null)
        {
            EnterScreen(next);
            Sound.Play(Sfx.Screen, 0.5);
            // Если на новом экране с этой стороны изгородь (угловой переход) — поправим позицию.
            _bx = Math.Clamp(_bx, HasNeighbor(-1, 0) ? BugRadius : WallMargin, HasNeighbor(1, 0) ? W - BugRadius : W - WallMargin);
            _by = Math.Clamp(_by, HasNeighbor(0, -1) ? BugRadius : WallMargin, HasNeighbor(0, 1) ? H - BugRadius : H - WallMargin);
        }

        _bug.Update(_bx, _by, _angle, _walkPhase, moving || left != right);

        // Сбор травы
        foreach (var g in _current.Grass)
        {
            if (g.Collected) continue;
            double gx = g.X - _bx, gy = g.Y - 8 - _by;
            if (gx * gx + gy * gy < PickRadius * PickRadius)
                Collect(g);
        }

        // Сбор распылителей
        foreach (var sp in _current.Sprays)
        {
            if (sp.Collected) continue;
            double sx = sp.X - _bx, sy = sp.Y - 16 - _by;
            if (sx * sx + sy * sy < PickRadius * PickRadius)
                CollectSpray(sp);
        }
    }

    /// <summary>Распылитель уничтожает одного муравья: ближайшего на этом экране, иначе — на ближайшем экране карты.
    /// Если муравьёв не осталось, распылитель всё равно тратится и отнимает очки и HP.</summary>
    private void CollectSpray(SprayItem sp)
    {
        sp.Collected = true;
        Sound.Play(Sfx.Spray);
        if (_sprayVisuals.Remove(sp, out var v))
            _grassLayer.Children.Remove(v.visual);

        string message;
        if (_current.Ants.Count > 0)
        {
            var ant = _current.Ants.MinBy(a => World.Dist(a.X, a.Y, _bx, _by))!;
            _current.Ants.Remove(ant);
            if (_antVisuals.Remove(ant, out var av))
                _antLayer.Children.Remove(av.Root);
            AddPuff(ant.X, ant.Y);
            message = "Муравей уничтожен!";
        }
        else
        {
            var target = _world.Screens.Values
                .Where(s => s.Ants.Count > 0)
                .MinBy(s => Math.Abs(s.GX - _current.GX) + Math.Abs(s.GY - _current.GY));
            if (target != null)
            {
                target.Ants.RemoveAt(_rnd.Next(target.Ants.Count));
                message = $"Муравей на экране ({target.GX}, {target.GY}) уничтожен!";
            }
            else
            {
                message = "Муравьёв больше нет!";
            }
        }

        AddFloat(message, sp.X - 70, sp.Y - 50, 18, Brushes.LightSkyBlue);

        // Использование распылителя отнимает здоровье; при нуле и ниже — минус жизнь.
        // Распылитель стоит очков (не ниже нуля) и здоровья.
        int penalty = Math.Min(SprayScoreCost, _score);
        _score -= penalty;
        if (penalty > 0)
            AddFloat($"−{penalty} очков", _bx + 18, _by - 52, 18, Brushes.Gold);

        _health -= SprayHealthCost;
        AddFloat($"−{SprayHealthCost} HP", _bx + 18, _by - 30, 18, Brushes.Orange);
        if (_health <= 0)
        {
            LoseLife();
            if (!_gameOver)
                _health = MaxHealth;
        }
        UpdateHud();
    }

    /// <summary>Потеря одной жизни: короткая неуязвимость, а при нуле жизней — конец игры.</summary>
    private void LoseLife()
    {
        _lives--;
        Sound.Play(Sfx.Hurt);
        _invulnerable = HitInvulnerability;
        AddFloat("−1 ♥", _bx - 18, _by - 60, 22, Brushes.Red);
        UpdateHud();
        if (_lives <= 0)
            GameOver();
    }

    /// <summary>Облачко яда на месте уничтоженного муравья.</summary>
    private void AddPuff(double x, double y)
    {
        var brush = new RadialGradientBrush(Color.FromArgb(220, 200, 235, 255), Color.FromArgb(0, 200, 235, 255));
        brush.Freeze();
        var puff = new Ellipse
        {
            Width = 60, Height = 60, Fill = brush,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(0.3, 0.3),
        };
        Canvas.SetLeft(puff, x - 30);
        Canvas.SetTop(puff, y - 30);
        _fxLayer.Children.Add(puff);

        var duration = TimeSpan.FromSeconds(0.7);
        var grow = new System.Windows.Media.Animation.DoubleAnimation(0.3, 1.6, duration);
        var fade = new System.Windows.Media.Animation.DoubleAnimation(1, 0, duration);
        fade.Completed += (_, _) => _fxLayer.Children.Remove(puff);
        puff.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        puff.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        puff.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Камни непроходимы: выталкиваем героя по нормали, поэтому он скользит вдоль камня.</summary>
    private void ResolveRockCollisions()
    {
        foreach (var rock in _current.Rocks)
        {
            double minDist = rock.R + BugRadius;
            double ox = _bx - rock.X, oy = _by - rock.Y;
            double d = Math.Sqrt(ox * ox + oy * oy);
            if (d >= minDist)
                continue;
            if (d < 0.001)
            {
                ox = 0; oy = -1; d = 1;
            }
            _bx = rock.X + ox / d * minDist;
            _by = rock.Y + oy / d * minDist;
        }
    }

    /// <summary>Муравьи бродят в случайных направлениях, обходя камни и не покидая экран.</summary>
    private void UpdateAnts(double dt)
    {
        const double m = World.AntEdgeMargin;

        // Чем меньше травы осталось собрать, тем ближе муравьи подходят к божьей коровке:
        // дальше этой дистанции муравей целенаправленно идёт к герою, ближе — бродит как обычно.
        double progress = _world.TotalGrass == 0 ? 0 : (double)_collected / _world.TotalGrass;
        double approach = AntApproachNear + (AntApproachFar - AntApproachNear) * (1 - progress);
        double speedK = 1 + AntMaxSpeedBoost * progress;

        foreach (var ant in _current.Ants)
        {
            ant.ChaseCooldown -= dt;
            double toBugX = _bx - ant.X, toBugY = _by - ant.Y;
            bool chasing = Playing && progress > 0 && ant.ChaseCooldown <= 0
                           && toBugX * toBugX + toBugY * toBugY > approach * approach;

            ant.TurnTimer -= dt;
            if (chasing && ant.TurnTimer > 0.4)
                ant.TurnTimer = 0;   // только что начал преследование — сразу поворачивает к герою
            if (ant.TurnTimer <= 0)
            {
                if (chasing)
                {
                    // Курс на героя с небольшим «рысканием», чтобы движение выглядело живым.
                    double toBug = Math.Atan2(toBugX, -toBugY) * 180 / Math.PI;
                    ant.TargetAngle = toBug + (_rnd.NextDouble() - 0.5) * 40;
                    ant.TurnTimer = 0.25 + _rnd.NextDouble() * 0.15;   // не больше 0.4 — см. проверку выше
                }
                else
                {
                    ant.TargetAngle = ant.Angle + (_rnd.NextDouble() - 0.5) * 240;
                    ant.TurnTimer = 1 + _rnd.NextDouble() * 2.5;
                }
            }

            double diff = ((ant.TargetAngle - ant.Angle) % 360 + 540) % 360 - 180;
            double turn = Math.Clamp(diff, -AntTurnSpeed * dt, AntTurnSpeed * dt);
            ant.Angle = ((ant.Angle + turn) % 360 + 360) % 360;

            double rad = ant.Angle * Math.PI / 180;
            double nx = ant.X + Math.Sin(rad) * ant.Speed * speedK * dt;
            double ny = ant.Y - Math.Cos(rad) * ant.Speed * speedK * dt;

            bool blocked = nx < m || nx > W - m || ny < m || ny > H - m
                           || _current.Rocks.Any(r => World.Dist(r.X, r.Y, nx, ny) < r.R + AntRadius);

            if (blocked)
            {
                // Упёрся — разворачивается в случайную сторону (новую цель ставим, только когда закончил прошлый поворот).
                if (Math.Abs(diff) < 10)
                {
                    ant.TargetAngle = ant.Angle + 180 + (_rnd.NextDouble() - 0.5) * 120;
                    ant.TurnTimer = 1 + _rnd.NextDouble() * 1.5;
                    ant.ChaseCooldown = ant.TurnTimer;   // сначала обойти препятствие, потом снова преследовать
                }
            }
            else
            {
                ant.X = nx;
                ant.Y = ny;
            }

            ant.WalkPhase += dt * ant.Speed * speedK * 0.25;
            if (_antVisuals.TryGetValue(ant, out var av))
                av.Update(ant.X, ant.Y, ant.Angle, ant.WalkPhase);
        }
    }

    private void CheckAntHits()
    {
        if (_invulnerable > 0)
            return;

        foreach (var ant in _current.Ants)
        {
            double dx = ant.X - _bx, dy = ant.Y - _by;
            double hit = BugRadius + AntRadius;
            if (dx * dx + dy * dy >= hit * hit)
                continue;

            // Муравей, ужаливший героя, разворачивается и уходит.
            ant.TargetAngle = ant.Angle + 180;
            ant.TurnTimer = 2;
            ant.ChaseCooldown = 2.5;

            LoseLife();
            return;
        }
    }

    private void GameOver()
    {
        _gameOver = true;
        Sound.Play(Sfx.Defeat);
        _bug.Root.Opacity = 1;
        _bug.Update(_bx, _by, _angle, 0, false);
        _defeatScreen.Show(_score, 0, _world.Screens.Count, _collected, _world.TotalGrass);
    }

    private void Collect(GrassItem g)
    {
        g.Collected = true;
        _score += g.Points;
        Sound.Play(g.Points >= 5 ? Sfx.PickRare : Sfx.Pick, 0.8, 0.94 + _rnd.NextDouble() * 0.12);

        // Бонусная жизнь за каждые 50 очков. Порог только растёт, поэтому после штрафа
        // за распылитель уже полученный бонус повторно не выдаётся.
        while (_score >= _nextLifeAt)
        {
            _lives++;
            _nextLifeAt += PointsPerLife;
            Sound.Play(Sfx.ExtraLife);
            AddFloat("+1 ♥", _bx - 18, _by - 60, 24, Brushes.HotPink);
        }
        _collected++;

        if (_grassVisuals.Remove(g, out var v))
            _grassLayer.Children.Remove(v.visual);

        AddFloat("+" + g.Points, g.X - 10, g.Y - 30, g.Points >= 5 ? 24 : 18,
            g.Points >= 5 ? Brushes.Gold : Brushes.White);

        UpdateHud();
        DrawMiniMap();

        if (_collected >= _world.TotalGrass)
        {
            _won = true;
            Sound.Play(Sfx.Victory);
            _victoryScreen.Show(_score, _lives, _world.Screens.Count, _collected, _world.TotalGrass);
        }
    }

    private void AddFloat(string text, double x, double y, double size, Brush brush)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = FontWeights.Bold,
            Foreground = brush,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 1 },
        };
        _fxLayer.Children.Add(tb);
        _floats.Add((tb, x, y, 1.0));
    }

    private void UpdateEffects(double dt)
    {
        foreach (var (_, (visual, sway, phase)) in _grassVisuals)
            sway.Angle = Math.Sin(_time * 2.2 + phase) * 5;

        for (int i = _floats.Count - 1; i >= 0; i--)
        {
            var (text, x, y, life) = _floats[i];
            life -= dt * 1.2;
            y -= dt * 40;
            if (life <= 0)
            {
                _fxLayer.Children.Remove(text);
                _floats.RemoveAt(i);
                continue;
            }
            text.Opacity = life;
            Canvas.SetLeft(text, x);
            Canvas.SetTop(text, y);
            _floats[i] = (text, x, y, life);
        }

        // Пульсация ореола распылителей.
        foreach (var (_, (_, halo)) in _sprayVisuals)
            halo.Opacity = 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(_time * 4));

        // Мигание героя во время неуязвимости.
        if (Playing)
        {
            _invulnerable = Math.Max(0, _invulnerable - dt);
            _bug.Root.Opacity = _invulnerable > 0 && (int)(_time * 10) % 2 == 0 ? 0.35 : 1;
        }

        _fade = Math.Max(0, _fade - dt * 3);
        _fadeRect.Opacity = _fade;
        _fadeRect.Visibility = _fade > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateHud()
    {
        ScoreText.Text = $"Очки: {_score}";
        int lives = Math.Max(0, _lives);
        LivesText.Text = lives <= 6
            ? "Жизни: " + new string('♥', lives) + new string('♡', Math.Max(0, StartLives - lives))
            : $"Жизни: ♥ × {lives}";
        int hp = Math.Clamp(_health, 0, MaxHealth);
        HpText.Text = $"{hp} / {MaxHealth}";
        HpFill.Width = 148.0 * hp / MaxHealth;
        HpFill.Background = hp > 50 ? Art.Frozen(Color.FromRgb(76, 196, 76))
            : hp > 25 ? Art.Frozen(Color.FromRgb(230, 190, 40))
            : Art.Frozen(Color.FromRgb(220, 60, 50));
        GrassText.Text = $"Трава: {_collected} / {_world.TotalGrass}";
        AntsText.Text = $"Муравьёв на карте: {_world.TotalAnts}";
        ScreenText.Text = $"Экран ({_current.GX}, {_current.GY}) — осталось: {_current.Remaining}";
    }

    /// <summary>Мини-карта: посещённые экраны и их неизведанные соседи («туман»).</summary>
    private void DrawMiniMap()
    {
        MiniMap.Children.Clear();

        var known = new HashSet<(int, int)>();
        foreach (var s in _world.Screens.Values.Where(s => s.Visited))
        {
            known.Add((s.GX, s.GY));
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                if (_world.Screens.ContainsKey((s.GX + dx, s.GY + dy)))
                    known.Add((s.GX + dx, s.GY + dy));
        }

        int minX = _world.Screens.Keys.Min(k => k.x), maxX = _world.Screens.Keys.Max(k => k.x);
        int minY = _world.Screens.Keys.Min(k => k.y), maxY = _world.Screens.Keys.Max(k => k.y);
        int cols = maxX - minX + 1, rows = maxY - minY + 1;
        double cell = Math.Min(MiniMap.Width / cols, MiniMap.Height / rows / (2.0 / 3.0));
        cell = Math.Min(cell, 24);
        double cw = cell, ch = cell * 2 / 3;
        double ox = (MiniMap.Width - cols * cw) / 2, oy = (MiniMap.Height - rows * ch) / 2;

        foreach (var (x, y) in known)
        {
            var s = _world.Screens[(x, y)];
            // Серый — ещё не заходил, жёлтый — есть несобранная трава, зелёный — вся трава собрана.
            Brush fill = !s.Visited
                ? Art.Frozen(Color.FromRgb(130, 130, 130))
                : s.Remaining > 0
                    ? Art.Frozen(Color.FromRgb(235, 200, 40))
                    : Art.Frozen(Color.FromRgb(60, 190, 70));
            var r = new Rectangle
            {
                Width = cw - 2,
                Height = ch - 2,
                Fill = fill,
                Stroke = s == _current ? Brushes.Red : Art.Frozen(Color.FromArgb(120, 255, 255, 255)),
                StrokeThickness = s == _current ? 2 : 0.5,
            };
            Canvas.SetLeft(r, ox + (x - minX) * cw + 1);
            Canvas.SetTop(r, oy + (y - minY) * ch + 1);
            MiniMap.Children.Add(r);
        }
    }
}
