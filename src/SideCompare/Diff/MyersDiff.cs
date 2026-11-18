using System.Diagnostics;

namespace SideCompare.Diff;

/// <summary>
/// Myers O(ND) difference with linear-space bisection (divide and conquer).
/// Elements are integer ids so string comparison happens once per unique line.
/// </summary>
public static class MyersDiff
{
    public static List<EditOp> Diff(int[] a, int[] b, CancellationToken cancellationToken = default)
    {
        return Diff(a, b, out _, cancellationToken);
    }

    public static List<EditOp> Diff(int[] a, int[] b, out bool simplified, CancellationToken cancellationToken = default)
    {
        var state = new DiffState(a, b, cancellationToken);
        var ops = new List<EditOp>(Math.Max(8, Math.Abs(a.Length - b.Length) + 8));
        state.DiffRange(0, a.Length, 0, b.Length, ops, 0);
        simplified = state.Simplified;
        return Coalesce(ops);
    }

    private sealed class DiffState
    {
        private const int MaxDepth = 320;
        private static readonly TimeSpan Budget = TimeSpan.FromSeconds(4);

        private readonly int[] _a;
        private readonly int[] _b;
        private readonly CancellationToken _cancellationToken;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public DiffState(int[] a, int[] b, CancellationToken cancellationToken)
        {
            _a = a;
            _b = b;
            _cancellationToken = cancellationToken;
        }

        public bool Simplified { get; private set; }

        private bool ShouldFallback()
        {
            if (Simplified)
            {
                return true;
            }

            if (_clock.Elapsed > Budget)
            {
                Simplified = true;
                return true;
            }

            return false;
        }

        public void DiffRange(int aLo, int aHi, int bLo, int bHi, List<EditOp> ops, int depth)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            int maxPrefix = Math.Min(aHi - aLo, bHi - bLo);
            int prefix = 0;
            while (prefix < maxPrefix && _a[aLo + prefix] == _b[bLo + prefix])
            {
                prefix++;
            }

            if (prefix > 0)
            {
                ops.Add(new EditOp(EditType.Equal, aLo, prefix, bLo, prefix));
                aLo += prefix;
                bLo += prefix;
            }

            int maxSuffix = Math.Min(aHi - aLo, bHi - bLo);
            int suffix = 0;
            while (suffix < maxSuffix && _a[aHi - 1 - suffix] == _b[bHi - 1 - suffix])
            {
                suffix++;
            }

            int aEnd = aHi - suffix;
            int bEnd = bHi - suffix;

            if (depth > MaxDepth)
            {
                AddDeleteInsert(aLo, aEnd, bLo, bEnd, ops);
            }
            else
            {
                DiffMiddle(aLo, aEnd, bLo, bEnd, ops, depth);
            }

            if (suffix > 0)
            {
                ops.Add(new EditOp(EditType.Equal, aEnd, suffix, bEnd, suffix));
            }
        }

        private void DiffMiddle(int aLo, int aHi, int bLo, int bHi, List<EditOp> ops, int depth)
        {
            int n = aHi - aLo;
            int m = bHi - bLo;

            if (n == 0 && m == 0)
            {
                return;
            }

            if (n == 0)
            {
                ops.Add(new EditOp(EditType.Insert, aLo, 0, bLo, m));
                return;
            }

            if (m == 0)
            {
                ops.Add(new EditOp(EditType.Delete, aLo, n, bLo, 0));
                return;
            }

            if (n == 1)
            {
                int index = IndexOf(_b, bLo, bHi, _a[aLo]);
                if (index < 0)
                {
                    AddDeleteInsert(aLo, aHi, bLo, bHi, ops);
                    return;
                }

                if (index > bLo)
                {
                    ops.Add(new EditOp(EditType.Insert, aLo, 0, bLo, index - bLo));
                }

                ops.Add(new EditOp(EditType.Equal, aLo, 1, index, 1));

                if (index + 1 < bHi)
                {
                    ops.Add(new EditOp(EditType.Insert, aHi, 0, index + 1, bHi - index - 1));
                }

                return;
            }

            if (m == 1)
            {
                int index = IndexOf(_a, aLo, aHi, _b[bLo]);
                if (index < 0)
                {
                    AddDeleteInsert(aLo, aHi, bLo, bHi, ops);
                    return;
                }

                if (index > aLo)
                {
                    ops.Add(new EditOp(EditType.Delete, aLo, index - aLo, bLo, 0));
                }

                ops.Add(new EditOp(EditType.Equal, index, 1, bLo, 1));

                if (index + 1 < aHi)
                {
                    ops.Add(new EditOp(EditType.Delete, index + 1, aHi - index - 1, bHi, 0));
                }

                return;
            }

            if (ShouldFallback() || !HasAnyCommonElement(aLo, aHi, bLo, bHi))
            {
                AddDeleteInsert(aLo, aHi, bLo, bHi, ops);
                return;
            }

            if (!TryBisect(aLo, aHi, bLo, bHi, out int splitA, out int splitB))
            {
                AddDeleteInsert(aLo, aHi, bLo, bHi, ops);
                return;
            }

            int leftA = splitA - aLo;
            int leftB = splitB - bLo;
            int rightA = aHi - splitA;
            int rightB = bHi - splitB;

            if ((leftA == 0 && leftB == 0) || (rightA == 0 && rightB == 0))
            {
                AddDeleteInsert(aLo, aHi, bLo, bHi, ops);
                return;
            }

            DiffRange(aLo, splitA, bLo, splitB, ops, depth + 1);
            DiffRange(splitA, aHi, splitB, bHi, ops, depth + 1);
        }

