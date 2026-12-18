namespace LadybugGame;

/// <summary>Пучок травы на экране карты.</summary>
public sealed class GrassItem
{
    public double X { get; init; }
    public double Y { get; init; }

    /// <summary>0 — короткая трава, 1 — высокая трава, 2 — клевер.</summary>
    public int Kind { get; init; }

    public bool Collected { get; set; }

    public int Points => Kind switch
    {
        0 => 1,
        1 => 2,
        _ => 5,
    };
}

/// <summary>Распылитель от муравьёв: при сборе с карты исчезает один муравей.</summary>
public sealed class SprayItem
{
    public double X { get; init; }
    public double Y { get; init; }
    public bool Collected { get; set; }
}

/// <summary>Камень — непроходимое препятствие (коллизия — круг).</summary>
public sealed class Rock
{
    public double X { get; init; }
    public double Y { get; init; }
    public double R { get; init; }
}

/// <summary>Муравей — бродит по экрану в случайных направлениях. Состояние хранится в экране.</summary>
public sealed class Ant
{
    public double X { get; set; }
    public double Y { get; set; }

    /// <summary>Угол в градусах: 0 — вверх, по часовой стрелке.</summary>
    public double Angle { get; set; }

    public double TargetAngle { get; set; }
    public double Speed { get; set; }

    /// <summary>Сколько секунд осталось до смены направления.</summary>
    public double TurnTimer { get; set; }

    public double WalkPhase { get; set; }

    /// <summary>Сколько секунд муравей не преследует героя (обходит камень или уходит после укуса).</summary>
    public double ChaseCooldown { get; set; }
}

/// <summary>Один экран карты.</summary>
public sealed class MapScreen
{
    public MapScreen(int gx, int gy, int seed)
    {
        GX = gx;
        GY = gy;
        Seed = seed;
    }

    public int GX { get; }
    public int GY { get; }

    /// <summary>Зерно для стабильной генерации декораций экрана.</summary>
    public int Seed { get; }

    public bool Visited { get; set; }

    public List<GrassItem> Grass { get; } = new();

    public List<Rock> Rocks { get; } = new();

    public List<Ant> Ants { get; } = new();

    public List<SprayItem> Sprays { get; } = new();

    public int Remaining => Grass.Count(g => !g.Collected);
}

/// <summary>Карта — случайно сгенерированная связная совокупность экранов на сетке.</summary>
public sealed class World
{
    public const double ScreenW = 960;
    public const double ScreenH = 640;

    private static readonly (int dx, int dy)[] Dirs = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    public Dictionary<(int x, int y), MapScreen> Screens { get; } = new();

    public int TotalGrass { get; }

    public World(int seed, int screenCount)
    {
        var rnd = new Random(seed);

        // Наращиваем карту от стартового экрана: берём случайный существующий экран
        // и пристраиваем к нему соседа в случайном направлении. Карта всегда связная.
        var cells = new List<(int x, int y)> { (0, 0) };
        Screens[(0, 0)] = new MapScreen(0, 0, rnd.Next());

        while (Screens.Count < screenCount)
        {
            // Чаще растим от недавно добавленных экранов — получаются «коридоры» и ответвления.
            int idx = rnd.NextDouble() < 0.6
                ? Math.Max(0, cells.Count - 1 - rnd.Next(Math.Min(3, cells.Count)))
                : rnd.Next(cells.Count);
            var (x, y) = cells[idx];
            var (dx, dy) = Dirs[rnd.Next(Dirs.Length)];
            var next = (x + dx, y + dy);
            if (Screens.ContainsKey(next))
                continue;

            Screens[next] = new MapScreen(next.Item1, next.Item2, rnd.Next());
            cells.Add(next);
        }

        foreach (var screen in Screens.Values)
        {
            bool isStart = screen.GX == 0 && screen.GY == 0;
            GenerateRocks(screen, rnd, isStart);
            GenerateGrass(screen, rnd, isStart);
            GenerateAnts(screen, rnd, isStart);
        }

        TotalGrass = Screens.Values.Sum(s => s.Grass.Count);
        GenerateSprays(rnd);
    }

