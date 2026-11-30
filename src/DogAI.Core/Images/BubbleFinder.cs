namespace DogAI.Core.Images;

/// <summary>An empty bubble found in a picture: where it is in pixels and fractions, and its inside to paint and to write in.</summary>
/// <param name="X">The inside's bounding box in pixels.</param>
public sealed record FoundBubble(int X, int Y, int W, int H, LetteringBox Box, FoundInside Inside)
{
    /// <summary>The bubble as a piece of lettering: a speech bubble that is the picture's own, its words still to come.</summary>
    public LetteringPiece ToPiece() =>
        new(LetteringKind.Speech, LetteringShape.Found, Box, null, "", Lettering.UsualFont(LetteringKind.Speech), Inside: Inside);
}

/// <summary>
/// Finds the empty bubbles a picture model drew (M34 <b>Find bubbles</b>): large, light, flat areas inside a dark outline,
/// sized and shaped like a bubble. The rule is the one frozen in M34's trial (step 1, bar (b): 93.9% of the bubbles
/// counted by hand, 2 false boxes in 600 bubble pictures, none in 300 plain ones, 3 in 100 bright scenes), ported
/// unchanged: <b>change no number without scoring the trial's pictures again.</b> It works on raw RGBA bytes, as a canvas
/// gives them, so the page decodes the picture and DOG.ai's own code judges it. Nothing is sent anywhere.
/// <para>Measured only on pictures of 960 × 640 (PNG, and WebP at quality 90). <see cref="Step"/> and
/// <see cref="OutlineReach"/> are in pixels, so other sizes are untried.</para>
/// </summary>
public static class BubbleFinder
{
    // The trial's numbers (D:\dogai-b-data\m34\finder-frozen.cs.txt, frozen 2026-11-30 before the 20s were scored).
    public const int WhiteLevel = 175;          // luminance at or above counts as light (a bubble in a dim scene is grey)
    public const int WhiteSpread = 48;          // and max(r,g,b) - min(r,g,b) at most this (a warm light tints it)
    public const int Step = 5;                  // a light area grows only into neighbours this close in luminance (flat)
    public const int DarkLevel = 110;           // the outline: luminance at or below
    public const double MinArea = 0.016;        // the filled inside, as a share of the picture
    public const double MaxArea = 0.30;
    public const int OutlineReach = 6;          // how far past the inside's edge the outline may start
    public const double MinEnclosed = 0.72;     // share of the inside's edge with a dark outline beyond it
    public const double MinSolidity = 0.80;     // filled area / convex hull area
    public const double MinFill = 0.55;         // filled area / bounding box
    public const double MaxHoles = 0.35;        // scribbles: share of the filled inside that is not light
    public const double MaxBorderTouch = 0.25;  // share of the bounding box's sides that lie on the picture's edge
    public const double MaxAspect = 9;          // width / height, either way
    public const int ColourSpread = 60;         // a pixel this colourful (max - min of r, g, b) is coloured, not ink
    public const double MaxColoured = 0.005;    // share of the inside that is coloured: eyes and a mouth make a face, not a bubble

    /// <summary>
    /// How far the painted inside reaches past the light area, in pixels, into pixels that are not the dark outline: the
    /// anti-aliased fringe between the inside and its outline (not part of the trial's rule, which only judges).
    /// </summary>
    public const int PaintReach = 2;

    /// <summary>The largest picture judged, in pixels (2048 × 2048: about 55 MB of working arrays). A larger one must be made smaller first.</summary>
    public const int MaxPixels = 2048 * 2048;