        private void AddDeleteInsert(int aLo, int aHi, int bLo, int bHi, List<EditOp> ops)
        {
            if (aHi > aLo)
            {
                ops.Add(new EditOp(EditType.Delete, aLo, aHi - aLo, bLo, 0));
            }

            if (bHi > bLo)
            {
                ops.Add(new EditOp(EditType.Insert, aHi, 0, bLo, bHi - bLo));
            }
        }

        private bool HasAnyCommonElement(int aLo, int aHi, int bLo, int bHi)
        {
            var set = new HashSet<int>();

            if (aHi - aLo <= bHi - bLo)
            {
                for (int i = aLo; i < aHi; i++)
                {
                    set.Add(_a[i]);
                }

                for (int i = bLo; i < bHi; i++)
                {
                    if (set.Contains(_b[i]))
                    {
                        return true;
                    }
                }
            }
            else
            {
                for (int i = bLo; i < bHi; i++)
                {
                    set.Add(_b[i]);
                }

                for (int i = aLo; i < aHi; i++)
                {
                    if (set.Contains(_a[i]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static int IndexOf(int[] values, int lo, int hi, int value)
        {
            for (int i = lo; i < hi; i++)
            {
                if (values[i] == value)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Finds the middle snake split point using the forward/backward greedy loops.
        /// </summary>
        private bool TryBisect(int aLo, int aHi, int bLo, int bHi, out int splitA, out int splitB)
        {
            int n = aHi - aLo;
            int m = bHi - bLo;
            int maxD = (n + m + 1) / 2;
            int vLength = 2 * maxD + 2;
            int offset = maxD;
            int delta = n - m;
            bool checkForward = delta % 2 != 0;

            int[] forward = new int[vLength];
            int[] backward = new int[vLength];
            Array.Fill(forward, -1);
            Array.Fill(backward, -1);
            forward[offset + 1] = 0;
            backward[offset + 1] = 0;

            int k1Start = 0, k1End = 0, k2Start = 0, k2End = 0;

            for (int d = 0; d < maxD; d++)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                if ((d & 63) == 0 && ShouldFallback())
                {
                    splitA = 0;
                    splitB = 0;
                    return false;
                }

                for (int k1 = -d + k1Start; k1 <= d - k1End; k1 += 2)
                {
                    int k1Offset = offset + k1;
                    int x1;
                    if (k1 == -d || (k1 != d && forward[k1Offset - 1] < forward[k1Offset + 1]))
                    {
                        x1 = forward[k1Offset + 1];
                    }
                    else
                    {
                        x1 = forward[k1Offset - 1] + 1;
                    }

                    int y1 = x1 - k1;
                    while (x1 < n && y1 < m && _a[aLo + x1] == _b[bLo + y1])
                    {
                        x1++;
                        y1++;
                    }

                    forward[k1Offset] = x1;

                    if (x1 > n)
                    {
                        k1End += 2;
                    }
                    else if (y1 > m)
                    {
                        k1Start += 2;
                    }
                    else if (checkForward)
                    {
                        int k2Offset = offset + delta - k1;
                        if (k2Offset >= 0 && k2Offset < vLength && backward[k2Offset] != -1)
                        {
                            int x2 = n - backward[k2Offset];
                            if (x1 >= x2)
                            {
                                splitA = aLo + x1;
                                splitB = bLo + y1;
                                return true;
                            }
                        }
                    }
                }

                for (int k2 = -d + k2Start; k2 <= d - k2End; k2 += 2)
                {
                    int k2Offset = offset + k2;
                    int x2;
                    if (k2 == -d || (k2 != d && backward[k2Offset - 1] < backward[k2Offset + 1]))
                    {
                        x2 = backward[k2Offset + 1];
                    }
                    else
                    {
                        x2 = backward[k2Offset - 1] + 1;
                    }

                    int y2 = x2 - k2;
                    while (x2 < n && y2 < m && _a[aHi - 1 - x2] == _b[bHi - 1 - y2])
                    {
                        x2++;
                        y2++;
                    }

                    backward[k2Offset] = x2;

                    if (x2 > n)
                    {
                        k2End += 2;
                    }
                    else if (y2 > m)
                    {
                        k2Start += 2;
                    }
                    else if (!checkForward)
                    {
                        int k1Offset = offset + delta - k2;
                        if (k1Offset >= 0 && k1Offset < vLength && forward[k1Offset] != -1)
                        {
                            int x1 = forward[k1Offset];
                            int y1 = offset + x1 - k1Offset;
                            int mirroredX2 = n - x2;
                            if (x1 >= mirroredX2)
                            {
                                splitA = aLo + x1;
                                splitB = bLo + y1;
                                return true;
                            }
                        }
                    }
                }
            }

            splitA = aLo;
            splitB = bLo;
            return false;
        }
    }

    private static List<EditOp> Coalesce(List<EditOp> ops)
    {
        var result = new List<EditOp>(ops.Count);
        foreach (var op in ops)
        {
            if (op.ACount == 0 && op.BCount == 0)
            {
                continue;
            }

            if (result.Count > 0)
            {
                var last = result[^1];
                if (last.Type == op.Type
                    && last.AStart + last.ACount == op.AStart
                    && last.BStart + last.BCount == op.BStart)
                {
                    result[^1] = new EditOp(last.Type, last.AStart, last.ACount + op.ACount, last.BStart, last.BCount + op.BCount);
                    continue;
                }
            }

            result.Add(op);
        }

        return result;
    }
}