    /// <summary>Сколько муравьёв осталось на всей карте.</summary>
    public int TotalAnts => Screens.Values.Sum(s => s.Ants.Count);

    /// <summary>Габариты рисунка распылителя (с ореолом) относительно основания.</summary>
    public static readonly (double halfW, double up, double down) SprayBounds = (22, 44, 6);

    /// <summary>
    /// Распылители — редкость: один на 10 пучков травы (не меньше одного на карту).
    /// Раскладываются по случайным экранам, не перекрывая камни и траву.
    /// </summary>
    private void GenerateSprays(Random rnd)
    {
        int count = Math.Max(1, (int)Math.Round(TotalGrass / 10.0));
        var screens = Screens.Values.ToList();
        var (halfW, up, down) = SprayBounds;
        const double edge = 34;

        for (int attempt = 0; attempt < count * 200 && screens.Sum(s => s.Sprays.Count) < count; attempt++)
        {
            var screen = screens[rnd.Next(screens.Count)];
            bool isStart = screen.GX == 0 && screen.GY == 0;

            double x = edge + halfW + rnd.NextDouble() * (ScreenW - 2 * (edge + halfW));
            double y = edge + up + rnd.NextDouble() * (ScreenH - 2 * edge - up - down);

            if (isStart && Math.Abs(x - ScreenW / 2) < 70 && Math.Abs(y - ScreenH / 2) < 70)
                continue;
            if (screen.Rocks.Any(o => BoxOverlapsRock(x, y, SprayBounds, o) || Dist(o.X, o.Y, x, y) < o.R + 34))
                continue;
            if (screen.Grass.Any(g => BoxesOverlap(x, y, SprayBounds, g.X, g.Y, GrassBounds(g.Kind))))
                continue;
            if (screen.Sprays.Any(o => Dist(o.X, o.Y, x, y) < 80))
                continue;

            screen.Sprays.Add(new SprayItem { X = x, Y = y });
        }
    }

    private static bool BoxesOverlap(double x1, double y1, (double halfW, double up, double down) b1,
                                     double x2, double y2, (double halfW, double up, double down) b2)
    {
        const double gap = 6;
        return x1 - b1.halfW < x2 + b2.halfW + gap && x2 - b2.halfW < x1 + b1.halfW + gap
            && y1 - b1.up < y2 + b2.down + gap && y2 - b2.up < y1 + b1.down + gap;
    }

    public MapScreen? Get(int x, int y) => Screens.GetValueOrDefault((x, y));

    /// <summary>
    /// Камни ставятся с зазорами, в которые всегда пролезает герой: между камнями, между камнем и краем.
    /// Поэтому камни не образуют сплошных стен и не перекрывают проходы на соседние экраны.
    /// </summary>
    private static void GenerateRocks(MapScreen screen, Random rnd, bool isStart)
    {
        const double edgeGap = 80;   // от края экрана до края камня
        const double rockGap = 50;   // между краями камней (герой — 32 px в диаметре)
        int count = rnd.Next(7, 13);

        for (int attempt = 0; attempt < 800 && screen.Rocks.Count < count; attempt++)
        {
            double r = 16 + rnd.NextDouble() * 26;
            double x = edgeGap + r + rnd.NextDouble() * (ScreenW - 2 * (edgeGap + r));
            double y = edgeGap + r + rnd.NextDouble() * (ScreenH - 2 * (edgeGap + r));

            if (isStart && Math.Abs(x - ScreenW / 2) < r + 60 && Math.Abs(y - ScreenH / 2) < r + 60)
                continue;

            if (screen.Rocks.Any(o => Dist(o.X, o.Y, x, y) < o.R + r + rockGap))
                continue;

            screen.Rocks.Add(new Rock { X = x, Y = y, R = r });
        }
    }

    public const double AntEdgeMargin = 60;