    /// <summary>The bubbles found, in the order the trial's tool listed them (by their first pixel, row by row).</summary>
    public static IReadOnlyList<FoundBubble> Find(ReadOnlySpan<byte> rgba, int w, int h)
    {
        if (w < 1 || h < 1) throw new ArgumentException("The picture has no size.");
        if ((long)w * h > MaxPixels) throw new ArgumentException("The picture is too large to look for bubbles in.");
        if (rgba.Length != (long)w * h * 4) throw new ArgumentException("The picture's bytes don’t match its size.");
        var n = w * h;
        var white = new bool[n];
        var lumOf = new short[n];
        var spreadOf = new byte[n];
        var dark = new bool[n];
        for (int i = 0, p = 0; i < n; i++, p += 4)
        {
            int r = rgba[p], g = rgba[p + 1], b = rgba[p + 2];
            var lum = (299 * r + 587 * g + 114 * b) / 1000;
            var spread = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            white[i] = lum >= WhiteLevel && spread <= WhiteSpread;
            dark[i] = lum <= DarkLevel;
            lumOf[i] = (short)lum;
            spreadOf[i] = (byte)spread;
        }
        var label = new int[n];
        var found = new List<FoundBubble>();
        var queue = new int[n];
        var next = 0;
        for (var start = 0; start < n; start++)
        {
            if (!white[start] || label[start] != 0) continue;
            next++;
            int head = 0, tail = 0, minX = w, minY = h, maxX = 0, maxY = 0, count = 0;
            queue[tail++] = start; label[start] = next;
            while (head < tail)
            {
                var i = queue[head++]; count++;
                int x = i % w, y = i / w;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
                if (x > 0 && white[i - 1] && label[i - 1] == 0 && Math.Abs(lumOf[i - 1] - lumOf[i]) <= Step) { label[i - 1] = next; queue[tail++] = i - 1; }
                if (x < w - 1 && white[i + 1] && label[i + 1] == 0 && Math.Abs(lumOf[i + 1] - lumOf[i]) <= Step) { label[i + 1] = next; queue[tail++] = i + 1; }
                if (y > 0 && white[i - w] && label[i - w] == 0 && Math.Abs(lumOf[i - w] - lumOf[i]) <= Step) { label[i - w] = next; queue[tail++] = i - w; }
                if (y < h - 1 && white[i + w] && label[i + w] == 0 && Math.Abs(lumOf[i + w] - lumOf[i]) <= Step) { label[i + w] = next; queue[tail++] = i + w; }
            }
            if (count < MinArea * n * 0.5) continue; // too small even with its holes filled
            var inside = Judge(label, next, dark, spreadOf, w, h, minX, minY, maxX, maxY, count);
            if (inside is not null) found.Add(Describe(inside, dark, w, h, minX, minY, maxX - minX + 1, maxY - minY + 1));
        }
        return found;
    }

