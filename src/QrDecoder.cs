using System;
using System.Collections.Generic;
using System.Text;

namespace Offline2FA
{
    /// <summary>
    /// Reads QR codes from a grayscale image. Self-contained (no libraries, no network): finds the
    /// three finder patterns, samples the module grid, then decodes format information,
    /// Reed-Solomon error correction and the data segments. Several codes in one image are supported.
    /// </summary>
    static class QrDecoder
    {
        /// <summary>Returns the text of every QR code found, without duplicates.</summary>
        /// <param name="gray">Luminance per pixel (0 = black, 255 = white), row by row.</param>
        public static List<string> Decode(byte[] gray, int width, int height)
        {
            if (gray == null) throw new ArgumentNullException("gray");
            if (width <= 0 || height <= 0 || gray.Length < width * height) throw new ArgumentException("Bad image size.");

            var results = new List<string>();
            if (width < 21 || height < 21) return results;

            var image = new QrBitImage(width, height, Binarize(gray, width, height));
            Scan(image, results);
            if (results.Count == 0)
            {
                // Light modules on a dark background (for example a dark-themed page).
                image.Invert();
                Scan(image, results);
            }
            if (results.Count == 0 && Math.Max(width, height) <= 640)
            {
                // Tiny codes (one or two pixels per module) are easier to find when enlarged.
                const int factor = 3;
                byte[] big = Enlarge(gray, width, height, factor);
                image = new QrBitImage(width * factor, height * factor, Binarize(big, width * factor, height * factor));
                Scan(image, results);
            }
            return results;
        }

        static void Scan(QrBitImage image, List<string> results)
        {
            List<FinderPattern> centers = FinderPatternFinder.Find(image);
            if (centers.Count < 3) return;

            // Most confirmed first; cap the work on busy screens.
            centers.Sort(delegate(FinderPattern a, FinderPattern b) { return b.Count.CompareTo(a.Count); });
            if (centers.Count > 40) centers.RemoveRange(40, centers.Count - 40);

            // First pass: skip candidates whose timing patterns do not line up (fast on busy images).
            // Second pass, only if nothing was found: no timing check, so strongly tilted codes still
            // decode, but only among the best candidates to bound the work.
            int found = ScanTriples(image, centers, centers.Count, true, results);
            if (found == 0) ScanTriples(image, centers, Math.Min(centers.Count, 12), false, results);
        }

        static int ScanTriples(QrBitImage image, List<FinderPattern> centers, int count, bool quickCheck, List<string> results)
        {
            int found = 0;
            var used = new bool[count];
            for (int i = 0; i < count; i++)
                for (int j = i + 1; j < count; j++)
                    for (int k = j + 1; k < count; k++)
                    {
                        if (used[i] || used[j] || used[k]) continue;
                        FinderPattern[] ordered = OrderIfPlausible(centers[i], centers[j], centers[k]);
                        if (ordered == null) continue;
                        string text = Detector.TryDecode(image, ordered[0], ordered[1], ordered[2], quickCheck);
                        if (text == null) continue;
                        used[i] = used[j] = used[k] = true;
                        found++;
                        if (!results.Contains(text)) results.Add(text);
                    }
            return found;
        }

        /// <summary>
        /// Returns {bottomLeft, topLeft, topRight} when the three centers could be the corners of one code
        /// (similar module size, roughly a right angle with equal legs); otherwise null.
        /// </summary>
        static FinderPattern[] OrderIfPlausible(FinderPattern a, FinderPattern b, FinderPattern c)
        {
            float minSize = Math.Min(a.ModuleSize, Math.Min(b.ModuleSize, c.ModuleSize));
            float maxSize = Math.Max(a.ModuleSize, Math.Max(b.ModuleSize, c.ModuleSize));
            if (maxSize > minSize * 1.5f) return null;

            float ab = Distance(a, b), bc = Distance(b, c), ac = Distance(a, c);
            FinderPattern topLeft, p1, p2;
            float leg1, leg2, hyp;
            if (bc >= ab && bc >= ac) { topLeft = a; p1 = b; p2 = c; leg1 = ab; leg2 = ac; hyp = bc; }
            else if (ac >= ab && ac >= bc) { topLeft = b; p1 = a; p2 = c; leg1 = ab; leg2 = bc; hyp = ac; }
            else { topLeft = c; p1 = a; p2 = b; leg1 = ac; leg2 = bc; hyp = ab; }

            if (Math.Min(leg1, leg2) < Math.Max(leg1, leg2) * 0.6f) return null;
            float expected = (float)Math.Sqrt(leg1 * leg1 + leg2 * leg2);
            if (Math.Abs(hyp - expected) > expected * 0.15f) return null;

            float modules = (leg1 + leg2) / 2 / ((a.ModuleSize + b.ModuleSize + c.ModuleSize) / 3);
            if (modules < 10 || modules > 180) return null;

            // Image coordinates point down, so topRight is the one clockwise from bottomLeft around topLeft.
            float cross = (p2.X - topLeft.X) * (p1.Y - topLeft.Y) - (p2.Y - topLeft.Y) * (p1.X - topLeft.X);
            if (cross < 0) { FinderPattern t = p1; p1 = p2; p2 = t; }
            return new[] { p1, topLeft, p2 };
        }

