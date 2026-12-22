// 自写最优 deflate 压缩器：移植 Google Zopfli（Apache-2.0）核心算法到纯 C# 5，零依赖。
// 流程：LZ77 贪心初始化 → 基于符号熵模型的最短路迭代解析 → 递归块拆分 →
// 长度受限 Huffman（包合并算法）+ RLE 优化后编码；输出原始 deflate 流。
// 对外只暴露 Compress(byte[] data)：返回未加 zlib 头/尾的 deflate 流。
// 编译：csc /target:exe /codepage:65001 /warn:4 /warnaserror+ \
//       /r:System.dll 开发\tools\MakeIcon.cs 开发\tools\Zopfli9.cs

using System;
using System.Collections.Generic;

internal static class Zopfli9
{
    // -------- 常量（对应 Zopfli util.h）--------
    private const int ZOPFLI_MAX_MATCH = 258;
    private const int ZOPFLI_MIN_MATCH = 3;
    private const int ZOPFLI_NUM_LL = 288;
    private const int ZOPFLI_NUM_D = 32;
    private const int ZOPFLI_WINDOW_SIZE = 32768;
    private const int ZOPFLI_WINDOW_MASK = ZOPFLI_WINDOW_SIZE - 1;
    private const int ZOPFLI_MASTER_BLOCK_SIZE = 1000000;
    private const double ZOPFLI_LARGE_FLOAT = 1e30;
    private const int ZOPFLI_CACHE_LENGTH = 8;
    private const int ZOPFLI_MAX_CHAIN_HITS = 8192;
    private const int HASH_SHIFT = 5;
    private const int HASH_MASK = 32767;
    private const int DefaultIterations = 15;
    private const int DefaultBlocksplittingMax = 15;

    private static readonly int[] Order = new[]
        { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };

    // -------- 符号表（对应 Zopfli symbols.h 的查表分支）--------
    private static readonly int[] DistExtraBitsTable = new int[33];
    private static readonly int[] DistExtraValueTable = new int[33];
    private static readonly int[] DistSymbolTable = new int[33];
    private static readonly int[] LengthSymbolTable = new int[259];
    private static readonly int[] LengthExtraBitsTable = new int[259];
    private static readonly int[] LengthExtraValueTable = new int[259];
    private static readonly int[] LengthSymbolExtraBitsTable = new int[29];
    private static readonly int[] DistSymbolExtraBitsTable = new int[30];

    static Zopfli9()
    {
        for (int s = 257; s < 286; s++) LengthSymbolExtraBitsTable[s - 257] = GetLengthSymbolExtraBitsSlow(s);
        for (int s = 0; s < 30; s++) DistSymbolExtraBitsTable[s] = GetDistSymbolExtraBitsSlow(s);
        for (int l = 0; l < 259; l++)
        {
            LengthExtraBitsTable[l] = GetLengthExtraBitsSlow(l);
            LengthExtraValueTable[l] = GetLengthExtraBitsValueSlow(l);
            LengthSymbolTable[l] = GetLengthSymbolSlow(l);
        }
        for (int dist = 0; dist <= 32; dist++)
        {
            DistExtraBitsTable[dist] = GetDistExtraBitsSlow(dist);
            DistExtraValueTable[dist] = GetDistExtraBitsValueSlow(dist);
            DistSymbolTable[dist] = GetDistSymbolSlow(dist);
        }
    }

    private static int GetDistExtraBitsSlow(int dist)
    {
        if (dist < 5) return 0;
        if (dist < 9) return 1;
        if (dist < 17) return 2;
        if (dist < 33) return 3;
        if (dist < 65) return 4;
        if (dist < 129) return 5;
        if (dist < 257) return 6;
        if (dist < 513) return 7;
        if (dist < 1025) return 8;
        if (dist < 2049) return 9;
        if (dist < 4097) return 10;
        if (dist < 8193) return 11;
        if (dist < 16385) return 12;
        return 13;
    }

    private static int GetDistExtraBitsValueSlow(int dist)
    {
        if (dist < 5) return 0;
        if (dist < 9) return (dist - 5) & 1;
        if (dist < 17) return (dist - 9) & 3;
        if (dist < 33) return (dist - 17) & 7;
        if (dist < 65) return (dist - 33) & 15;
        if (dist < 129) return (dist - 65) & 31;
        if (dist < 257) return (dist - 129) & 63;
        if (dist < 513) return (dist - 257) & 127;
        if (dist < 1025) return (dist - 513) & 255;
        if (dist < 2049) return (dist - 1025) & 511;
        if (dist < 4097) return (dist - 2049) & 1023;
        if (dist < 8193) return (dist - 4097) & 2047;
        if (dist < 16385) return (dist - 8193) & 4095;
        return (dist - 16385) & 8191;
    }

    private static int GetDistSymbolSlow(int dist)
    {
        if (dist == 0) return 0;
        if (dist < 5) return dist - 1;
        for (int l = 2; l <= 14; l++)
        {
            int basev = 1 << l;
            if (dist < basev * 2)
            {
                int r = ((dist - 1) >> (l - 1)) & 1;
                return l * 2 + r;
            }
        }
        return 29;
    }