    /// <summary>The trial's judgement of one light area: its filled inside (a mask over its bounding box) when it is a bubble, else null.</summary>
    private static bool[]? Judge(int[] label, int id, bool[] dark, byte[] spreadOf, int w, int h, int minX, int minY, int maxX, int maxY, int whiteCount)
    {
        int bw = maxX - minX + 1, bh = maxY - minY + 1;
        // Fill the inside: a pixel of the box is inside when it is not reachable from the box's edge without crossing the area.
        var inside = new bool[bw * bh];
        var outside = new bool[bw * bh];
        var q = new Queue<int>();
        for (var x = 0; x < bw; x++) { Seed(x, 0); Seed(x, bh - 1); }
        for (var y = 0; y < bh; y++) { Seed(0, y); Seed(bw - 1, y); }
        while (q.Count > 0)
        {
            var k = q.Dequeue(); int x = k % bw, y = k / bw;
            if (x > 0) Seed(x - 1, y);
            if (x < bw - 1) Seed(x + 1, y);
            if (y > 0) Seed(x, y - 1);
            if (y < bh - 1) Seed(x, y + 1);
        }
        int filled = 0, coloured = 0;
        for (var k = 0; k < inside.Length; k++)
        {
            inside[k] = !outside[k];
            if (!inside[k]) continue;
            filled++;
            if (spreadOf[(minY + k / bw) * w + minX + k % bw] > ColourSpread) coloured++;
        }
        var total = (double)w * h;
        if (filled < MinArea * total || filled > MaxArea * total) return null;
        var holes = 1 - whiteCount / (double)filled;
        if (holes > MaxHoles) return null;
        if (coloured / (double)filled > MaxColoured) return null;
        var fill = filled / (double)(bw * bh);
        if (fill < MinFill) return null;
        var aspect = bw / (double)bh;
        if (aspect < 1 / MaxAspect || aspect > MaxAspect) return null;
        var border = (minX == 0 ? bh : 0) + (maxX == w - 1 ? bh : 0) + (minY == 0 ? bw : 0) + (maxY == h - 1 ? bw : 0);
        if (border / (2.0 * (bw + bh)) > MaxBorderTouch) return null;
        if (filled / HullArea(inside, bw, bh) < MinSolidity) return null;
        // Walk outward from each edge pixel of the inside; count it enclosed when a dark pixel comes within reach.
        int edge = 0, hit = 0;
        for (var y = 0; y < bh; y++)
            for (var x = 0; x < bw; x++)
            {
                if (!inside[y * bw + x]) continue;
                foreach (var (dx, dy) in Sides)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < bw && ny < bh && inside[ny * bw + nx]) continue;
                    edge++;
                    for (var s = 1; s <= OutlineReach; s++)
                    {
                        int gx = minX + x + dx * s, gy = minY + y + dy * s;
                        if (gx < 0 || gy < 0 || gx >= w || gy >= h) break;
                        if (dark[gy * w + gx]) { hit++; break; }
                    }
                }
            }
        var enclosed = edge == 0 ? 0 : hit / (double)edge;
        return enclosed < MinEnclosed ? null : inside;

        void Seed(int x, int y)
        {
            var k = y * bw + x;
            if (outside[k] || label[(minY + y) * w + minX + x] == id) return;
            outside[k] = true; q.Enqueue(k);
        }
    }

    private static readonly (int Dx, int Dy)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>Area of the convex hull of the inside's pixels (monotone chain over each row's two ends), as the trial measured it.</summary>
    private static double HullArea(bool[] inside, int bw, int bh)
    {
        var pts = new List<(long X, long Y)>();
        for (var y = 0; y < bh; y++)
        {
            int first = -1, last = -1;
            for (var x = 0; x < bw; x++) if (inside[y * bw + x]) { if (first < 0) first = x; last = x; }
            if (first < 0) continue;
            pts.Add((first, y)); pts.Add((last + 1, y)); pts.Add((first, y + 1)); pts.Add((last + 1, y + 1));
        }
        pts = pts.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (pts.Count < 3) return 1;
        static long Cross((long X, long Y) o, (long X, long Y) a, (long X, long Y) b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<(long X, long Y)>();
        foreach (var p in pts) { while (hull.Count >= 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1); hull.Add(p); }
        var lower = hull.Count + 1;
        for (var i = pts.Count - 2; i >= 0; i--) { var p = pts[i]; while (hull.Count >= lower && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1); hull.Add(p); }
        hull.RemoveAt(hull.Count - 1);
        double area = 0;
        for (var i = 0; i < hull.Count; i++) { var a = hull[i]; var b = hull[(i + 1) % hull.Count]; area += a.X * b.Y - b.X * a.Y; }
        return Math.Abs(area) / 2;
    }

    // ---- What is kept of a bubble found ----

    /// <summary>The bubble's boxes and its inside to paint (grown into the fringe, traced and simplified), all in fractions.</summary>
    private static FoundBubble Describe(bool[] inside, bool[] dark, int w, int h, int minX, int minY, int bw, int bh)
    {
        var text = LargestBox(inside, bw, bh);
        // The painted inside: the filled inside grown by PaintReach pixels into anything that is not the dark outline,
        // on a grid with a margin of PaintReach (and one more, so the trace always starts and ends outside).
        var m = PaintReach + 1;
        int gw = bw + 2 * m, gh = bh + 2 * m, gx0 = minX - m, gy0 = minY - m;
        var paint = new bool[gw * gh];
        var frontier = new List<int>();
        for (var y = 0; y < bh; y++)
            for (var x = 0; x < bw; x++)
                if (inside[y * bw + x]) { var k = (y + m) * gw + x + m; paint[k] = true; frontier.Add(k); }
        for (var reach = 0; reach < PaintReach; reach++)
        {
            var grown = new List<int>();
            foreach (var k in frontier)
            {
                int x = k % gw, y = k / gw;
                foreach (var (dx, dy) in Sides)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 1 || ny < 1 || nx >= gw - 1 || ny >= gh - 1) continue;
                    int px = gx0 + nx, py = gy0 + ny;
                    if (px < 0 || py < 0 || px >= w || py >= h) continue;
                    var nk = ny * gw + nx;
                    if (paint[nk] || dark[py * w + px]) continue;
                    paint[nk] = true;
                    grown.Add(nk);
                }
            }
            frontier = grown;
        }
        var outline = Simplify(Trace(paint, gw, gh))
            .Select(p => new LetteringPoint(Clamp((gx0 + p.X) / (double)w), Clamp((gy0 + p.Y) / (double)h)))
            .ToList();
        var box = new LetteringBox(minX / (double)w, minY / (double)h, bw / (double)w, bh / (double)h);
        var textBox = new LetteringBox((minX + text.X) / (double)w, (minY + text.Y) / (double)h, text.W / (double)w, text.H / (double)h);
        return new FoundBubble(minX, minY, bw, bh, box, new FoundInside(outline, textBox));
    }

    private static double Clamp(double v) => Math.Clamp(v, 0, 1);

    /// <summary>The largest axis-aligned rectangle of the mask (the words go there), by the usual histogram walk.</summary>
    public static (int X, int Y, int W, int H) LargestBox(bool[] mask, int bw, int bh)
    {
        var heights = new int[bw + 1];
        var stack = new int[bw + 1];
        (int X, int Y, int W, int H) best = (0, 0, 0, 0);
        long bestArea = 0;
        for (var y = 0; y < bh; y++)
        {
            for (var x = 0; x < bw; x++) heights[x] = mask[y * bw + x] ? heights[x] + 1 : 0;
            heights[bw] = 0;
            var top = 0;
            for (var x = 0; x <= bw; x++)
            {
                while (top > 0 && heights[stack[top - 1]] >= heights[x])
                {
                    var height = heights[stack[--top]];
                    var left = top == 0 ? 0 : stack[top - 1] + 1;
                    var width = x - left;
                    if ((long)height * width > bestArea)
                    {
                        bestArea = (long)height * width;
                        best = (left, y - height + 1, width, height);
                    }
                }
                stack[top++] = x;
            }
        }
        return best;
    }

    /// <summary>
    /// The outer edge of a 4-connected mask as a closed polygon on the pixels' corners, clockwise, one point where the edge
    /// turns. The mask's border cells must be empty. Walks with the inside on its right: straight on while the pixel ahead
    /// on the right is inside and the one on the left is not, left when both are, right otherwise.
    /// </summary>
    public static List<(int X, int Y)> Trace(bool[] mask, int gw, int gh)
    {
        var start = Array.IndexOf(mask, true);
        var points = new List<(int X, int Y)>();
        if (start < 0) return points;
        bool In(int x, int y) => x >= 0 && y >= 0 && x < gw && y < gh && mask[y * gw + x];
        int sx = start % gw, sy = start / gw;
        int vx = sx, vy = sy, dx = 1, dy = 0;
        var guard = 4 * (gw + 1) * (gh + 1);
        while (--guard > 0)
        {
            // The two pixels ahead of corner (vx, vy) heading (dx, dy): on the right and on the left.
            var (rx, ry, lx, ly) = (dx, dy) switch
            {
                (1, 0) => (vx, vy, vx, vy - 1),
                (0, 1) => (vx - 1, vy, vx, vy),
                (-1, 0) => (vx - 1, vy - 1, vx - 1, vy),
                _ => (vx, vy - 1, vx - 1, vy - 1),
            };
            bool right = In(rx, ry), left = In(lx, ly);
            int ndx, ndy;
            if (right && !left) (ndx, ndy) = (dx, dy);
            else if (right) (ndx, ndy) = (dy, -dx);   // turn left
            else (ndx, ndy) = (-dy, dx);              // turn right
            // Back at the start corner, about to set off east again: the loop is closed (the start was added first).
            if (points.Count > 0 && vx == sx && vy == sy && (ndx, ndy) == (1, 0)) break;
            if ((ndx, ndy) != (dx, dy) || points.Count == 0) points.Add((vx, vy));
            (dx, dy) = (ndx, ndy);
            vx += dx; vy += dy;
        }
        return points;
    }

    /// <summary>The polygon with points dropped while it stays within a pixel or so (Douglas–Peucker), at most <see cref="Lettering.MaxOutline"/> points.</summary>
    public static List<(double X, double Y)> Simplify(List<(int X, int Y)> polygon)
    {
        var pts = polygon.Select(p => ((double)p.X, (double)p.Y)).ToList();
        if (pts.Count <= 4) return pts;
        for (var tolerance = 0.75; ; tolerance *= 1.5)
        {
            // Split the closed loop at the first point and the point farthest from it.
            var far = 0;
            double farthest = -1;
            for (var i = 1; i < pts.Count; i++)
            {
                var d = Math.Pow(pts[i].Item1 - pts[0].Item1, 2) + Math.Pow(pts[i].Item2 - pts[0].Item2, 2);
                if (d > farthest) { farthest = d; far = i; }
            }
            var keep = new bool[pts.Count];
            keep[0] = keep[far] = true;
            Mark(pts, keep, 0, far, tolerance);
            Mark(pts, keep, far, pts.Count, tolerance);
            var result = pts.Where((_, i) => keep[i]).ToList();
            if (result.Count <= Lettering.MaxOutline) return result;
        }
    }

    private static void Mark(List<(double X, double Y)> pts, bool[] keep, int from, int to, double tolerance)
    {
        // Points strictly between from and to (to may be pts.Count, standing for point 0 again).
        var a = pts[from];
        var b = pts[to % pts.Count];
        double worst = -1;
        var at = -1;
        for (var i = from + 1; i < to; i++)
        {
            var d = Distance(pts[i], a, b);
            if (d > worst) { worst = d; at = i; }
        }
        if (at < 0 || worst <= tolerance) return;
        keep[at] = true;
        Mark(pts, keep, from, at, tolerance);
        Mark(pts, keep, at, to, tolerance);
    }

    private static double Distance((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        double vx = b.X - a.X, vy = b.Y - a.Y;
        var len = Math.Sqrt(vx * vx + vy * vy);
        if (len == 0) return Math.Sqrt(Math.Pow(p.X - a.X, 2) + Math.Pow(p.Y - a.Y, 2));
        return Math.Abs(vx * (a.Y - p.Y) - vy * (a.X - p.X)) / len;
    }
}