        internal static float Distance(FinderPattern a, FinderPattern b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        static byte[] Enlarge(byte[] gray, int width, int height, int factor)
        {
            int w = width * factor;
            var result = new byte[w * height * factor];
            for (int y = 0; y < height * factor; y++)
            {
                int src = (y / factor) * width;
                int dst = y * w;
                for (int x = 0; x < w; x++) result[dst + x] = gray[src + x / factor];
            }
            return result;
        }

        // ------------------------------------------------------------------ binarization

        /// <summary>
        /// Local thresholding: the threshold for each 8x8 block is the average of the 5x5 surrounding blocks,
        /// so shadows, gradients and anti-aliased screens still binarize cleanly.
        /// </summary>
        static bool[] Binarize(byte[] gray, int width, int height)
        {
            const int block = 8;
            int subW = (width + block - 1) / block;
            int subH = (height + block - 1) / block;
            var blackPoints = new int[subH * subW];

            for (int by = 0; by < subH; by++)
            {
                int y0 = Math.Min(by * block, height - block);
                if (y0 < 0) y0 = 0;
                int y1 = Math.Min(y0 + block, height);
                for (int bx = 0; bx < subW; bx++)
                {
                    int x0 = Math.Min(bx * block, width - block);
                    if (x0 < 0) x0 = 0;
                    int x1 = Math.Min(x0 + block, width);
                    int sum = 0, min = 255, max = 0, count = 0;
                    for (int y = y0; y < y1; y++)
                    {
                        int row = y * width;
                        for (int x = x0; x < x1; x++)
                        {
                            int v = gray[row + x];
                            sum += v;
                            if (v < min) min = v;
                            if (v > max) max = v;
                            count++;
                        }
                    }
                    int average = sum / count;
                    if (max - min <= 24)
                    {
                        // Flat block: assume it is background unless the neighbours say it is darker.
                        average = min / 2;
                        if (by > 0 && bx > 0)
                        {
                            int neighbours = (blackPoints[(by - 1) * subW + bx] + 2 * blackPoints[by * subW + bx - 1]
                                + blackPoints[(by - 1) * subW + bx - 1]) / 4;
                            if (min < neighbours) average = neighbours;
                        }
                    }
                    blackPoints[by * subW + bx] = average;
                }
            }

            var dark = new bool[width * height];
            for (int by = 0; by < subH; by++)
            {
                int cy = Clamp(by, 2, subH - 3);
                int y0 = Math.Min(by * block, height - block);
                if (y0 < 0) y0 = 0;
                int y1 = Math.Min(by * block + block, height);
                for (int bx = 0; bx < subW; bx++)
                {
                    int cx = Clamp(bx, 2, subW - 3);
                    int sum = 0, count = 0;
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        int yy = cy + dy;
                        if (yy < 0 || yy >= subH) continue;
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int xx = cx + dx;
                            if (xx < 0 || xx >= subW) continue;
                            sum += blackPoints[yy * subW + xx];
                            count++;
                        }
                    }
                    int threshold = sum / count;
                    int x0 = Math.Min(bx * block, width - block);
                    if (x0 < 0) x0 = 0;
                    int x1 = Math.Min(bx * block + block, width);
                    for (int y = Math.Max(y0, by * block); y < y1; y++)
                    {
                        int row = y * width;
                        for (int x = Math.Max(x0, bx * block); x < x1; x++)
                            dark[row + x] = gray[row + x] <= threshold;
                    }
                }
            }
            return dark;
        }