    // Zopfli 用位运算实现符号映射，这里按规范用线性区间查表构造同样的值。
    private static readonly int[] LenBase = new[]
        { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
    private static readonly int[] LenExtra = new[]
        { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };
    private static readonly int[] DistBase = new[]
        { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };

    private static int GetLengthExtraBitsSlow(int l)
    {
        if (l <= 2) return 0;
        int sym = GetLengthSymbolSlow(l);
        return LenExtra[sym - 257];
    }

    private static int GetLengthExtraBitsValueSlow(int l)
    {
        if (l <= 2 || l == 258) return 0;
        for (int s = 0; s < 29; s++)
        {
            int lo = LenBase[s];
            int hi = s < 28 ? LenBase[s] + (1 << LenExtra[s]) - 1 : 257;
            if (l >= lo && l <= hi) return l - lo;
        }
        return 0;
    }

    private static int GetLengthSymbolSlow(int l)
    {
        if (l <= 2) return 0;
        if (l == 258) return 285;
        for (int s = 0; s < 28; s++)
        {
            int lo = LenBase[s];
            int hi = LenBase[s] + (1 << LenExtra[s]) - 1;
            if (l >= lo && l <= hi) return s + 257;
        }
        return 285;
    }

    private static int GetLengthSymbolExtraBitsSlow(int s) { return LenExtra[s - 257]; }
    private static int GetDistSymbolExtraBitsSlow(int s) { return s < 4 ? 0 : (s - 2) >> 1; }

    private static readonly int[] DistBaseSpec = new[] { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
    private static int DistSymOf(int dist)
    {
        for (int i = 29; i >= 0; i--) if (dist >= DistBaseSpec[i]) return i;
        return 0;
    }

    private static int GetDistExtraBits(int dist) { return DistSymbolExtraBitsTable[DistSymOf(dist)]; }
    private static int GetDistExtraBitsValue(int dist) { return dist - DistBaseSpec[DistSymOf(dist)]; }
    private static int GetDistSymbol(int dist) { return DistSymOf(dist); }
    private static int GetLengthSymbol(int l) { return LengthSymbolTable[l]; }
    private static int GetLengthExtraBits(int l) { return LengthExtraBitsTable[l]; }
    private static int GetLengthExtraBitsValue(int l) { return LengthExtraValueTable[l]; }
    private static int GetLengthSymbolExtraBits(int s) { return LengthSymbolExtraBitsTable[s - 257]; }
    private static int GetDistSymbolExtraBits(int s) { return DistSymbolExtraBitsTable[s]; }

    // -------- 长度受限 Huffman（Katajainen 包合并算法，对应 katajainen.c）--------
    private sealed class PkgNode
    {
        public long Weight;
        public int Count;
        public PkgNode Tail;
    }

    private sealed class PkgPool
    {
        public PkgNode[] Nodes;
        public int Next;
        public PkgNode Get()
        {
            if (Next >= Nodes.Length)
            {
                PkgNode[] grown = new PkgNode[Nodes.Length * 2 + 64];
                Array.Copy(Nodes, grown, Nodes.Length);
                Nodes = grown;
            }
            PkgNode n = new PkgNode();
            Nodes[Next++] = n;
            return n;
        }
    }

    private static void BoundaryPM(PkgNode[][] lists, PkgNode[] leaves, int numsymbols, PkgPool pool, int index)
    {
        PkgNode newchain;
        PkgNode oldchain;
        int lastcount = lists[index][1].Count;
        if (index == 0 && lastcount >= numsymbols) return;
        newchain = pool.Get();
        oldchain = lists[index][1];
        lists[index][0] = oldchain;
        lists[index][1] = newchain;
        if (index == 0)
        {
            newchain.Weight = leaves[lastcount].Weight;
            newchain.Count = lastcount + 1;
            newchain.Tail = null;
        }
        else
        {
            long sum = lists[index - 1][0].Weight + lists[index - 1][1].Weight;
            if (lastcount < numsymbols && sum > leaves[lastcount].Weight)
            {
                newchain.Weight = leaves[lastcount].Weight;
                newchain.Count = lastcount + 1;
                newchain.Tail = oldchain.Tail;
            }
            else
            {
                newchain.Weight = sum;
                newchain.Count = lastcount;
                newchain.Tail = lists[index - 1][1];
                BoundaryPM(lists, leaves, numsymbols, pool, index - 1);
                BoundaryPM(lists, leaves, numsymbols, pool, index - 1);
            }
        }
    }

    private static void BoundaryPMFinal(PkgNode[][] lists, PkgNode[] leaves, int numsymbols, PkgPool pool, int index)
    {
        int lastcount = lists[index][1].Count;
        long sum = lists[index - 1][0].Weight + lists[index - 1][1].Weight;
        if (lastcount < numsymbols && sum > leaves[lastcount].Weight)
        {
            PkgNode newchain = pool.Get();
            PkgNode oldchain = lists[index][1].Tail;
            lists[index][1] = newchain;
            newchain.Count = lastcount + 1;
            newchain.Tail = oldchain;
            newchain.Weight = 0;
        }
        else
        {
            lists[index][1].Tail = lists[index - 1][1];
        }
    }

    private static void ExtractBitLengths(PkgNode chain, PkgNode[] leaves, int[] bitlengths)
    {
        int[] counts = new int[16];
        int end = 16;
        int ptr = 15;
        int value = 1;
        for (PkgNode node = chain; node != null; node = node.Tail)
        {
            counts[--end] = node.Count;
        }
        int val = counts[15];
        while (ptr >= end)
        {
            for (; val > counts[ptr - 1]; val--)
                bitlengths[leaves[val - 1].Count] = value;
            ptr--;
            value++;
        }
    }

    // frequencies: long[n]（用 long 存储 size_t），bitlengths 输出 unsigned。
    private static bool LengthLimitedCodeLengths(long[] frequencies, int n, int maxbits, int[] bitlengths)
    {
        int numsymbols = 0;
        PkgNode[] leaves = new PkgNode[n];
        for (int i = 0; i < n; i++)
        {
            bitlengths[i] = 0;
            if (frequencies[i] != 0)
            {
                PkgNode leaf = new PkgNode();
                leaf.Weight = frequencies[i];
                leaf.Count = i;
                leaves[numsymbols++] = leaf;
            }
        }
        if ((1L << maxbits) < numsymbols) return false;
        if (numsymbols == 0) return true;
        if (numsymbols == 1) { bitlengths[leaves[0].Count] = 1; return true; }
        if (numsymbols == 2) { bitlengths[leaves[0].Count] = 1; bitlengths[leaves[1].Count] = 1; return true; }
        // Stable sort: weight << 9 | count
        long[] keys = new long[numsymbols];
        for (int i = 0; i < numsymbols; i++)
        {
            if (leaves[i].Weight >= (1L << 54)) return false;
            keys[i] = (leaves[i].Weight << 9) | (uint)leaves[i].Count;
        }
        Array.Sort(keys);
        for (int i = 0; i < numsymbols; i++)
        {
            leaves[i] = new PkgNode();
            leaves[i].Weight = keys[i] >> 9;
            leaves[i].Count = (int)(keys[i] & 511);
        }
        if (numsymbols - 1 < maxbits) maxbits = numsymbols - 1;
        PkgPool pool = new PkgPool();
        pool.Nodes = new PkgNode[Math.Max(16, maxbits * 2 * numsymbols)];
        pool.Next = 0;
        PkgNode[][] lists = new PkgNode[maxbits][];
        PkgNode node0 = pool.Get();
        PkgNode node1 = pool.Get();
        node0.Weight = leaves[0].Weight; node0.Count = 1; node0.Tail = null;
        node1.Weight = leaves[1].Weight; node1.Count = 2; node1.Tail = null;
        for (int i = 0; i < maxbits; i++) { lists[i] = new PkgNode[2]; lists[i][0] = node0; lists[i][1] = node1; }
        int numBoundaryPMRuns = 2 * numsymbols - 4;
        for (int i = 0; i < numBoundaryPMRuns - 1; i++) BoundaryPM(lists, leaves, numsymbols, pool, maxbits - 1);
        BoundaryPMFinal(lists, leaves, numsymbols, pool, maxbits - 1);
        ExtractBitLengths(lists[maxbits - 1][1], leaves, bitlengths);
        return true;
    }

    // -------- 码长 → 符号（对应 tree.c ZopfliLengthsToSymbols）--------
    private static void LengthsToSymbols(int[] lengths, int n, int maxbits, int[] symbols)
    {
        int[] bl_count = new int[maxbits + 1];
        int[] next_code = new int[maxbits + 1];
        for (int i = 0; i < n; i++) symbols[i] = 0;
        for (int bits = 0; bits <= maxbits; bits++) bl_count[bits] = 0;
        for (int i = 0; i < n; i++) bl_count[lengths[i]]++;
        int code = 0;
        bl_count[0] = 0;
        for (int bits = 1; bits <= maxbits; bits++)
        {
            code = (code + bl_count[bits - 1]) << 1;
            next_code[bits] = code;
        }
        for (int i = 0; i < n; i++)
        {
            int len = lengths[i];
            if (len != 0) symbols[i] = next_code[len]++;
        }
    }

    // -------- 熵（对应 tree.c ZopfliCalculateEntropy）--------
    private static void CalculateEntropy(long[] count, int n, double[] bitlengths)
    {
        const double kInvLog2 = 1.4426950408889;
        long sum = 0;
        for (int i = 0; i < n; i++) sum += count[i];
        double log2sum = (sum == 0 ? Math.Log(n) : Math.Log(sum)) * kInvLog2;
        for (int i = 0; i < n; i++)
        {
            if (count[i] == 0) bitlengths[i] = log2sum;
            else bitlengths[i] = log2sum - Math.Log(count[i]) * kInvLog2;
            if (bitlengths[i] < 0 && bitlengths[i] > -1e-5) bitlengths[i] = 0;
        }
    }

    private static void CalculateBitLengths(long[] count, int n, int maxbits, int[] bitlengths)
    {
        LengthLimitedCodeLengths(count, n, maxbits, bitlengths);
    }

    // -------- LZ77 符号存储（对应 lz77.c ZopfliLZ77Store）--------
    private sealed class LZ77Store
    {
        public byte[] Data;
        public List<ushort> LitLens = new List<ushort>();
        public List<ushort> Dists = new List<ushort>();
        public List<int> Pos = new List<int>();
        public List<ushort> LlSymbol = new List<ushort>();
        public List<ushort> DSymbol = new List<ushort>();
        // 累积直方图：每 288/32 个符号一块（未使用压缩存储优化按需增长）
        public List<long> LlCounts = new List<long>();
        public List<long> DCounts = new List<long>();

        public LZ77Store(byte[] data) { Data = data; }

        public int Size { get { return LitLens.Count; } }

        public void Store(ushort length, ushort dist, int pos)
        {
            int origsize = LitLens.Count;
            int llstart = ZOPFLI_NUM_LL * (origsize / ZOPFLI_NUM_LL);
            int dstart = ZOPFLI_NUM_D * (origsize / ZOPFLI_NUM_D);
            if (origsize % ZOPFLI_NUM_LL == 0)
            {
                for (int i = 0; i < ZOPFLI_NUM_LL; i++)
                    LlCounts.Add(origsize == 0 ? 0 : LlCounts[origsize - ZOPFLI_NUM_LL + i]);
            }
            if (origsize % ZOPFLI_NUM_D == 0)
            {
                for (int i = 0; i < ZOPFLI_NUM_D; i++)
                    DCounts.Add(origsize == 0 ? 0 : DCounts[origsize - ZOPFLI_NUM_D + i]);
            }
            LitLens.Add(length);
            Dists.Add(dist);
            Pos.Add(pos);
            if (dist == 0)
            {
                LlSymbol.Add(length);
                DSymbol.Add(0);
                LlCounts[llstart + length]++;
            }
            else
            {
                int ls = GetLengthSymbol(length);
                int ds = GetDistSymbol(dist);
                LlSymbol.Add((ushort)ls);
                DSymbol.Add((ushort)ds);
                LlCounts[llstart + ls]++;
                DCounts[dstart + ds]++;
            }
        }

        public void Append(LZ77Store other)
        {
            for (int i = 0; i < other.Size; i++)
                Store(other.LitLens[i], other.Dists[i], other.Pos[i]);
        }

        public LZ77Store Clone()
        {
            LZ77Store d = new LZ77Store(Data);
            d.LitLens = new List<ushort>(LitLens);
            d.Dists = new List<ushort>(Dists);
            d.Pos = new List<int>(Pos);
            d.LlSymbol = new List<ushort>(LlSymbol);
            d.DSymbol = new List<ushort>(DSymbol);
            d.LlCounts = new List<long>(LlCounts);
            d.DCounts = new List<long>(DCounts);
            return d;
        }

        public int GetByteRange(int lstart, int lend)
        {
            if (lstart == lend) return 0;
            int l = lend - 1;
            return Pos[l] + (Dists[l] == 0 ? 1 : LitLens[l]) - Pos[lstart];
        }

        private void GetHistogramAt(int lpos, long[] ll_counts, long[] d_counts)
        {
            int llpos = ZOPFLI_NUM_LL * (lpos / ZOPFLI_NUM_LL);
            int dpos = ZOPFLI_NUM_D * (lpos / ZOPFLI_NUM_D);
            for (int i = 0; i < ZOPFLI_NUM_LL; i++) ll_counts[i] = LlCounts[llpos + i];
            for (int i = lpos + 1; i < llpos + ZOPFLI_NUM_LL && i < Size; i++) ll_counts[LlSymbol[i]]--;
            for (int i = 0; i < ZOPFLI_NUM_D; i++) d_counts[i] = DCounts[dpos + i];
            for (int i = lpos + 1; i < dpos + ZOPFLI_NUM_D && i < Size; i++)
                if (Dists[i] != 0) d_counts[DSymbol[i]]--;
        }

        public void GetHistogram(int lstart, int lend, long[] ll_counts, long[] d_counts)
        {
            if (lstart + ZOPFLI_NUM_LL * 3 > lend)
            {
                for (int i = 0; i < ZOPFLI_NUM_LL; i++) ll_counts[i] = 0;
                for (int i = 0; i < ZOPFLI_NUM_D; i++) d_counts[i] = 0;
                for (int i = lstart; i < lend; i++)
                {
                    ll_counts[LlSymbol[i]]++;
                    if (Dists[i] != 0) d_counts[DSymbol[i]]++;
                }
            }
            else
            {
                GetHistogramAt(lend - 1, ll_counts, d_counts);
                if (lstart > 0)
                {
                    long[] ll2 = new long[ZOPFLI_NUM_LL];
                    long[] d2 = new long[ZOPFLI_NUM_D];
                    GetHistogramAt(lstart - 1, ll2, d2);
                    for (int i = 0; i < ZOPFLI_NUM_LL; i++) ll_counts[i] -= ll2[i];
                    for (int i = 0; i < ZOPFLI_NUM_D; i++) d_counts[i] -= d2[i];
                }
            }
        }
    }

    // -------- 最长匹配缓存（对应 cache.c）--------
    private sealed class LongestMatchCache
    {
        public ushort[] Length;
        public ushort[] Dist;
        public byte[] Sublen;

        public LongestMatchCache(int blocksize)
        {
            Length = new ushort[blocksize];
            Dist = new ushort[blocksize];
            Sublen = new byte[ZOPFLI_CACHE_LENGTH * 3 * blocksize];
            for (int i = 0; i < blocksize; i++) { Length[i] = 1; Dist[i] = 0; }
        }

        public int MaxCachedSublen(int pos)
        {
            int c = ZOPFLI_CACHE_LENGTH * pos * 3;
            if (Sublen[c + 1] == 0 && Sublen[c + 2] == 0) return 0;
            return Sublen[c + (ZOPFLI_CACHE_LENGTH - 1) * 3] + 3;
        }

        public void SublenToCache(ushort[] sublen, int pos, int length)
        {
            int c = ZOPFLI_CACHE_LENGTH * pos * 3;
            int j = 0;
            int bestlength = 0;
            if (length < 3) return;
            for (int i = 3; i <= length; i++)
            {
                if (i == length || sublen[i] != sublen[i + 1])
                {
                    Sublen[c + j * 3] = (byte)(i - 3);
                    Sublen[c + j * 3 + 1] = (byte)(sublen[i] % 256);
                    Sublen[c + j * 3 + 2] = (byte)((sublen[i] >> 8) % 256);
                    bestlength = i;
                    j++;
                    if (j >= ZOPFLI_CACHE_LENGTH) break;
                }
            }
            if (j < ZOPFLI_CACHE_LENGTH) Sublen[c + (ZOPFLI_CACHE_LENGTH - 1) * 3] = (byte)(bestlength - 3);
        }

        public void CacheToSublen(int pos, int length, ushort[] sublen)
        {
            int c = ZOPFLI_CACHE_LENGTH * pos * 3;
            int maxlength = MaxCachedSublen(pos);
            int prevlength = 0;
            if (length < 3) return;
            for (int j = 0; j < ZOPFLI_CACHE_LENGTH; j++)
            {
                int len = Sublen[c + j * 3] + 3;
                int dist = Sublen[c + j * 3 + 1] + 256 * Sublen[c + j * 3 + 2];
                for (int i = prevlength; i <= len; i++) sublen[i] = (ushort)dist;
                if (len == maxlength) break;
                prevlength = len + 1;
            }
        }
    }

    // -------- 哈希（对应 hash.c，全部条件编译开启）--------
    private sealed class Hash
    {
        public int[] Head = new int[65536];
        public ushort[] Prev = new ushort[ZOPFLI_WINDOW_SIZE];
        public int[] Hashval = new int[ZOPFLI_WINDOW_SIZE];
        public ushort[] Same = new ushort[ZOPFLI_WINDOW_SIZE];
        public int[] Head2 = new int[65536];
        public ushort[] Prev2 = new ushort[ZOPFLI_WINDOW_SIZE];
        public int[] Hashval2 = new int[ZOPFLI_WINDOW_SIZE];
        public int Val;
        public int Val2;

        public void Reset()
        {
            Val = 0;
            for (int i = 0; i < 65536; i++) { Head[i] = -1; Head2[i] = -1; }
            for (int i = 0; i < ZOPFLI_WINDOW_SIZE; i++)
            {
                Prev[i] = (ushort)i; Prev2[i] = (ushort)i;
                Hashval[i] = -1; Hashval2[i] = -1; Same[i] = 0;
            }
            Val2 = 0;
        }

        private void UpdateHashValue(byte c)
        {
            Val = ((Val << HASH_SHIFT) ^ c) & HASH_MASK;
        }

        public void Warmup(byte[] array, int pos, int end)
        {
            UpdateHashValue(array[pos]);
            if (pos + 1 < end) UpdateHashValue(array[pos + 1]);
        }

        public void Update(byte[] array, int pos, int end)
        {
            int hpos = pos & ZOPFLI_WINDOW_MASK;
            int amount = 0;
            UpdateHashValue(pos + ZOPFLI_MIN_MATCH <= end ? array[pos + ZOPFLI_MIN_MATCH - 1] : (byte)0);
            Hashval[hpos] = Val;
            if (Head[Val] != -1 && Hashval[Head[Val]] == Val) Prev[hpos] = (ushort)Head[Val];
            else Prev[hpos] = (ushort)hpos;
            Head[Val] = hpos;
            if (Same[(pos - 1) & ZOPFLI_WINDOW_MASK] > 1) amount = Same[(pos - 1) & ZOPFLI_WINDOW_MASK] - 1;
            while (pos + amount + 1 < end && array[pos] == array[pos + amount + 1] && amount < 65535) amount++;
            Same[hpos] = (ushort)amount;
            Val2 = ((Same[hpos] - ZOPFLI_MIN_MATCH) & 255) ^ Val;
            Hashval2[hpos] = Val2;
            if (Head2[Val2] != -1 && Hashval2[Head2[Val2]] == Val2) Prev2[hpos] = (ushort)Head2[Val2];
            else Prev2[hpos] = (ushort)hpos;
            Head2[Val2] = hpos;
        }
    }

    // -------- 块状态（对应 lz77.c ZopfliBlockState）--------
    private sealed class BlockState
    {
        public LongestMatchCache Lmc;
        public int Blockstart;
        public int Blockend;
        public BlockState(int blockstart, int blockend, bool addLmc)
        {
            Blockstart = blockstart;
            Blockend = blockend;
            if (addLmc) Lmc = new LongestMatchCache(blockend - blockstart);
            else Lmc = null;
        }
    }

    private static int GetMatch(byte[] data, int scan, int match, int end, int safeEnd)
    {
        while (scan < safeEnd)
        {
            if (data[scan] != data[match] || data[scan + 1] != data[match + 1] ||
                data[scan + 2] != data[match + 2] || data[scan + 3] != data[match + 3] ||
                data[scan + 4] != data[match + 4] || data[scan + 5] != data[match + 5] ||
                data[scan + 6] != data[match + 6] || data[scan + 7] != data[match + 7]) break;
            scan += 8; match += 8;
        }
        while (scan < end && data[scan] == data[match]) { scan++; match++; }
        return scan;
    }

    private static bool TryGetFromLongestMatchCache(BlockState s, int pos, ref int limit,
        ushort[] sublen, out ushort distance, out ushort length)
    {
        distance = 0; length = 0;
        int lmcpos = pos - s.Blockstart;
        bool cacheAvailable = s.Lmc != null && (s.Lmc.Length[lmcpos] == 0 || s.Lmc.Dist[lmcpos] != 0);
        int maxCache = s.Lmc != null ? s.Lmc.MaxCachedSublen(lmcpos) : 0;
        bool limitOk = cacheAvailable && (limit == ZOPFLI_MAX_MATCH || s.Lmc.Length[lmcpos] <= limit ||
            (sublen != null && maxCache >= limit));
        if (s.Lmc != null && limitOk && cacheAvailable)
        {
            if (sublen == null || s.Lmc.Length[lmcpos] <= maxCache)
            {
                length = s.Lmc.Length[lmcpos];
                if (length > limit) length = (ushort)limit;
                if (sublen != null)
                {
                    s.Lmc.CacheToSublen(lmcpos, length, sublen);
                    distance = sublen[length];
                }
                else distance = s.Lmc.Dist[lmcpos];
                return true;
            }
            limit = s.Lmc.Length[lmcpos];
        }
        return false;
    }

    private static void StoreInLongestMatchCache(BlockState s, int pos, int limit,
        ushort[] sublen, ushort distance, ushort length)
    {
        int lmcpos = pos - s.Blockstart;
        bool cacheAvailable = s.Lmc != null && (s.Lmc.Length[lmcpos] == 0 || s.Lmc.Dist[lmcpos] != 0);
        if (s.Lmc != null && limit == ZOPFLI_MAX_MATCH && sublen != null && !cacheAvailable)
        {
            s.Lmc.Dist[lmcpos] = length < ZOPFLI_MIN_MATCH ? (ushort)0 : distance;
            s.Lmc.Length[lmcpos] = length < ZOPFLI_MIN_MATCH ? (ushort)0 : length;
            s.Lmc.SublenToCache(sublen, lmcpos, length);
        }
    }

    // 对应 lz77.c ZopfliFindLongestMatch：返回最优长度和距离，按需填 sublen[3..length]（各长度对应的最近距离）。
    private static void FindLongestMatch(BlockState s, Hash h, byte[] array, int pos, int size, int limit,
        ushort[] sublen, out ushort distance, out ushort length)
    {
        int hpos = pos & ZOPFLI_WINDOW_MASK;
        int bestdist = 0;
        int bestlength = 1;
        int chainCounter = ZOPFLI_MAX_CHAIN_HITS;
        int p, pp;
        int dist;
        if (TryGetFromLongestMatchCache(s, pos, ref limit, sublen, out distance, out length)) return;
        if (size - pos < ZOPFLI_MIN_MATCH) { length = 0; distance = 0; return; }
        if (pos + limit > size) limit = size - pos;
        int arrayend = pos + limit;
        int arrayendSafe = arrayend - 8;
        int hval = h.Val;
        pp = h.Head[hval];
        p = h.Prev[pp];
        dist = p < pp ? pp - p : ((ZOPFLI_WINDOW_SIZE - p) + pp);
        int curHead = hval;
        int[] curHeadArr = h.Head;
        ushort[] curPrevArr = h.Prev;
        int[] curHashvalArr = h.Hashval;
        while (dist < ZOPFLI_WINDOW_SIZE)
        {
            int currentlength = 0;
            if (dist > 0)
            {
                int scan = pos;
                int match = pos - dist;
                if (pos + bestlength >= size || array[scan + bestlength] == array[match + bestlength])
                {
                    int same0 = h.Same[pos & ZOPFLI_WINDOW_MASK];
                    if (same0 > 2 && array[scan] == array[match])
                    {
                        int same1 = h.Same[(pos - dist) & ZOPFLI_WINDOW_MASK];
                        int same = same0 < same1 ? same0 : same1;
                        if (same > limit) same = limit;
                        scan += same; match += same;
                    }
                    scan = GetMatch(array, scan, match, arrayend, arrayendSafe);
                    currentlength = scan - pos;
                }
            }
            if (currentlength > bestlength)
            {
                if (sublen != null)
                {
                    for (int j = bestlength + 1; j <= currentlength; j++) sublen[j] = (ushort)dist;
                }
                bestdist = dist;
                bestlength = currentlength;
                if (currentlength >= limit) break;
            }
            if (curHeadArr != h.Head2 && bestlength >= h.Same[hpos] && h.Val2 == h.Hashval2[p])
            {
                curHeadArr = h.Head2;
                curPrevArr = h.Prev2;
                curHashvalArr = h.Hashval2;
                curHead = h.Val2;
            }
            pp = p;
            p = curPrevArr[p];
            if (p == pp) break;
            dist += p < pp ? pp - p : ((ZOPFLI_WINDOW_SIZE - p) + pp);
            chainCounter--;
            if (chainCounter <= 0) break;
        }
        StoreInLongestMatchCache(s, pos, limit, sublen, (ushort)bestdist, (ushort)bestlength);
        length = (ushort)bestlength;
        distance = (ushort)bestdist;
    }

    private static int GetLengthScore(int length, int distance)
    {
        return distance > 1024 ? length - 1 : length;
    }

    private static void VerifyLenDist(byte[] data, int datasize, int pos, int dist, int length)
    {
        for (int i = 0; i < length; i++)
        {
            if (data[pos - dist + i] != data[pos + i]) throw new InvalidOperationException("VerifyLenDist failed");
        }
    }

    // 对应 lz77.c ZopfliLZ77Greedy（含 ZOPFLI_LAZY_MATCHING）。
    private static void LZ77Greedy(BlockState s, byte[] input, int instart, int inend, LZ77Store store, Hash h)
    {
        int i, j;
        ushort leng, dist;
        int lengthscore;
        int windowstart = instart > ZOPFLI_WINDOW_SIZE ? instart - ZOPFLI_WINDOW_SIZE : 0;
        ushort[] dummySublen = new ushort[259];
        int prevLength = 0;
        int prevMatch = 0;
        int prevLengthScore;
        bool matchAvailable = false;
        if (instart == inend) return;
        h.Reset();
        h.Warmup(input, windowstart, inend);
        for (i = windowstart; i < instart; i++) h.Update(input, i, inend);
        for (i = instart; i < inend; i++)
        {
            h.Update(input, i, inend);
            FindLongestMatch(s, h, input, i, inend, ZOPFLI_MAX_MATCH, dummySublen, out dist, out leng);
            lengthscore = GetLengthScore(leng, dist);
            prevLengthScore = GetLengthScore(prevLength, prevMatch);
            if (matchAvailable)
            {
                matchAvailable = false;
                if (lengthscore > prevLengthScore + 1)
                {
                    store.Store(input[i - 1], 0, i - 1);
                    if (lengthscore >= ZOPFLI_MIN_MATCH && leng < ZOPFLI_MAX_MATCH)
                    {
                        matchAvailable = true;
                        prevLength = leng;
                        prevMatch = dist;
                        continue;
                    }
                }
                else
                {
                    leng = (ushort)prevLength;
                    dist = (ushort)prevMatch;
                    lengthscore = prevLengthScore;
                    VerifyLenDist(input, inend, i - 1, dist, leng);
                    store.Store(leng, dist, i - 1);
                    for (j = 2; j < leng; j++)
                    {
                        i++;
                        h.Update(input, i, inend);
                    }
                    continue;
                }
            }
            else if (lengthscore >= ZOPFLI_MIN_MATCH && leng < ZOPFLI_MAX_MATCH)
            {
                matchAvailable = true;
                prevLength = leng;
                prevMatch = dist;
                continue;
            }
            if (lengthscore >= ZOPFLI_MIN_MATCH)
            {
                VerifyLenDist(input, inend, i, dist, leng);
                store.Store(leng, dist, i);
            }
            else
            {
                leng = 1;
                store.Store(input[i], 0, i);
            }
            for (j = 1; j < leng; j++)
            {
                i++;
                h.Update(input, i, inend);
            }
        }
    }

    // -------- 迭代最优解析（对应 squeeze.c）--------
    private sealed class SymbolStats
    {
        public long[] Litlens = new long[ZOPFLI_NUM_LL];
        public long[] Dists = new long[ZOPFLI_NUM_D];
        public double[] LlSymbols = new double[ZOPFLI_NUM_LL];
        public double[] DSymbols = new double[ZOPFLI_NUM_D];
    }

    private sealed class RanState { public uint M_w; public uint M_z; }

    private static RanState InitRanState() { RanState s = new RanState(); s.M_w = 1; s.M_z = 2; return s; }

    private static uint Ran(RanState state)
    {
        state.M_z = (uint)(36969 * (state.M_z & 65535) + (state.M_z >> 16));
        state.M_w = (uint)(18000 * (state.M_w & 65535) + (state.M_w >> 16));
        return (state.M_z << 16) + state.M_w;
    }

    private static void RandomizeFreqs(RanState state, long[] freqs, int n)
    {
        for (int i = 0; i < n; i++)
            if ((Ran(state) >> 4) % 3 == 0) freqs[i] = freqs[Ran(state) % n];
    }

    private static void RandomizeStatFreqs(ref RanState state, SymbolStats stats)
    {
        RandomizeFreqs(state, stats.Litlens, ZOPFLI_NUM_LL);
        RandomizeFreqs(state, stats.Dists, ZOPFLI_NUM_D);
        stats.Litlens[256] = 1;
    }

    private static void ClearStatFreqs(SymbolStats stats)
    {
        for (int i = 0; i < ZOPFLI_NUM_LL; i++) stats.Litlens[i] = 0;
        for (int i = 0; i < ZOPFLI_NUM_D; i++) stats.Dists[i] = 0;
    }

    private static void CopyStats(SymbolStats source, SymbolStats dest)
    {
        Array.Copy(source.Litlens, dest.Litlens, ZOPFLI_NUM_LL);
        Array.Copy(source.Dists, dest.Dists, ZOPFLI_NUM_D);
    }

    private static void CopyStatsFull(SymbolStats source, SymbolStats dest)
    {
        Array.Copy(source.Litlens, dest.Litlens, ZOPFLI_NUM_LL);
        Array.Copy(source.Dists, dest.Dists, ZOPFLI_NUM_D);
        Array.Copy(source.LlSymbols, dest.LlSymbols, ZOPFLI_NUM_LL);
        Array.Copy(source.DSymbols, dest.DSymbols, ZOPFLI_NUM_D);
    }

    private static void AddWeightedStatFreqs(SymbolStats stats1, double w1, SymbolStats stats2, double w2, SymbolStats result)
    {
        for (int i = 0; i < ZOPFLI_NUM_LL; i++)
            result.Litlens[i] = (long)(stats1.Litlens[i] * w1 + stats2.Litlens[i] * w2);
        for (int i = 0; i < ZOPFLI_NUM_D; i++)
            result.Dists[i] = (long)(stats1.Dists[i] * w1 + stats2.Dists[i] * w2);
        result.Dists[0] = 0; result.Dists[1] = 0;
    }

    private static void GetStatistics(LZ77Store store, SymbolStats stats)
    {
        for (int i = 0; i < store.Size; i++)
        {
            if (store.Dists[i] == 0) stats.Litlens[store.LitLens[i]]++;
            else
            {
                stats.Litlens[GetLengthSymbol(store.LitLens[i])]++;
                stats.Dists[GetDistSymbol(store.Dists[i])]++;
            }
        }
        stats.Litlens[256] = 1;
        CalculateEntropy(stats.Litlens, ZOPFLI_NUM_LL, stats.LlSymbols);
        CalculateEntropy(stats.Dists, ZOPFLI_NUM_D, stats.DSymbols);
    }

    // 成本模型：dist==0 表示字面量。
    private static double GetCostStat(SymbolStats stats, int litlen, int dist)
    {
        if (dist == 0) return stats.LlSymbols[litlen];
        int lsym = GetLengthSymbol(litlen);
        int lbits = GetLengthExtraBits(litlen);
        int dsym = GetDistSymbol(dist);
        int dbits = GetDistExtraBits(dist);
        return lbits + dbits + stats.LlSymbols[lsym] + stats.DSymbols[dsym];
    }

    private static double GetCostModelMinCost(SymbolStats stats)
    {
        int bestlength = 0;
        int bestdist = 0;
        double mincost = ZOPFLI_LARGE_FLOAT;
        for (int i = 3; i < 259; i++)
        {
            double c = GetCostStat(stats, i, 1);
            if (c < mincost) { bestlength = i; mincost = c; }
        }
        int[] dsymbols = new int[] { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
        mincost = ZOPFLI_LARGE_FLOAT;
        for (int i = 0; i < 30; i++)
        {
            double c = GetCostStat(stats, 3, dsymbols[i]);
            if (c < mincost) { bestdist = dsymbols[i]; mincost = c; }
        }
        return GetCostStat(stats, bestlength, bestdist);
    }

    // 对应 squeeze.c GetBestLengths：DAG 最短路，length_array 记录到达每个字节所选的长度。
    private static double GetBestLengths(BlockState s, byte[] input, int instart, int inend,
        SymbolStats stats, ushort[] lengthArray, Hash h, float[] costs)
    {
        int blocksize = inend - instart;
        int i, k, kend;
        ushort leng, dist;
        ushort[] sublen = new ushort[259];
        int windowstart = instart > ZOPFLI_WINDOW_SIZE ? instart - ZOPFLI_WINDOW_SIZE : 0;
        double result;
        double mincost = GetCostModelMinCost(stats);
        double mincostaddcostj;
        if (instart == inend) return 0;
        h.Reset();
        h.Warmup(input, windowstart, inend);
        for (i = windowstart; i < instart; i++) h.Update(input, i, inend);
        for (i = 1; i <= blocksize; i++) costs[i] = (float)ZOPFLI_LARGE_FLOAT;
        costs[0] = 0;
        lengthArray[0] = 0;
        for (i = instart; i < inend; i++)
        {
            int j = i - instart;
            h.Update(input, i, inend);
            if (h.Same[i & ZOPFLI_WINDOW_MASK] > ZOPFLI_MAX_MATCH * 2
                && i > instart + ZOPFLI_MAX_MATCH + 1
                && i + ZOPFLI_MAX_MATCH * 2 + 1 < inend
                && h.Same[(i - ZOPFLI_MAX_MATCH) & ZOPFLI_WINDOW_MASK] > ZOPFLI_MAX_MATCH)
            {
                double symbolcost = GetCostStat(stats, ZOPFLI_MAX_MATCH, 1);
                for (k = 0; k < ZOPFLI_MAX_MATCH; k++)
                {
                    costs[j + ZOPFLI_MAX_MATCH] = (float)(costs[j] + symbolcost);
                    lengthArray[j + ZOPFLI_MAX_MATCH] = ZOPFLI_MAX_MATCH;
                    i++;
                    j++;
                    h.Update(input, i, inend);
                }
            }
            FindLongestMatch(s, h, input, i, inend, ZOPFLI_MAX_MATCH, sublen, out dist, out leng);
            if (i + 1 <= inend)
            {
                double newCost = GetCostStat(stats, input[i], 0) + costs[j];
                if (newCost < costs[j + 1])
                {
                    costs[j + 1] = (float)newCost;
                    lengthArray[j + 1] = 1;
                }
            }
            kend = Math.Min(leng, inend - i);
            mincostaddcostj = mincost + costs[j];
            for (k = 3; k <= kend; k++)
            {
                double newCost;
                if (costs[j + k] <= mincostaddcostj) continue;
                newCost = GetCostStat(stats, k, sublen[k]) + costs[j];
                if (newCost < costs[j + k])
                {
                    costs[j + k] = (float)newCost;
                    lengthArray[j + k] = (ushort)k;
                }
            }
        }
        result = costs[blocksize];
        return result;
    }

    private static List<ushort> TraceBackwards(int size, ushort[] lengthArray)
    {
        List<ushort> path = new List<ushort>();
        if (size == 0) return path;
        int index = size;
        for (;;)
        {
            path.Add(lengthArray[index]);
            index -= lengthArray[index];
            if (index == 0) break;
        }
        path.Reverse();
        return path;
    }

    private static void FollowPath(BlockState s, byte[] input, int instart, int inend,
        List<ushort> path, LZ77Store store, Hash h)
    {
        int pos;
        int windowstart = instart > ZOPFLI_WINDOW_SIZE ? instart - ZOPFLI_WINDOW_SIZE : 0;
        if (instart == inend) return;
        h.Reset();
        h.Warmup(input, windowstart, inend);
        for (int i = windowstart; i < instart; i++) h.Update(input, i, inend);
        pos = instart;
        for (int i = 0; i < path.Count; i++)
        {
            int length = path[i];
            ushort dummyLength;
            ushort dist;
            h.Update(input, pos, inend);
            if (length >= ZOPFLI_MIN_MATCH)
            {
                FindLongestMatch(s, h, input, pos, inend, length, null, out dist, out dummyLength);
                VerifyLenDist(input, inend, pos, dist, length);
                store.Store((ushort)length, dist, pos);
            }
            else
            {
                length = 1;
                store.Store(input[pos], 0, pos);
            }
            for (int j = 1; j < length; j++) h.Update(input, pos + j, inend);
            pos += length;
        }
    }

    private static double LZ77OptimalRun(BlockState s, byte[] input, int instart, int inend,
        ushort[] lengthArray, SymbolStats stats, LZ77Store store, Hash h, float[] costs)
    {
        double cost = GetBestLengths(s, input, instart, inend, stats, lengthArray, h, costs);
        List<ushort> path = TraceBackwards(inend - instart, lengthArray);
        FollowPath(s, input, instart, inend, path, store, h);
        return cost;
    }

    // 对应 squeeze.c ZopfliLZ77Optimal。
    private static void LZ77Optimal(BlockState s, byte[] input, int instart, int inend, int numiterations, LZ77Store store)
    {
        int blocksize = inend - instart;
        ushort[] lengthArray = new ushort[blocksize + 1];
        LZ77Store currentstore = new LZ77Store(input);
        Hash h = new Hash();
        SymbolStats stats = new SymbolStats();
        SymbolStats beststats = new SymbolStats();
        SymbolStats laststats = new SymbolStats();
        float[] costs = new float[blocksize + 1];
        double cost;
        double bestcost = ZOPFLI_LARGE_FLOAT;
        double lastcost = 0;
        RanState ranState = InitRanState();
        int lastrandomstep = -1;
        LZ77Greedy(s, input, instart, inend, currentstore, h);
        GetStatistics(currentstore, stats);
        for (int i = 0; i < numiterations; i++)
        {
            currentstore = new LZ77Store(input);
            LZ77OptimalRun(s, input, instart, inend, lengthArray, stats, currentstore, h, costs);
            cost = CalculateBlockSize(currentstore, 0, currentstore.Size, 2);
            if (cost < bestcost)
            {
                store.LitLens = new List<ushort>(currentstore.LitLens);
                store.Dists = new List<ushort>(currentstore.Dists);
                store.Pos = new List<int>(currentstore.Pos);
                store.LlSymbol = new List<ushort>(currentstore.LlSymbol);
                store.DSymbol = new List<ushort>(currentstore.DSymbol);
                store.LlCounts = new List<long>(currentstore.LlCounts);
                store.DCounts = new List<long>(currentstore.DCounts);
                CopyStatsFull(stats, beststats);
                bestcost = cost;
            }
            CopyStatsFull(stats, laststats);
            ClearStatFreqs(stats);
            GetStatistics(currentstore, stats);
            if (lastrandomstep != -1)
            {
                AddWeightedStatFreqs(stats, 1.0, laststats, 0.5, stats);
                CalculateEntropy(stats.Litlens, ZOPFLI_NUM_LL, stats.LlSymbols);
                CalculateEntropy(stats.Dists, ZOPFLI_NUM_D, stats.DSymbols);
            }
            if (i > 5 && cost == lastcost)
            {
                CopyStatsFull(beststats, stats);
                RandomizeStatFreqs(ref ranState, stats);
                CalculateEntropy(stats.Litlens, ZOPFLI_NUM_LL, stats.LlSymbols);
                CalculateEntropy(stats.Dists, ZOPFLI_NUM_D, stats.DSymbols);
                lastrandomstep = i;
            }
            lastcost = cost;
        }
    }

    // -------- 块编码（对应 deflate.c）--------
    private sealed class BitWriter
    {
        public List<byte> Out = new List<byte>();
        public int Bp = 0;

        public void AddBit(int bit)
        {
            if (Bp == 0) Out.Add(0);
            Out[Out.Count - 1] |= (byte)(bit << Bp);
            Bp = (Bp + 1) & 7;
        }

        public void AddBits(int symbol, int length)
        {
            for (int i = 0; i < length; i++) AddBit((symbol >> i) & 1);
        }

        public void AddHuffmanBits(int symbol, int length)
        {
            for (int i = 0; i < length; i++) AddBit((symbol >> (length - i - 1)) & 1);
        }
    }

    private static void PatchDistanceCodesForBuggyDecoders(int[] d_lengths)
    {
        int num_dist_codes = 0;
        for (int i = 0; i < 30; i++)
        {
            if (d_lengths[i] != 0) num_dist_codes++;
            if (num_dist_codes >= 2) return;
        }
        if (num_dist_codes == 1) d_lengths[d_lengths[0] != 0 ? 1 : 0] = 1;
        else if (num_dist_codes == 0) { d_lengths[0] = 1; d_lengths[1] = 1; }
    }

    private static int AbsDiff(int x, int y) { return x > y ? x - y : y - x; }

    // 对应 deflate.c OptimizeHuffmanForRle：把直方图改得更容易被 RLE 压缩。
    private static void OptimizeHuffmanForRle(int length, long[] counts)
    {
        int i, k, stride;
        long symbol, sum, limit;
        while (length > 0)
        {
            if (counts[length - 1] != 0) break;
            length--;
        }
        if (length == 0) return;
        bool[] good_for_rle = new bool[length];
        symbol = counts[0];
        stride = 0;
        for (i = 0; i <= length; i++)
        {
            if (i == length || counts[i] != symbol)
            {
                if ((symbol == 0 && stride >= 5) || (symbol != 0 && stride >= 7))
                    for (k = 0; k < stride; k++) good_for_rle[i - k - 1] = true;
                stride = 1;
                if (i != length) symbol = counts[i];
            }
            else stride++;
        }
        stride = 0;
        limit = counts[0];
        sum = 0;
        for (i = 0; i <= length; i++)
        {
            if (i == length || good_for_rle[i] || AbsDiff((int)counts[i], (int)limit) >= 4)
            {
                if (stride >= 4 || (stride >= 3 && sum == 0))
                {
                    long count = (sum + stride / 2) / stride;
                    if (count < 1) count = 1;
                    if (sum == 0) count = 0;
                    for (k = 0; k < stride; k++) counts[i - k - 1] = count;
                }
                stride = 0;
                sum = 0;
                if (i < length - 3)
                    limit = (counts[i] + counts[i + 1] + counts[i + 2] + counts[i + 3] + 2) / 4;
                else if (i < length) limit = counts[i];
                else limit = 0;
            }
            stride++;
            if (i != length) sum += counts[i];
        }
    }

    private static void GetFixedTree(int[] ll_lengths, int[] d_lengths)
    {
        for (int i = 0; i < 144; i++) ll_lengths[i] = 8;
        for (int i = 144; i < 256; i++) ll_lengths[i] = 9;
        for (int i = 256; i < 280; i++) ll_lengths[i] = 7;
        for (int i = 280; i < 288; i++) ll_lengths[i] = 8;
        for (int i = 0; i < 32; i++) d_lengths[i] = 5;
    }

    // 对应 deflate.c EncodeTree：把码长表按 RLE 编码，use_16/17/18 开关组合取最优。
    // out 非空时写位，返回编码位长。
    private static int EncodeTree(int[] ll_lengths, int[] d_lengths, int use16, int use17, int use18, BitWriter w)
    {
        int hlit = 29;
        int hdist = 29;
        int hclen;
        int hlit2;
        long[] clcounts = new long[19];
        int[] clcl = new int[19];
        int[] clsymbols = new int[19];
        bool size_only = w == null;
        int result_size = 0;
        List<int> rle = size_only ? null : new List<int>();
        List<int> rle_bits = size_only ? null : new List<int>();
        while (hlit > 0 && ll_lengths[257 + hlit - 1] == 0) hlit--;
        while (hdist > 0 && d_lengths[1 + hdist - 1] == 0) hdist--;
        hlit2 = hlit + 257;
        int lld_total = hlit2 + hdist + 1;
        for (int i = 0; i < lld_total; i++)
        {
            int symbol = i < hlit2 ? ll_lengths[i] : d_lengths[i - hlit2];
            int count = 1;
            if (use16 != 0 || (symbol == 0 && (use17 != 0 || use18 != 0)))
            {
                for (int j = i + 1; j < lld_total && symbol == (j < hlit2 ? ll_lengths[j] : d_lengths[j - hlit2]); j++) count++;
            }
            i += count - 1;
            if (symbol == 0 && count >= 3)
            {
                if (use18 != 0)
                {
                    while (count >= 11)
                    {
                        int count2 = count > 138 ? 138 : count;
                        if (!size_only) { rle.Add(18); rle_bits.Add(count2 - 11); }
                        clcounts[18]++;
                        count -= count2;
                    }
                }
                if (use17 != 0)
                {
                    while (count >= 3)
                    {
                        int count2 = count > 10 ? 10 : count;
                        if (!size_only) { rle.Add(17); rle_bits.Add(count2 - 3); }
                        clcounts[17]++;
                        count -= count2;
                    }
                }
            }
            if (use16 != 0 && count >= 4)
            {
                count--;
                clcounts[symbol]++;
                if (!size_only) { rle.Add(symbol); rle_bits.Add(0); }
                while (count >= 3)
                {
                    int count2 = count > 6 ? 6 : count;
                    if (!size_only) { rle.Add(16); rle_bits.Add(count2 - 3); }
                    clcounts[16]++;
                    count -= count2;
                }
            }
            clcounts[symbol] += count;
            while (count > 0)
            {
                if (!size_only) { rle.Add(symbol); rle_bits.Add(0); }
                count--;
            }
        }
        CalculateBitLengths(clcounts, 19, 7, clcl);
        if (!size_only) LengthsToSymbols(clcl, 19, 7, clsymbols);
        hclen = 15;
        while (hclen > 0 && clcounts[Order[hclen + 4 - 1]] == 0) hclen--;
        if (!size_only)
        {
            w.AddBits(hlit, 5);
            w.AddBits(hdist, 5);
            w.AddBits(hclen, 4);
            for (int i = 0; i < hclen + 4; i++) w.AddBits(clcl[Order[i]], 3);
            for (int i = 0; i < rle.Count; i++)
            {
                int symbol = clsymbols[rle[i]];
                w.AddHuffmanBits(symbol, clcl[rle[i]]);
                if (rle[i] == 16) w.AddBits(rle_bits[i], 2);
                else if (rle[i] == 17) w.AddBits(rle_bits[i], 3);
                else if (rle[i] == 18) w.AddBits(rle_bits[i], 7);
            }
        }
        result_size += 14;
        result_size += (hclen + 4) * 3;
        for (int i = 0; i < 19; i++) result_size += clcl[i] * (int)clcounts[i];
        result_size += (int)clcounts[16] * 2;
        result_size += (int)clcounts[17] * 3;
        result_size += (int)clcounts[18] * 7;
        return result_size;
    }

    private static int CalculateTreeSize(int[] ll_lengths, int[] d_lengths)
    {
        int result = 0;
        for (int i = 0; i < 8; i++)
        {
            int size = EncodeTree(ll_lengths, d_lengths, i & 1, i & 2, i & 4, null);
            if (result == 0 || size < result) result = size;
        }
        return result;
    }

    private static void AddDynamicTree(int[] ll_lengths, int[] d_lengths, BitWriter w)
    {
        int best = 0;
        int bestsize = 0;
        for (int i = 0; i < 8; i++)
        {
            int size = EncodeTree(ll_lengths, d_lengths, i & 1, i & 2, i & 4, null);
            if (bestsize == 0 || size < bestsize) { bestsize = size; best = i; }
        }
        EncodeTree(ll_lengths, d_lengths, best & 1, best & 2, best & 4, w);
    }

    private static void AddLZ77Data(LZ77Store lz77, int lstart, int lend, int expected_data_size,
        int[] ll_symbols, int[] ll_lengths, int[] d_symbols, int[] d_lengths, BitWriter w)
    {
        int testlength = 0;
        for (int i = lstart; i < lend; i++)
        {
            int dist = lz77.Dists[i];
            int litlen = lz77.LitLens[i];
            if (dist == 0)
            {
                w.AddHuffmanBits(ll_symbols[litlen], ll_lengths[litlen]);
                testlength++;
            }
            else
            {
                int lls = GetLengthSymbol(litlen);
                int ds = GetDistSymbol(dist);
                w.AddHuffmanBits(ll_symbols[lls], ll_lengths[lls]);
                w.AddBits(GetLengthExtraBitsValue(litlen), GetLengthExtraBits(litlen));
                w.AddHuffmanBits(d_symbols[ds], d_lengths[ds]);
                w.AddBits(GetDistExtraBitsValue(dist), GetDistExtraBits(dist));
                testlength += litlen;
            }
        }
    }

    private static int CalculateBlockSymbolSizeSmall(int[] ll_lengths, int[] d_lengths, LZ77Store lz77, int lstart, int lend)
    {
        int result = 0;
        for (int i = lstart; i < lend; i++)
        {
            if (lz77.Dists[i] == 0) result += ll_lengths[lz77.LitLens[i]];
            else
            {
                int ll_symbol = GetLengthSymbol(lz77.LitLens[i]);
                int d_symbol = GetDistSymbol(lz77.Dists[i]);
                result += ll_lengths[ll_symbol];
                result += d_lengths[d_symbol];
                result += GetLengthSymbolExtraBits(ll_symbol);
                result += GetDistSymbolExtraBits(d_symbol);
            }
        }
        result += ll_lengths[256];
        return result;
    }

    private static int CalculateBlockSymbolSizeGivenCounts(long[] ll_counts, long[] d_counts,
        int[] ll_lengths, int[] d_lengths, LZ77Store lz77, int lstart, int lend)
    {
        int result = 0;
        if (lstart + ZOPFLI_NUM_LL * 3 > lend)
        {
            return CalculateBlockSymbolSizeSmall(ll_lengths, d_lengths, lz77, lstart, lend);
        }
        for (int i = 0; i < 256; i++) result += ll_lengths[i] * (int)ll_counts[i];
        for (int i = 257; i < 286; i++)
        {
            result += ll_lengths[i] * (int)ll_counts[i];
            result += GetLengthSymbolExtraBits(i) * (int)ll_counts[i];
        }
        for (int i = 0; i < 30; i++)
        {
            result += d_lengths[i] * (int)d_counts[i];
            result += GetDistSymbolExtraBits(i) * (int)d_counts[i];
        }
        result += ll_lengths[256];
        return result;
    }

    private static int CalculateBlockSymbolSize(int[] ll_lengths, int[] d_lengths, LZ77Store lz77, int lstart, int lend)
    {
        if (lstart + ZOPFLI_NUM_LL * 3 > lend)
            return CalculateBlockSymbolSizeSmall(ll_lengths, d_lengths, lz77, lstart, lend);
        long[] ll_counts = new long[ZOPFLI_NUM_LL];
        long[] d_counts = new long[ZOPFLI_NUM_D];
        lz77.GetHistogram(lstart, lend, ll_counts, d_counts);
        return CalculateBlockSymbolSizeGivenCounts(ll_counts, d_counts, ll_lengths, d_lengths, lz77, lstart, lend);
    }

    private static int TryOptimizeHuffmanForRle(LZ77Store lz77, int lstart, int lend,
        long[] ll_counts, long[] d_counts, int[] ll_lengths, int[] d_lengths)
    {
        int treesize = CalculateTreeSize(ll_lengths, d_lengths);
        int datasize = CalculateBlockSymbolSizeGivenCounts(ll_counts, d_counts, ll_lengths, d_lengths, lz77, lstart, lend);
        long[] ll_counts2 = new long[ZOPFLI_NUM_LL];
        long[] d_counts2 = new long[ZOPFLI_NUM_D];
        Array.Copy(ll_counts, ll_counts2, ZOPFLI_NUM_LL);
        Array.Copy(d_counts, d_counts2, ZOPFLI_NUM_D);
        int[] ll_lengths2 = new int[ZOPFLI_NUM_LL];
        int[] d_lengths2 = new int[ZOPFLI_NUM_D];
        OptimizeHuffmanForRle(ZOPFLI_NUM_LL, ll_counts2);
        OptimizeHuffmanForRle(ZOPFLI_NUM_D, d_counts2);
        CalculateBitLengths(ll_counts2, ZOPFLI_NUM_LL, 15, ll_lengths2);
        CalculateBitLengths(d_counts2, ZOPFLI_NUM_D, 15, d_lengths2);
        PatchDistanceCodesForBuggyDecoders(d_lengths2);
        int treesize2 = CalculateTreeSize(ll_lengths2, d_lengths2);
        int datasize2 = CalculateBlockSymbolSizeGivenCounts(ll_counts, d_counts, ll_lengths2, d_lengths2, lz77, lstart, lend);
        if (treesize2 + datasize2 < treesize + datasize)
        {
            Array.Copy(ll_lengths2, ll_lengths, ZOPFLI_NUM_LL);
            Array.Copy(d_lengths2, d_lengths, ZOPFLI_NUM_D);
            return treesize2 + datasize2;
        }
        return treesize + datasize;
    }

    private static double GetDynamicLengths(LZ77Store lz77, int lstart, int lend, int[] ll_lengths, int[] d_lengths)
    {
        long[] ll_counts = new long[ZOPFLI_NUM_LL];
        long[] d_counts = new long[ZOPFLI_NUM_D];
        lz77.GetHistogram(lstart, lend, ll_counts, d_counts);
        ll_counts[256] = 1;
        CalculateBitLengths(ll_counts, ZOPFLI_NUM_LL, 15, ll_lengths);
        CalculateBitLengths(d_counts, ZOPFLI_NUM_D, 15, d_lengths);
        PatchDistanceCodesForBuggyDecoders(d_lengths);
        return TryOptimizeHuffmanForRle(lz77, lstart, lend, ll_counts, d_counts, ll_lengths, d_lengths);
    }

    private static double CalculateBlockSize(LZ77Store lz77, int lstart, int lend, int btype)
    {
        int[] ll_lengths = new int[ZOPFLI_NUM_LL];
        int[] d_lengths = new int[ZOPFLI_NUM_D];
        double result = 3;
        if (btype == 0)
        {
            int length = lz77.GetByteRange(lstart, lend);
            int rem = length % 65535;
            int blocks = length / 65535 + (rem != 0 ? 1 : 0);
            return blocks * 5 * 8 + length * 8;
        }
        else if (btype == 1)
        {
            GetFixedTree(ll_lengths, d_lengths);
            result += CalculateBlockSymbolSize(ll_lengths, d_lengths, lz77, lstart, lend);
        }
        else result += GetDynamicLengths(lz77, lstart, lend, ll_lengths, d_lengths);
        return result;
    }

    private static double CalculateBlockSizeAutoType(LZ77Store lz77, int lstart, int lend)
    {
        double uncompressedcost = CalculateBlockSize(lz77, lstart, lend, 0);
        double fixedcost = (lz77.Size > 1000) ? uncompressedcost : CalculateBlockSize(lz77, lstart, lend, 1);
        double dyncost = CalculateBlockSize(lz77, lstart, lend, 2);
        return (uncompressedcost < fixedcost && uncompressedcost < dyncost) ? uncompressedcost
            : (fixedcost < dyncost ? fixedcost : dyncost);
    }

    private static void AddNonCompressedBlock(byte[] input, int final, int instart, int inend, BitWriter w)
    {
        int pos = instart;
        for (;;)
        {
            int blocksize = 65535;
            if (pos + blocksize > inend) blocksize = inend - pos;
            bool currentfinal = pos + blocksize >= inend;
            int nlen = ~blocksize & 0xffff;
            w.AddBit(final != 0 && currentfinal ? 1 : 0);
            w.AddBit(0); w.AddBit(0);
            w.Bp = 0;
            w.Out.Add((byte)(blocksize % 256)); w.Out.Add((byte)((blocksize / 256) % 256));
            w.Out.Add((byte)(nlen % 256)); w.Out.Add((byte)((nlen / 256) % 256));
            for (int i = 0; i < blocksize; i++) w.Out.Add(input[pos + i]);
            if (currentfinal) break;
            pos += blocksize;
        }
    }

    private static void AddLZ77Block(int btype, int final, LZ77Store lz77, int lstart, int lend,
        int expected_data_size, BitWriter w)
    {
        int[] ll_lengths = new int[ZOPFLI_NUM_LL];
        int[] d_lengths = new int[ZOPFLI_NUM_D];
        int[] ll_symbols = new int[ZOPFLI_NUM_LL];
        int[] d_symbols = new int[ZOPFLI_NUM_D];
        if (btype == 0)
        {
            int length = lz77.GetByteRange(lstart, lend);
            int pos = lstart == lend ? 0 : lz77.Pos[lstart];
            AddNonCompressedBlock(lz77.Data, final, pos, pos + length, w);
            return;
        }
        w.AddBit(final);
        w.AddBit(btype & 1);
        w.AddBit((btype & 2) >> 1);
        if (btype == 1) GetFixedTree(ll_lengths, d_lengths);
        else
        {
            GetDynamicLengths(lz77, lstart, lend, ll_lengths, d_lengths);
            AddDynamicTree(ll_lengths, d_lengths, w);
        }
        LengthsToSymbols(ll_lengths, ZOPFLI_NUM_LL, 15, ll_symbols);
        LengthsToSymbols(d_lengths, ZOPFLI_NUM_D, 15, d_symbols);
        AddLZ77Data(lz77, lstart, lend, expected_data_size, ll_symbols, ll_lengths, d_symbols, d_lengths, w);
        w.AddHuffmanBits(ll_symbols[256], ll_lengths[256]);
    }

    private static double GetCostFixed(int litlen, int dist)
    {
        if (dist == 0)
        {
            if (litlen <= 143) return 8;
            return 9;
        }
        int dbits = GetDistExtraBits(dist);
        int lbits = GetLengthExtraBits(litlen);
        int lsym = GetLengthSymbol(litlen);
        int cost = 0;
        if (lsym <= 279) cost += 7; else cost += 8;
        cost += 5;
        return cost + dbits + lbits;
    }

    private static readonly int[] LengthBaseFixed = new[] { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };

    // 对应 squeeze.c GetBestLengths 的固定树版本（costmodel = GetCostFixed）。
    private static double GetBestLengthsFixed(BlockState s, byte[] input, int instart, int inend,
        ushort[] lengthArray, Hash h, float[] costs)
    {
        int blocksize = inend - instart;
        int i, k, kend;
        ushort leng, dist;
        ushort[] sublen = new ushort[259];
        int windowstart = instart > ZOPFLI_WINDOW_SIZE ? instart - ZOPFLI_WINDOW_SIZE : 0;
        double mincost;
        {
            int bestLength = 0, bestDist = 0;
            double mm = ZOPFLI_LARGE_FLOAT;
            for (int ll = 3; ll < 259; ll++) { double c = GetCostFixed(ll, 1); if (c < mm) { bestLength = ll; mm = c; } }
            mm = ZOPFLI_LARGE_FLOAT;
            for (int d = 0; d < LengthBaseFixed.Length; d++) { double c = GetCostFixed(3, LengthBaseFixed[d]); if (c < mm) { bestDist = LengthBaseFixed[d]; mm = c; } }
            mincost = GetCostFixed(bestLength, bestDist);
        }
        double mincostaddcostj;
        if (instart == inend) return 0;
        h.Reset();
        h.Warmup(input, windowstart, inend);
        for (i = windowstart; i < instart; i++) h.Update(input, i, inend);
        for (i = 1; i <= blocksize; i++) costs[i] = (float)ZOPFLI_LARGE_FLOAT;
        costs[0] = 0;
        lengthArray[0] = 0;
        for (i = instart; i < inend; i++)
        {
            int j = i - instart;
            h.Update(input, i, inend);
            if (h.Same[i & ZOPFLI_WINDOW_MASK] > ZOPFLI_MAX_MATCH * 2
                && i > instart + ZOPFLI_MAX_MATCH + 1
                && i + ZOPFLI_MAX_MATCH * 2 + 1 < inend
                && h.Same[(i - ZOPFLI_MAX_MATCH) & ZOPFLI_WINDOW_MASK] > ZOPFLI_MAX_MATCH)
            {
                double symbolcost = GetCostFixed(ZOPFLI_MAX_MATCH, 1);
                for (k = 0; k < ZOPFLI_MAX_MATCH; k++)
                {
                    costs[j + ZOPFLI_MAX_MATCH] = (float)(costs[j] + symbolcost);
                    lengthArray[j + ZOPFLI_MAX_MATCH] = ZOPFLI_MAX_MATCH;
                    i++; j++;
                    h.Update(input, i, inend);
                }
            }
            FindLongestMatch(s, h, input, i, inend, ZOPFLI_MAX_MATCH, sublen, out dist, out leng);
            if (i + 1 <= inend)
            {
                double newCost = GetCostFixed(input[i], 0) + costs[j];
                if (newCost < costs[j + 1]) { costs[j + 1] = (float)newCost; lengthArray[j + 1] = 1; }
            }
            kend = Math.Min(leng, inend - i);
            mincostaddcostj = mincost + costs[j];
            for (k = 3; k <= kend; k++)
            {
                double newCost;
                if (costs[j + k] <= mincostaddcostj) continue;
                newCost = GetCostFixed(k, sublen[k]) + costs[j];
                if (newCost < costs[j + k]) { costs[j + k] = (float)newCost; lengthArray[j + k] = (ushort)k; }
            }
        }
        return costs[blocksize];
    }

    private static void LZ77OptimalFixed(BlockState s, byte[] input, int instart, int inend, LZ77Store store)
    {
        int blocksize = inend - instart;
        ushort[] lengthArray = new ushort[blocksize + 1];
        Hash h = new Hash();
        float[] costs = new float[blocksize + 1];
        s.Blockstart = instart;
        s.Blockend = inend;
        GetBestLengthsFixed(s, input, instart, inend, lengthArray, h, costs);
        List<ushort> path = TraceBackwards(inend - instart, lengthArray);
        FollowPath(s, input, instart, inend, path, store, h);
    }

    // -------- 块拆分（对应 blocksplitter.c）--------
    private static int FindMinimum(Func<int, double> f, int from, int to, out double best)
    {
        double bestv = ZOPFLI_LARGE_FLOAT;
        best = ZOPFLI_LARGE_FLOAT;
        int besti = from;
        for (int i = from; i < to; i++)
        {
            double v = f(i);
            if (v < bestv) { bestv = v; best = v; besti = i; }
        }
        return besti;
    }

    private static void AddSorted(int value, List<int> list)
    {
        list.Add(value);
        for (int i = 0; i + 1 < list.Count; i++)
        {
            if (list[i] > value)
            {
                for (int j = list.Count - 1; j > i; j--) list[j] = list[j - 1];
                list[i] = value;
                break;
            }
        }
    }

    private static bool FindLargestSplittableBlock(int lz77size, bool[] done, List<int> splitpoints,
        out int lstart, out int lend)
    {
        int longest = 0;
        bool found = false;
        lstart = 0; lend = 0;
        for (int i = 0; i <= splitpoints.Count; i++)
        {
            int start = i == 0 ? 0 : splitpoints[i - 1];
            int end = i == splitpoints.Count ? lz77size - 1 : splitpoints[i];
            if (!done[start] && end - start > longest)
            {
                lstart = start; lend = end; found = true; longest = end - start;
            }
        }
        return found;
    }

    private static void BlockSplitLZ77(LZ77Store lz77, int maxblocks, out List<int> splitpoints)
    {
        int lstart, lend;
        splitpoints = new List<int>();
        int numblocks = 1;
        if (lz77.Size < 10) return;
        bool[] done = new bool[lz77.Size];
        lstart = 0; lend = lz77.Size;
        for (;;)
        {
            double splitcost, origcost;
            if (maxblocks > 0 && numblocks >= maxblocks) break;
            int llpos = FindMinimum((i) => CalculateBlockSizeAutoType(lz77, lstart, i) + CalculateBlockSizeAutoType(lz77, i, lend),
                lstart + 1, lend, out splitcost);
            origcost = CalculateBlockSizeAutoType(lz77, lstart, lend);
            if (splitcost > origcost || llpos == lstart + 1 || llpos == lend) done[lstart] = true;
            else { AddSorted(llpos, splitpoints); numblocks++; }
            if (!FindLargestSplittableBlock(lz77.Size, done, splitpoints, out lstart, out lend)) break;
            if (lend - lstart < 10) break;
        }
    }

    private static void BlockSplit(byte[] input, int instart, int inend, int maxblocks, out List<int> splitpoints)
    {
        LZ77Store store = new LZ77Store(input);
        List<int> lz77splitpoints;
        {
            Hash h = new Hash();
            BlockState state = new BlockState(instart, inend, false);
            LZ77Greedy(state, input, instart, inend, store, h);
            BlockSplitLZ77(store, 0, out lz77splitpoints);
        }
        splitpoints = new List<int>();
        if (lz77splitpoints == null || lz77splitpoints.Count == 0) return;
        // 再按最大块数限制？原 ZopfliBlockSplit 不限制，OK。
        int pos = instart;
        int idx = 0;
        for (int i = 0; i < store.Size; i++)
        {
            int length = store.Dists[i] == 0 ? 1 : store.LitLens[i];
            if (idx < lz77splitpoints.Count && lz77splitpoints[idx] == i)
            {
                splitpoints.Add(pos);
                idx++;
                if (idx == lz77splitpoints.Count) break;
            }
            pos += length;
        }
    }

    // ZopfliBlockSplit 先贪心得到初始 LZ77，再在符号流上切分。
    private static void BlockSplitLZ77_Store(byte[] input, int instart, int inend, ref LZ77Store store, out List<int> lz77splitpoints)
    {
        // 注意：BlockSplitLZ77 的 maxblocks 传 0（无限）对应 ZopfliBlockSplit 的调用。
        Hash h = new Hash();
        BlockState state = new BlockState(instart, inend, false);
        LZ77Greedy(state, input, instart, inend, store, h);
        BlockSplitLZ77(store, 0, out lz77splitpoints);
    }


    private static void AddLZ77BlockAutoType(int final, LZ77Store lz77, int lstart, int lend,
        int expected_data_size, BitWriter w)
    {
        double uncompressedcost = CalculateBlockSize(lz77, lstart, lend, 0);
        double fixedcost = CalculateBlockSize(lz77, lstart, lend, 1);
        double dyncost = CalculateBlockSize(lz77, lstart, lend, 2);
        bool expensivefixed = (lz77.Size < 1000) || fixedcost <= dyncost * 1.1;
        LZ77Store fixedstore = new LZ77Store(lz77.Data);
        if (lstart == lend)
        {
            w.AddBits(final, 1);
            w.AddBits(1, 2);
            w.AddBits(0, 7);
            return;
        }
        if (expensivefixed)
        {
            int instart = lz77.Pos[lstart];
            int inend = instart + lz77.GetByteRange(lstart, lend);
            BlockState s = new BlockState(instart, inend, true);
            LZ77OptimalFixed(s, lz77.Data, instart, inend, fixedstore);
            fixedcost = CalculateBlockSize(fixedstore, 0, fixedstore.Size, 1);
        }
        if (uncompressedcost < fixedcost && uncompressedcost < dyncost)
            AddLZ77Block(0, final, lz77, lstart, lend, expected_data_size, w);
        else if (fixedcost < dyncost)
        {
            if (expensivefixed) AddLZ77Block(1, final, fixedstore, 0, fixedstore.Size, expected_data_size, w);
            else AddLZ77Block(1, final, lz77, lstart, lend, expected_data_size, w);
        }
        else AddLZ77Block(2, final, lz77, lstart, lend, expected_data_size, w);
    }

    private static void DeflatePart(byte[] input, int instart, int inend, int final, BitWriter w)
    {
        List<int> splitpoints_uncompressed = null;
        List<int> splitpoints = null;
        double totalcost = 0;
        LZ77Store lz77 = new LZ77Store(input);
        int npoints = 0;
        BlockSplit(input, instart, inend, DefaultBlocksplittingMax, out splitpoints_uncompressed);
        if (splitpoints_uncompressed != null) { splitpoints = new List<int>(); npoints = splitpoints_uncompressed.Count; }
        else { splitpoints = new List<int>(); npoints = 0; }
        for (int i = 0; i <= npoints; i++)
        {
            int start = i == 0 ? instart : splitpoints_uncompressed[i - 1];
            int end = i == npoints ? inend : splitpoints_uncompressed[i];
            BlockState s = new BlockState(start, end, true);
            LZ77Store store = new LZ77Store(input);
            LZ77Optimal(s, input, start, end, DefaultIterations, store);
            totalcost += CalculateBlockSizeAutoType(store, 0, store.Size);
            lz77.Append(store);
            if (i < npoints) splitpoints.Add(lz77.Size);
        }
        if (npoints > 1)
        {
            List<int> splitpoints2;
            double totalcost2 = 0;
            BlockSplitLZ77(lz77, DefaultBlocksplittingMax, out splitpoints2);
            int npoints2 = splitpoints2.Count;
            for (int i = 0; i <= npoints2; i++)
            {
                int start = i == 0 ? 0 : splitpoints2[i - 1];
                int end = i == npoints2 ? lz77.Size : splitpoints2[i];
                totalcost2 += CalculateBlockSizeAutoType(lz77, start, end);
            }
            if (totalcost2 < totalcost) { splitpoints = splitpoints2; npoints = npoints2; }
        }
        for (int i = 0; i <= npoints; i++)
        {
            int start = i == 0 ? 0 : splitpoints[i - 1];
            int end = i == npoints ? lz77.Size : splitpoints[i];
            AddLZ77BlockAutoType(i == npoints && final != 0 ? 1 : 0, lz77, start, end, 0, w);
        }
    }

    // -------- 对外入口 --------
    public static byte[] Compress(byte[] data)
    {
        BitWriter w = new BitWriter();
        int insize = data.Length;
        int i = 0;
        if (insize == 0)
        {
            DeflatePart(data, 0, 0, 1, w);
        }
        else
        {
            do
            {
                int masterfinal = (i + ZOPFLI_MASTER_BLOCK_SIZE >= insize) ? 1 : 0;
                int size = masterfinal == 1 ? insize - i : ZOPFLI_MASTER_BLOCK_SIZE;
                DeflatePart(data, i, i + size, masterfinal, w);
                i += size;
            } while (i < insize);
        }
        return w.Out.ToArray();
    }
}