    private static void GenerateAnts(MapScreen screen, Random rnd, bool isStart)
    {
        int count = isStart ? 1 : rnd.Next(1, 4);
        for (int attempt = 0; attempt < 300 && screen.Ants.Count < count; attempt++)
        {
            double x = AntEdgeMargin + rnd.NextDouble() * (ScreenW - 2 * AntEdgeMargin);
            double y = AntEdgeMargin + rnd.NextDouble() * (ScreenH - 2 * AntEdgeMargin);

            // На стартовом экране муравей не появляется рядом с героем.
            if (isStart && Dist(x, y, ScreenW / 2, ScreenH / 2) < 250)
                continue;

            if (screen.Rocks.Any(o => Dist(o.X, o.Y, x, y) < o.R + 20))
                continue;

            double angle = rnd.NextDouble() * 360;
            screen.Ants.Add(new Ant
            {
                X = x,
                Y = y,
                Angle = angle,
                TargetAngle = angle,
                Speed = 60 + rnd.NextDouble() * 50,
                TurnTimer = 0.5 + rnd.NextDouble() * 2,
            });
        }
    }

    public static double Dist(double x1, double y1, double x2, double y2) =>
        Math.Sqrt((x1 - x2) * (x1 - x2) + (y1 - y2) * (y1 - y2));

    /// <summary>
    /// Габариты рисунка травы относительно основания (X, Y): полуширина, высота вверх, запас вниз (тень).
    /// Должны покрывать то, что рисует <c>Art.CreateGrass</c>.
    /// </summary>
    public static (double halfW, double up, double down) GrassBounds(int kind) => kind switch
    {
        1 => (31, 46, 6),   // высокая трава с метёлками (наклон кончиков до ±27 + покачивание)
        2 => (17, 29, 6),   // клевер
        _ => (20, 26, 6),   // короткая трава
    };

    /// <summary>Видимый радиус камня (неровный контур и тень выходят за круг коллизии).</summary>
    public static double RockVisualRadius(Rock r) => r.R * 1.1 + 3.5 + 9;

    /// <summary>Пересекается ли прямоугольник травы с видимым кругом камня (с небольшим зазором).</summary>
    private static bool GrassOverlapsRock(double x, double y, int kind, Rock rock) =>
        BoxOverlapsRock(x, y, GrassBounds(kind), rock);

    /// <summary>Пересекается ли прямоугольник рисунка с видимым кругом камня (с небольшим зазором).</summary>
    private static bool BoxOverlapsRock(double x, double y, (double halfW, double up, double down) bounds, Rock rock)
    {
        const double gap = 4;
        var (halfW, up, down) = bounds;
        double left = x - halfW, right = x + halfW, top = y - up, bottom = y + down;
        double cx = Math.Clamp(rock.X, left, right);
        double cy = Math.Clamp(rock.Y, top, bottom);
        return Dist(cx, cy, rock.X, rock.Y) < RockVisualRadius(rock) + gap;
    }

    private static void GenerateGrass(MapScreen screen, Random rnd, bool isStart)
    {
        const double edge = 34;      // рисунок травы не заходит на изгородь у края
        const double minDist = 55;
        int count = rnd.Next(8, 17);

        for (int attempt = 0; attempt < 1000 && screen.Grass.Count < count; attempt++)
        {
            double roll = rnd.NextDouble();
            int kind = roll < 0.55 ? 0 : roll < 0.88 ? 1 : 2;
            var (halfW, up, down) = GrassBounds(kind);

            double x = edge + halfW + rnd.NextDouble() * (ScreenW - 2 * (edge + halfW));
            double y = edge + up + rnd.NextDouble() * (ScreenH - 2 * edge - up - down);

            // Не кладём траву прямо под героя на старте.
            if (isStart && Math.Abs(x - ScreenW / 2) < 70 && Math.Abs(y - ScreenH / 2) < 70)
                continue;

            // Трава не накладывается на камни (по габаритам рисунков) и остаётся достижимой.
            if (screen.Rocks.Any(o => GrassOverlapsRock(x, y, kind, o) || Dist(o.X, o.Y, x, y) < o.R + 34))
                continue;

            if (screen.Grass.Any(g => Dist(g.X, g.Y, x, y) < minDist))
                continue;

            screen.Grass.Add(new GrassItem { X = x, Y = y, Kind = kind });
        }
    }
}