        static int Clamp(int value, int min, int max)
        {
            if (max < min) return Math.Max(0, Math.Min(value, min));
            return value < min ? min : value > max ? max : value;
        }
    }

    sealed class QrBitImage
    {
        public readonly int Width, Height;
        readonly bool[] dark;

        public QrBitImage(int width, int height, bool[] dark)
        {
            Width = width;
            Height = height;
            this.dark = dark;
        }

        public bool this[int x, int y]
        {
            get { return dark[y * Width + x]; }
        }

        public void Invert()
        {
            for (int i = 0; i < dark.Length; i++) dark[i] = !dark[i];
        }
    }

    sealed class FinderPattern
    {
        public float X, Y, ModuleSize;
        public int Count;

        public FinderPattern(float x, float y, float moduleSize)
        {
            X = x;
            Y = y;
            ModuleSize = moduleSize;
            Count = 1;
        }
    }

    // ---------------------------------------------------------------------- finder patterns

    /// <summary>Finds the 1:1:3:1:1 dark/light/dark/light/dark finder patterns, confirmed in both directions.</summary>
    static class FinderPatternFinder
    {
        public static List<FinderPattern> Find(QrBitImage image)
        {
            var centers = new List<FinderPattern>();
            var state = new int[5];
            for (int y = 0; y < image.Height; y++)
            {
                Array.Clear(state, 0, 5);
                int current = 0;
                for (int x = 0; x < image.Width; x++)
                {
                    if (image[x, y])
                    {
                        if ((current & 1) == 1) current++;
                        state[current]++;
                    }
                    else if ((current & 1) == 0)
                    {
                        if (current == 4)
                        {
                            if (IsFinderRatio(state) && HandleCandidate(image, centers, state, y, x))
                            {
                                Array.Clear(state, 0, 5);
                                current = 0;
                            }
                            else
                            {
                                ShiftTwo(state);
                                current = 3;
                            }
                            state[current]++;
                        }
                        else
                        {
                            state[++current]++;
                        }
                    }
                    else
                    {
                        state[current]++;
                    }
                }
                if (current == 4 && IsFinderRatio(state)) HandleCandidate(image, centers, state, y, image.Width);
            }

            // A real finder pattern is crossed by several scan rows; single hits are usually noise.
            var confirmed = centers.FindAll(delegate(FinderPattern p) { return p.Count >= 2; });
            return confirmed.Count >= 3 ? confirmed : centers;
        }

        static void ShiftTwo(int[] state)
        {
            state[0] = state[2];
            state[1] = state[3];
            state[2] = state[4];
            state[3] = 1;
            state[4] = 0;
        }

        internal static bool IsFinderRatio(int[] state)
        {
            int total = 0;
            for (int i = 0; i < 5; i++)
            {
                if (state[i] == 0) return false;
                total += state[i];
            }
            if (total < 7) return false;
            float module = total / 7f;
            float variance = module / 1.6f;
            return Math.Abs(module - state[0]) < variance
                && Math.Abs(module - state[1]) < variance
                && Math.Abs(3 * module - state[2]) < 3 * variance
                && Math.Abs(module - state[3]) < variance
                && Math.Abs(module - state[4]) < variance;
        }

        static float CenterFromEnd(int[] state, int end)
        {
            return end - state[4] - state[3] - state[2] / 2f;
        }

        static bool HandleCandidate(QrBitImage image, List<FinderPattern> centers, int[] state, int y, int endX)
        {
            int total = state[0] + state[1] + state[2] + state[3] + state[4];
            float centerX = CenterFromEnd(state, endX);
            float centerY = CrossCheck(image, (int)centerX, y, false, state[2], total);
            if (float.IsNaN(centerY)) return false;
            centerX = CrossCheck(image, (int)centerX, (int)centerY, true, state[2], total);
            if (float.IsNaN(centerX)) return false;

            float moduleSize = total / 7f;
            foreach (FinderPattern p in centers)
            {
                if (Math.Abs(p.Y - centerY) <= moduleSize && Math.Abs(p.X - centerX) <= moduleSize)
                {
                    float diff = Math.Abs(moduleSize - p.ModuleSize);
                    if (diff <= 1f || diff <= p.ModuleSize)
                    {
                        int n = p.Count + 1;
                        p.X = (p.Count * p.X + centerX) / n;
                        p.Y = (p.Count * p.Y + centerY) / n;
                        p.ModuleSize = (p.Count * p.ModuleSize + moduleSize) / n;
                        p.Count = n;
                        return true;
                    }
                }
            }
            centers.Add(new FinderPattern(centerX, centerY, moduleSize));
            return true;
        }

        /// <summary>
        /// Re-measures the pattern through (x, y) along one axis. Returns the center coordinate on that axis,
        /// or NaN if the runs do not form a finder pattern of about the same size.
        /// </summary>
        static float CrossCheck(QrBitImage image, int x, int y, bool horizontal, int maxCount, int originalTotal)
        {
            int limit = horizontal ? image.Width : image.Height;
            int start = horizontal ? x : y;
            if (start < 0 || start >= limit) return float.NaN;
            var state = new int[5];

            int i = start;
            while (i >= 0 && Get(image, x, y, horizontal, i)) { state[2]++; i--; }
            if (i < 0) return float.NaN;
            while (i >= 0 && !Get(image, x, y, horizontal, i) && state[1] <= maxCount) { state[1]++; i--; }
            if (i < 0 || state[1] > maxCount) return float.NaN;
            while (i >= 0 && Get(image, x, y, horizontal, i) && state[0] <= maxCount) { state[0]++; i--; }
            if (state[0] > maxCount) return float.NaN;

            i = start + 1;
            while (i < limit && Get(image, x, y, horizontal, i)) { state[2]++; i++; }
            if (i == limit) return float.NaN;
            while (i < limit && !Get(image, x, y, horizontal, i) && state[3] < maxCount) { state[3]++; i++; }
            if (i == limit || state[3] >= maxCount) return float.NaN;
            while (i < limit && Get(image, x, y, horizontal, i) && state[4] < maxCount) { state[4]++; i++; }
            if (state[4] >= maxCount) return float.NaN;

            int total = state[0] + state[1] + state[2] + state[3] + state[4];
            if (5 * Math.Abs(total - originalTotal) >= 2 * originalTotal) return float.NaN;
            return IsFinderRatio(state) ? CenterFromEnd(state, i) : float.NaN;
        }

        static bool Get(QrBitImage image, int x, int y, bool horizontal, int i)
        {
            return horizontal ? image[i, y] : image[x, i];
        }
    }

    // ---------------------------------------------------------------------- geometry and sampling

    static class Detector
    {
        public static string TryDecode(QrBitImage image, FinderPattern bottomLeft, FinderPattern topLeft, FinderPattern topRight, bool quickCheck)
        {
            float moduleSize = (ModuleSizeOneWay(image, topLeft, topRight) + ModuleSizeOneWay(image, topLeft, bottomLeft)) / 2;
            if (float.IsNaN(moduleSize) || moduleSize < 1f) return null;

            int legTop = (int)Math.Round(QrDecoder.Distance(topLeft, topRight) / moduleSize);
            int legLeft = (int)Math.Round(QrDecoder.Distance(topLeft, bottomLeft) / moduleSize);
            int estimate = (legTop + legLeft) / 2 + 7;
            int baseDim;
            switch (estimate & 3)
            {
                case 0: baseDim = estimate + 1; break;
                case 2: baseDim = estimate - 1; break;
                case 3: baseDim = estimate - 2; break;
                default: baseDim = estimate; break;
            }

            // The estimate can be one version off for small or slightly distorted codes.
            foreach (int dim in new[] { baseDim, baseDim + 4, baseDim - 4 })
            {
                if (dim < 21 || dim > 177) continue;
                string text = TryDimension(image, bottomLeft, topLeft, topRight, moduleSize, dim, quickCheck);
                if (text != null) return text;
            }
            return null;
        }

        static string TryDimension(QrBitImage image, FinderPattern bl, FinderPattern tl, FinderPattern tr, float moduleSize, int dim, bool quickCheck)
        {
            int version = (dim - 17) / 4;
            float brX = tr.X - tl.X + bl.X;
            float brY = tr.Y - tl.Y + bl.Y;
            if (quickCheck && !TimingLooksRight(image, bl, tl, tr, brX, brY, dim)) return null;

            if (version >= 2)
            {
                // Aim for the bottom-right alignment pattern, three modules in from the corner.
                float correction = 1f - 3f / (dim - 7);
                float estX = tl.X + correction * (brX - tl.X);
                float estY = tl.Y + correction * (brY - tl.Y);
                foreach (int allowance in new[] { 4, 8, 16 })
                {
                    float[] align = FindAlignment(image, moduleSize, estX, estY, allowance);
                    if (align == null) continue;
                    string text = Sample(image, bl, tl, tr, align[0], align[1], dim - 6.5f, dim);
                    if (text != null) return text;
                    break;
                }
            }
            // Without an alignment pattern, assume a parallelogram (true for screenshots and flat scans).
            return Sample(image, bl, tl, tr, brX, brY, dim - 3.5f, dim);
        }

        /// <summary>
        /// Cheap check before the full decode: the timing patterns (row and column 6 between the finders)
        /// alternate dark and light. Random triples of finder-like spots in dense data fail this quickly.
        /// </summary>
        static bool TimingLooksRight(QrBitImage image, FinderPattern bl, FinderPattern tl, FinderPattern tr,
            float brX, float brY, int dim)
        {
            PerspectiveTransform transform = PerspectiveTransform.QuadrilateralToQuadrilateral(
                3.5f, 3.5f, dim - 3.5f, 3.5f, dim - 3.5f, dim - 3.5f, 3.5f, dim - 3.5f,
                tl.X, tl.Y, tr.X, tr.Y, brX, brY, bl.X, bl.Y);
            int wrong = 0, total = 0;
            for (int i = 8; i < dim - 8; i++)
            {
                bool expected = (i & 1) == 0;
                for (int pass = 0; pass < 2; pass++)
                {
                    float px, py;
                    if (pass == 0) transform.Transform(i + 0.5f, 6.5f, out px, out py);
                    else transform.Transform(6.5f, i + 0.5f, out px, out py);
                    int ix = (int)Math.Floor(px), iy = (int)Math.Floor(py);
                    if (ix < 0 || iy < 0 || ix >= image.Width || iy >= image.Height) return false;
                    total++;
                    if (image[ix, iy] != expected) wrong++;
                }
            }
            return wrong * 10 <= total * 3;
        }

        static string Sample(QrBitImage image, FinderPattern bl, FinderPattern tl, FinderPattern tr,
            float brX, float brY, float brModule, int dim)
        {
            PerspectiveTransform transform = PerspectiveTransform.QuadrilateralToQuadrilateral(
                3.5f, 3.5f, dim - 3.5f, 3.5f, brModule, brModule, 3.5f, dim - 3.5f,
                tl.X, tl.Y, tr.X, tr.Y, brX, brY, bl.X, bl.Y);

            var bits = new bool[dim, dim];
            for (int y = 0; y < dim; y++)
            {
                for (int x = 0; x < dim; x++)
                {
                    float px, py;
                    transform.Transform(x + 0.5f, y + 0.5f, out px, out py);
                    int ix = (int)Math.Floor(px), iy = (int)Math.Floor(py);
                    if (ix < -1 || iy < -1 || ix > image.Width || iy > image.Height) return null;
                    ix = Math.Max(0, Math.Min(image.Width - 1, ix));
                    iy = Math.Max(0, Math.Min(image.Height - 1, iy));
                    bits[x, y] = image[ix, iy];
                }
            }
            return QrBitDecoder.Decode(bits, dim);
        }

        static float ModuleSizeOneWay(QrBitImage image, FinderPattern pattern, FinderPattern other)
        {
            float a = RunBothWays(image, (int)pattern.X, (int)pattern.Y, (int)other.X, (int)other.Y);
            float b = RunBothWays(image, (int)other.X, (int)other.Y, (int)pattern.X, (int)pattern.Y);
            if (float.IsNaN(a)) return b / 7f;
            if (float.IsNaN(b)) return a / 7f;
            return (a + b) / 14f;
        }

        static float RunBothWays(QrBitImage image, int fromX, int fromY, int toX, int toY)
        {
            float result = Run(image, fromX, fromY, toX, toY);

            float scale = 1f;
            int otherX = fromX - (toX - fromX);
            if (otherX < 0) { scale = fromX / (float)(fromX - otherX); otherX = 0; }
            else if (otherX >= image.Width) { scale = (image.Width - 1 - fromX) / (float)(otherX - fromX); otherX = image.Width - 1; }
            int otherY = (int)(fromY - (toY - fromY) * scale);

            scale = 1f;
            if (otherY < 0) { scale = fromY / (float)(fromY - otherY); otherY = 0; }
            else if (otherY >= image.Height) { scale = (image.Height - 1 - fromY) / (float)(otherY - fromY); otherY = image.Height - 1; }
            otherX = (int)(fromX + (otherX - fromX) * scale);

            result += Run(image, fromX, fromY, otherX, otherY);
            return result - 1f;
        }

        /// <summary>Length from the center of a finder pattern through dark, light, dark to the next light pixel.</summary>
        static float Run(QrBitImage image, int fromX, int fromY, int toX, int toY)
        {
            bool steep = Math.Abs(toY - fromY) > Math.Abs(toX - fromX);
            if (steep)
            {
                int t = fromX; fromX = fromY; fromY = t;
                t = toX; toX = toY; toY = t;
            }
            int dx = Math.Abs(toX - fromX), dy = Math.Abs(toY - fromY);
            int error = -dx / 2;
            int xstep = fromX < toX ? 1 : -1, ystep = fromY < toY ? 1 : -1;
            int state = 0;
            int xLimit = toX + xstep;
            for (int x = fromX, y = fromY; x != xLimit; x += xstep)
            {
                int realX = steep ? y : x, realY = steep ? x : y;
                if (realX < 0 || realY < 0 || realX >= image.Width || realY >= image.Height) break;
                if ((state == 1) == image[realX, realY])
                {
                    if (state == 2) return Length(x, y, fromX, fromY);
                    state++;
                }
                error += dy;
                if (error > 0)
                {
                    if (y == toY) break;
                    y += ystep;
                    error -= dx;
                }
            }
            if (state == 2) return Length(toX + xstep, toY, fromX, fromY);
            return float.NaN;
        }

        static float Length(int x1, int y1, int x2, int y2)
        {
            float dx = x1 - x2, dy = y1 - y2;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Looks for a light/dark/light 1:1:1 cross (the alignment pattern's center) near the estimate.</summary>
        static float[] FindAlignment(QrBitImage image, float moduleSize, float estX, float estY, int allowance)
        {
            int radius = (int)(allowance * moduleSize);
            int left = Math.Max(0, (int)estX - radius), right = Math.Min(image.Width - 1, (int)estX + radius);
            int top = Math.Max(0, (int)estY - radius), bottom = Math.Min(image.Height - 1, (int)estY + radius);
            if (right - left < moduleSize * 3 || bottom - top < moduleSize * 3) return null;

            float[] best = null;
            float bestDistance = float.MaxValue;
            for (int y = top; y <= bottom; y++)
            {
                // Runs along the row: look for light, dark, light, each about one module long.
                int x = left;
                while (x <= right)
                {
                    bool isDark = image[x, y];
                    int runStart = x;
                    while (x <= right && image[x, y] == isDark) x++;
                    if (!isDark) continue;
                    int darkLen = x - runStart;
                    if (!AboutOne(darkLen, moduleSize)) continue;
                    int lightBefore = RunLength(image, runStart - 1, y, -1, 0, false, left, right, top, bottom);
                    int lightAfter = RunLength(image, x, y, 1, 0, false, left, right, top, bottom);
                    if (!AboutOne(lightBefore, moduleSize) || !AboutOne(lightAfter, moduleSize)) continue;

                    float cx = runStart + darkLen / 2f;
                    float cy = VerticalCenter(image, (int)cx, y, moduleSize, top, bottom);
                    if (float.IsNaN(cy)) continue;
                    float d = (cx - estX) * (cx - estX) + (cy - estY) * (cy - estY);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = new[] { cx, cy };
                    }
                }
            }
            return best;
        }

        static float VerticalCenter(QrBitImage image, int x, int y, float moduleSize, int top, int bottom)
        {
            if (!image[x, y]) return float.NaN;
            int up = y, down = y;
            while (up - 1 >= top && image[x, up - 1]) up--;
            while (down + 1 <= bottom && image[x, down + 1]) down++;
            int darkLen = down - up + 1;
            if (!AboutOne(darkLen, moduleSize)) return float.NaN;
            int lightAbove = RunLength(image, x, up - 1, 0, -1, false, 0, image.Width - 1, top, bottom);
            int lightBelow = RunLength(image, x, down + 1, 0, 1, false, 0, image.Width - 1, top, bottom);
            if (!AboutOne(lightAbove, moduleSize) || !AboutOne(lightBelow, moduleSize)) return float.NaN;
            return up + darkLen / 2f;
        }

        static int RunLength(QrBitImage image, int x, int y, int dx, int dy, bool dark, int left, int right, int top, int bottom)
        {
            int n = 0;
            while (x >= left && x <= right && y >= top && y <= bottom && image[x, y] == dark)
            {
                n++;
                x += dx;
                y += dy;
            }
            // A run that hits the search border has no known end.
            if (x < left || x > right || y < top || y > bottom) return -1;
            return n;
        }

        static bool AboutOne(int length, float moduleSize)
        {
            return length > 0 && Math.Abs(length - moduleSize) < moduleSize * 0.7f;
        }
    }

    sealed class PerspectiveTransform
    {
        readonly float a11, a12, a13, a21, a22, a23, a31, a32, a33;

        PerspectiveTransform(float a11, float a21, float a31, float a12, float a22, float a32, float a13, float a23, float a33)
        {
            this.a11 = a11; this.a12 = a12; this.a13 = a13;
            this.a21 = a21; this.a22 = a22; this.a23 = a23;
            this.a31 = a31; this.a32 = a32; this.a33 = a33;
        }

        public static PerspectiveTransform QuadrilateralToQuadrilateral(
            float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3,
            float x0p, float y0p, float x1p, float y1p, float x2p, float y2p, float x3p, float y3p)
        {
            PerspectiveTransform toSquare = SquareToQuadrilateral(x0, y0, x1, y1, x2, y2, x3, y3).Adjoint();
            return SquareToQuadrilateral(x0p, y0p, x1p, y1p, x2p, y2p, x3p, y3p).Times(toSquare);
        }

        public void Transform(float x, float y, out float tx, out float ty)
        {
            float denominator = a13 * x + a23 * y + a33;
            tx = (a11 * x + a21 * y + a31) / denominator;
            ty = (a12 * x + a22 * y + a32) / denominator;
        }

        static PerspectiveTransform SquareToQuadrilateral(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            float dx3 = x0 - x1 + x2 - x3;
            float dy3 = y0 - y1 + y2 - y3;
            if (Math.Abs(dx3) < 1e-6f && Math.Abs(dy3) < 1e-6f)
                return new PerspectiveTransform(x1 - x0, x2 - x1, x0, y1 - y0, y2 - y1, y0, 0f, 0f, 1f);

            float dx1 = x1 - x2, dx2 = x3 - x2, dy1 = y1 - y2, dy2 = y3 - y2;
            float denominator = dx1 * dy2 - dx2 * dy1;
            float a13 = (dx3 * dy2 - dx2 * dy3) / denominator;
            float a23 = (dx1 * dy3 - dx3 * dy1) / denominator;
            return new PerspectiveTransform(
                x1 - x0 + a13 * x1, x3 - x0 + a23 * x3, x0,
                y1 - y0 + a13 * y1, y3 - y0 + a23 * y3, y0,
                a13, a23, 1f);
        }

        PerspectiveTransform Adjoint()
        {
            return new PerspectiveTransform(
                a22 * a33 - a23 * a32, a23 * a31 - a21 * a33, a21 * a32 - a22 * a31,
                a13 * a32 - a12 * a33, a11 * a33 - a13 * a31, a12 * a31 - a11 * a32,
                a12 * a23 - a13 * a22, a13 * a21 - a11 * a23, a11 * a22 - a12 * a21);
        }

        PerspectiveTransform Times(PerspectiveTransform o)
        {
            return new PerspectiveTransform(
                a11 * o.a11 + a21 * o.a12 + a31 * o.a13,
                a11 * o.a21 + a21 * o.a22 + a31 * o.a23,
                a11 * o.a31 + a21 * o.a32 + a31 * o.a33,
                a12 * o.a11 + a22 * o.a12 + a32 * o.a13,
                a12 * o.a21 + a22 * o.a22 + a32 * o.a23,
                a12 * o.a31 + a22 * o.a32 + a32 * o.a33,
                a13 * o.a11 + a23 * o.a12 + a33 * o.a13,
                a13 * o.a21 + a23 * o.a22 + a33 * o.a23,
                a13 * o.a31 + a23 * o.a32 + a33 * o.a33);
        }
    }

    // ---------------------------------------------------------------------- module grid to text

    /// <summary>Decodes a sampled module grid (bits[x, y], true = dark). Returns null when it is not a valid code.</summary>
    static class QrBitDecoder
    {
        // Per version: for each error-correction level in format-bit order (M, L, H, Q):
        // "ecCodewordsPerBlock:blocks*dataCodewords[,blocks*dataCodewords]".
        static readonly string[] BlockTable =
        {
            "10:1*16 7:1*19 17:1*9 13:1*13",
            "16:1*28 10:1*34 28:1*16 22:1*22",
            "26:1*44 15:1*55 22:2*13 18:2*17",
            "18:2*32 20:1*80 16:4*9 26:2*24",
            "24:2*43 26:1*108 22:2*11,2*12 18:2*15,2*16",
            "16:4*27 18:2*68 28:4*15 24:4*19",
            "18:4*31 20:2*78 26:4*13,1*14 18:2*14,4*15",
            "22:2*38,2*39 24:2*97 26:4*14,2*15 22:4*18,2*19",
            "22:3*36,2*37 30:2*116 24:4*12,4*13 20:4*16,4*17",
            "26:4*43,1*44 18:2*68,2*69 28:6*15,2*16 24:6*19,2*20",
            "30:1*50,4*51 20:4*81 24:3*12,8*13 28:4*22,4*23",
            "22:6*36,2*37 24:2*92,2*93 28:7*14,4*15 26:4*20,6*21",
            "22:8*37,1*38 26:4*107 22:12*11,4*12 24:8*20,4*21",
            "24:4*40,5*41 30:3*115,1*116 24:11*12,5*13 20:11*16,5*17",
            "24:5*41,5*42 22:5*87,1*88 24:11*12,7*13 30:5*24,7*25",
            "28:7*45,3*46 24:5*98,1*99 30:3*15,13*16 24:15*19,2*20",
            "28:10*46,1*47 28:1*107,5*108 28:2*14,17*15 28:1*22,15*23",
            "26:9*43,4*44 30:5*120,1*121 28:2*14,19*15 28:17*22,1*23",
            "26:3*44,11*45 28:3*113,4*114 26:9*13,16*14 26:17*21,4*22",
            "26:3*41,13*42 28:3*107,5*108 28:15*15,10*16 30:15*24,5*25",
            "26:17*42 28:4*116,4*117 30:19*16,6*17 28:17*22,6*23",
            "28:17*46 28:2*111,7*112 24:34*13 30:7*24,16*25",
            "28:4*47,14*48 30:4*121,5*122 30:16*15,14*16 30:11*24,14*25",
            "28:6*45,14*46 30:6*117,4*118 30:30*16,2*17 30:11*24,16*25",
            "28:8*47,13*48 26:8*106,4*107 30:22*15,13*16 30:7*24,22*25",
            "28:19*46,4*47 28:10*114,2*115 30:33*16,4*17 28:28*22,6*23",
            "28:22*45,3*46 30:8*122,4*123 30:12*15,28*16 30:8*23,26*24",
            "28:3*45,23*46 30:3*117,10*118 30:11*15,31*16 30:4*24,31*25",
            "28:21*45,7*46 30:7*116,7*117 30:19*15,26*16 30:1*23,37*24",
            "28:19*47,10*48 30:5*115,10*116 30:23*15,25*16 30:15*24,25*25",
            "28:2*46,29*47 30:13*115,3*116 30:23*15,28*16 30:42*24,1*25",
            "28:10*46,23*47 30:17*115 30:19*15,35*16 30:10*24,35*25",
            "28:14*46,21*47 30:17*115,1*116 30:11*15,46*16 30:29*24,19*25",
            "28:14*46,23*47 30:13*115,6*116 30:59*16,1*17 30:44*24,7*25",
            "28:12*47,26*48 30:12*121,7*122 30:22*15,41*16 30:39*24,14*25",
            "28:6*47,34*48 30:6*121,14*122 30:2*15,64*16 30:46*24,10*25",
            "28:29*46,14*47 30:17*122,4*123 30:24*15,46*16 30:49*24,10*25",
            "28:13*46,32*47 30:4*122,18*123 30:42*15,32*16 30:48*24,14*25",
            "28:40*47,7*48 30:20*117,4*118 30:10*15,67*16 30:43*24,22*25",
            "28:18*47,31*48 30:19*118,6*119 30:20*15,61*16 30:34*24,34*25"
        };

        public static string Decode(bool[,] bits, int dim)
        {
            string text = DecodeOriented(bits, dim);
            if (text != null) return text;
            // A mirrored code (seen from behind glass, or flipped by a camera) has its rows and columns swapped.
            var mirrored = new bool[dim, dim];
            for (int y = 0; y < dim; y++)
                for (int x = 0; x < dim; x++)
                    mirrored[x, y] = bits[y, x];
            return DecodeOriented(mirrored, dim);
        }

        static string DecodeOriented(bool[,] bits, int dim)
        {
            if (dim < 21 || dim > 177 || (dim - 17) % 4 != 0) return null;
            int version = (dim - 17) / 4;

            int format = ReadFormat(bits, dim);
            if (format < 0) return null;
            int ecBits = format >> 3;
            int mask = format & 7;

            bool[,] function = FunctionPattern(version, dim);
            byte[] raw = ReadCodewords(bits, function, dim, mask);

            int ecPerBlock;
            int[] blockData = Blocks(version, ecBits, out ecPerBlock);
            int total = 0;
            foreach (int d in blockData) total += d + ecPerBlock;
            if (raw.Length < total) return null;

            byte[] data = Deinterleave(raw, blockData, ecPerBlock);
            if (data == null) return null;
            try
            {
                return BitStreamParser.Parse(data, version);
            }
            catch (FormatException)
            {
                return null;
            }
            catch (IndexOutOfRangeException)
            {
                return null;
            }
        }

        // ---- format information

        static int ReadFormat(bool[,] bits, int dim)
        {
            int first = 0;
            for (int i = 0; i < 6; i++) first = (first << 1) | Bit(bits, i, 8);
            first = (first << 1) | Bit(bits, 7, 8);
            first = (first << 1) | Bit(bits, 8, 8);
            first = (first << 1) | Bit(bits, 8, 7);
            for (int j = 5; j >= 0; j--) first = (first << 1) | Bit(bits, 8, j);

            int second = 0;
            for (int j = dim - 1; j >= dim - 7; j--) second = (second << 1) | Bit(bits, 8, j);
            for (int i = dim - 8; i < dim; i++) second = (second << 1) | Bit(bits, i, 8);

            int best = -1, bestDistance = int.MaxValue;
            for (int value = 0; value < 32; value++)
            {
                int code = FormatCode(value);
                int d = Math.Min(BitCount(first ^ code), BitCount(second ^ code));
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = value;
                }
            }
            return bestDistance <= 3 ? best : -1;
        }

        static int Bit(bool[,] bits, int x, int y)
        {
            return bits[x, y] ? 1 : 0;
        }

        internal static int FormatCode(int value)
        {
            int rem = value << 10;
            for (int i = 14; i >= 10; i--)
                if ((rem & (1 << i)) != 0) rem ^= 0x537 << (i - 10);
            return ((value << 10) | rem) ^ 0x5412;
        }

        static int BitCount(int v)
        {
            int n = 0;
            while (v != 0) { n += v & 1; v >>= 1; }
            return n;
        }

        // ---- layout

        internal static int[] AlignmentPositions(int version)
        {
            if (version < 2) return new int[0];
            int n = version / 7 + 2;
            int size = 17 + 4 * version;
            int step = version == 32 ? 26 : (version * 4 + n * 2 + 1) / (n * 2 - 2) * 2;
            var positions = new int[n];
            positions[0] = 6;
            for (int i = n - 1, p = size - 7; i >= 1; i--, p -= step) positions[i] = p;
            return positions;
        }

        static bool[,] FunctionPattern(int version, int dim)
        {
            var f = new bool[dim, dim];
            SetRegion(f, 0, 0, 9, 9);
            SetRegion(f, dim - 8, 0, 8, 9);
            SetRegion(f, 0, dim - 8, 9, 8);
            int[] align = AlignmentPositions(version);
            int max = align.Length;
            for (int i = 0; i < max; i++)
                for (int j = 0; j < max; j++)
                {
                    if ((i == 0 && (j == 0 || j == max - 1)) || (i == max - 1 && j == 0)) continue;
                    SetRegion(f, align[j] - 2, align[i] - 2, 5, 5);
                }
            SetRegion(f, 6, 9, 1, dim - 17);
            SetRegion(f, 9, 6, dim - 17, 1);
            if (version > 6)
            {
                SetRegion(f, dim - 11, 0, 3, 6);
                SetRegion(f, 0, dim - 11, 6, 3);
            }
            return f;
        }

        static void SetRegion(bool[,] f, int left, int top, int width, int height)
        {
            for (int y = top; y < top + height; y++)
                for (int x = left; x < left + width; x++)
                    f[x, y] = true;
        }

        static bool Masked(int mask, int row, int col)
        {
            switch (mask)
            {
                case 0: return ((row + col) & 1) == 0;
                case 1: return (row & 1) == 0;
                case 2: return col % 3 == 0;
                case 3: return (row + col) % 3 == 0;
                case 4: return ((row / 2 + col / 3) & 1) == 0;
                case 5: return (row * col) % 2 + (row * col) % 3 == 0;
                case 6: return (((row * col) % 2 + (row * col) % 3) & 1) == 0;
                default: return (((row + col) % 2 + (row * col) % 3) & 1) == 0;
            }
        }

        static byte[] ReadCodewords(bool[,] bits, bool[,] function, int dim, int mask)
        {
            var result = new List<byte>(dim * dim / 8);
            bool up = true;
            int current = 0, count = 0;
            for (int col = dim - 1; col > 0; col -= 2)
            {
                if (col == 6) col--;
                for (int n = 0; n < dim; n++)
                {
                    int row = up ? dim - 1 - n : n;
                    for (int c = 0; c < 2; c++)
                    {
                        int x = col - c;
                        if (function[x, row]) continue;
                        bool bit = bits[x, row] ^ Masked(mask, row, x);
                        current = (current << 1) | (bit ? 1 : 0);
                        if (++count == 8)
                        {
                            result.Add((byte)current);
                            current = 0;
                            count = 0;
                        }
                    }
                }
                up = !up;
            }
            return result.ToArray();
        }

        static int[] Blocks(int version, int ecBits, out int ecPerBlock)
        {
            string spec = BlockTable[version - 1].Split(' ')[ecBits];
            int colon = spec.IndexOf(':');
            ecPerBlock = int.Parse(spec.Substring(0, colon));
            var blocks = new List<int>();
            foreach (string group in spec.Substring(colon + 1).Split(','))
            {
                int star = group.IndexOf('*');
                int count = int.Parse(group.Substring(0, star));
                int data = int.Parse(group.Substring(star + 1));
                for (int i = 0; i < count; i++) blocks.Add(data);
            }
            return blocks.ToArray();
        }

        /// <summary>Splits the interleaved codewords into blocks, corrects each one and joins the data codewords.</summary>
        static byte[] Deinterleave(byte[] raw, int[] blockData, int ecPerBlock)
        {
            int n = blockData.Length;
            var blocks = new int[n][];
            for (int b = 0; b < n; b++) blocks[b] = new int[blockData[b] + ecPerBlock];

            int shortData = blockData[0];
            int offset = 0;
            for (int i = 0; i < shortData; i++)
                for (int b = 0; b < n; b++)
                    blocks[b][i] = raw[offset++];
            for (int b = 0; b < n; b++)
                if (blockData[b] > shortData) blocks[b][shortData] = raw[offset++];
            for (int i = 0; i < ecPerBlock; i++)
                for (int b = 0; b < n; b++)
                    blocks[b][blockData[b] + i] = raw[offset++];

            var data = new List<byte>();
            for (int b = 0; b < n; b++)
            {
                if (!ReedSolomon.Correct(blocks[b], ecPerBlock)) return null;
                for (int i = 0; i < blockData[b]; i++) data.Add((byte)blocks[b][i]);
            }
            return data.ToArray();
        }
    }

    // ---------------------------------------------------------------------- Reed-Solomon over GF(256)

    static class ReedSolomon
    {
        static readonly int[] Exp = new int[512];
        static readonly int[] Log = new int[256];

        static ReedSolomon()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                Exp[i] = x;
                Log[x] = i;
                x <<= 1;
                if (x >= 256) x ^= 0x11D;
            }
            for (int i = 255; i < 512; i++) Exp[i] = Exp[i - 255];
        }

        static int Mul(int a, int b)
        {
            return a == 0 || b == 0 ? 0 : Exp[Log[a] + Log[b]];
        }

        static int Inv(int a)
        {
            if (a == 0) throw new ArithmeticException();
            return Exp[255 - Log[a]];
        }

        /// <summary>Corrects up to ecCount/2 wrong codewords in place. Returns false when the block is beyond repair.</summary>
        public static bool Correct(int[] codewords, int ecCount)
        {
            var syndromes = new int[ecCount];
            bool clean = true;
            for (int i = 0; i < ecCount; i++)
            {
                syndromes[i] = Evaluate(codewords, Exp[i]);
                if (syndromes[i] != 0) clean = false;
            }
            if (clean) return true;

            // Berlekamp-Massey: find the error locator polynomial (lowest degree first).
            var locator = new int[ecCount + 1];
            var previous = new int[ecCount + 1];
            locator[0] = previous[0] = 1;
            int errors = 0, shift = 1, lastDiscrepancy = 1;
            for (int n = 0; n < ecCount; n++)
            {
                int d = syndromes[n];
                for (int i = 1; i <= errors; i++) d ^= Mul(locator[i], syndromes[n - i]);
                if (d == 0)
                {
                    shift++;
                    continue;
                }
                var saved = (int[])locator.Clone();
                int coef = Mul(d, Inv(lastDiscrepancy));
                for (int i = 0; i + shift <= ecCount; i++) locator[i + shift] ^= Mul(coef, previous[i]);
                if (2 * errors <= n)
                {
                    errors = n + 1 - errors;
                    previous = saved;
                    lastDiscrepancy = d;
                    shift = 1;
                }
                else
                {
                    shift++;
                }
            }
            if (errors == 0 || 2 * errors > ecCount) return false;

            // Chien search: position p (counted from the end) is wrong when locator(alpha^-p) = 0.
            int length = codewords.Length;
            var positions = new List<int>();
            for (int p = 0; p < length; p++)
            {
                int xInv = Exp[(255 - p) % 255];
                int sum = 0;
                for (int i = errors; i >= 0; i--) sum = Mul(sum, xInv) ^ locator[i];
                if (sum == 0) positions.Add(p);
            }
            if (positions.Count != errors) return false;

            // Forney: omega = (syndromes * locator) mod x^ecCount; magnitude = omega(X^-1) / locator'(X^-1).
            var omega = new int[ecCount];
            for (int i = 0; i < ecCount; i++)
                for (int j = 0; j <= errors && j <= i; j++)
                    omega[i] ^= Mul(syndromes[i - j], locator[j]);

            foreach (int p in positions)
            {
                int xInv = Exp[(255 - p) % 255];
                int num = 0;
                for (int i = ecCount - 1; i >= 0; i--) num = Mul(num, xInv) ^ omega[i];
                int den = 0;
                for (int i = 1; i <= errors; i += 2)
                    den ^= Mul(locator[i], Pow(xInv, i - 1));
                if (den == 0) return false;
                // With first consecutive root alpha^0 the magnitude carries an extra factor X = alpha^p.
                int magnitude = Mul(Mul(num, Inv(den)), Exp[p % 255]);
                codewords[length - 1 - p] ^= magnitude;
            }

            for (int i = 0; i < ecCount; i++)
                if (Evaluate(codewords, Exp[i]) != 0) return false;
            return true;
        }

        static int Pow(int x, int e)
        {
            if (e == 0) return 1;
            if (x == 0) return 0;
            return Exp[(Log[x] * e) % 255];
        }

        /// <summary>Evaluates the codeword polynomial (first codeword = highest power) at x.</summary>
        static int Evaluate(int[] poly, int x)
        {
            int result = 0;
            foreach (int c in poly) result = Mul(result, x) ^ c;
            return result;
        }
    }

    // ---------------------------------------------------------------------- data segments

    static class BitStreamParser
    {
        const string Alphanumeric = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

        public static string Parse(byte[] data, int version)
        {
            var bits = new BitReader(data);
            var text = new StringBuilder();
            Encoding eci = null;
            while (bits.Available >= 4)
            {
                int mode = bits.Read(4);
                switch (mode)
                {
                    case 0:
                        return text.ToString();
                    case 1:
                        ReadNumeric(bits, text, bits.Read(CountBits(version, 10, 12, 14)));
                        break;
                    case 2:
                        ReadAlphanumeric(bits, text, bits.Read(CountBits(version, 9, 11, 13)));
                        break;
                    case 4:
                        ReadBytes(bits, text, bits.Read(CountBits(version, 8, 16, 16)), eci);
                        break;
                    case 8:
                        ReadKanji(bits, text, bits.Read(CountBits(version, 8, 10, 12)));
                        break;
                    case 7:
                        eci = EciEncoding(ReadEci(bits));
                        break;
                    case 3:
                        bits.Read(16); // structured append: sequence and parity
                        break;
                    case 5:
                        break; // FNC1 in first position
                    case 9:
                        bits.Read(8); // FNC1 in second position: application indicator
                        break;
                    default:
                        throw new FormatException("Unsupported QR mode " + mode);
                }
            }
            return text.ToString();
        }

        static int CountBits(int version, int small, int medium, int large)
        {
            return version <= 9 ? small : version <= 26 ? medium : large;
        }

        static void ReadNumeric(BitReader bits, StringBuilder text, int count)
        {
            while (count >= 3)
            {
                int v = bits.Read(10);
                if (v >= 1000) throw new FormatException();
                text.Append(v.ToString("D3"));
                count -= 3;
            }
            if (count == 2)
            {
                int v = bits.Read(7);
                if (v >= 100) throw new FormatException();
                text.Append(v.ToString("D2"));
            }
            else if (count == 1)
            {
                int v = bits.Read(4);
                if (v >= 10) throw new FormatException();
                text.Append(v);
            }
        }

        static void ReadAlphanumeric(BitReader bits, StringBuilder text, int count)
        {
            while (count >= 2)
            {
                int v = bits.Read(11);
                if (v >= 45 * 45) throw new FormatException();
                text.Append(Alphanumeric[v / 45]).Append(Alphanumeric[v % 45]);
                count -= 2;
            }
            if (count == 1)
            {
                int v = bits.Read(6);
                if (v >= 45) throw new FormatException();
                text.Append(Alphanumeric[v]);
            }
        }

        static void ReadBytes(BitReader bits, StringBuilder text, int count, Encoding eci)
        {
            if (count * 8 > bits.Available) throw new FormatException();
            var bytes = new byte[count];
            for (int i = 0; i < count; i++) bytes[i] = (byte)bits.Read(8);
            text.Append(DecodeBytes(bytes, eci));
        }

        static string DecodeBytes(byte[] bytes, Encoding eci)
        {
            if (eci != null) return eci.GetString(bytes);
            // Without an ECI header, nearly every generator writes UTF-8; fall back to Latin-1 if it is not.
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (ArgumentException)
            {
                return Encoding.GetEncoding(28591).GetString(bytes);
            }
        }

        static void ReadKanji(BitReader bits, StringBuilder text, int count)
        {
            var bytes = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                int v = bits.Read(13);
                int assembled = ((v / 0xC0) << 8) | (v % 0xC0);
                assembled += assembled < 0x1F00 ? 0x8140 : 0xC140;
                bytes[2 * i] = (byte)(assembled >> 8);
                bytes[2 * i + 1] = (byte)assembled;
            }
            try
            {
                text.Append(Encoding.GetEncoding(932).GetString(bytes));
            }
            catch (Exception)
            {
                throw new FormatException("Kanji text is not supported on this system.");
            }
        }

        static int ReadEci(BitReader bits)
        {
            int first = bits.Read(8);
            if ((first & 0x80) == 0) return first & 0x7F;
            if ((first & 0xC0) == 0x80) return ((first & 0x3F) << 8) | bits.Read(8);
            if ((first & 0xE0) == 0xC0) return ((first & 0x1F) << 16) | bits.Read(16);
            throw new FormatException("Bad ECI designator.");
        }

        static Encoding EciEncoding(int value)
        {
            try
            {
                switch (value)
                {
                    case 26: return new UTF8Encoding(false);
                    case 0: case 2: return Encoding.GetEncoding(437);
                    case 1: case 3: return Encoding.GetEncoding(28591);
                    case 20: return Encoding.GetEncoding(932);
                    case 25: return Encoding.BigEndianUnicode;
                    case 27: case 170: return Encoding.ASCII;
                    default: return null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    sealed class BitReader
    {
        readonly byte[] bytes;
        int position;

        public BitReader(byte[] bytes)
        {
            this.bytes = bytes;
        }

        public int Available
        {
            get { return bytes.Length * 8 - position; }
        }

        public int Read(int count)
        {
            if (count > Available) throw new FormatException("The QR code data ends early.");
            int result = 0;
            for (int i = 0; i < count; i++)
            {
                int bit = (bytes[position >> 3] >> (7 - (position & 7))) & 1;
                result = (result << 1) | bit;
                position++;
            }
            return result;
        }
    }
}
