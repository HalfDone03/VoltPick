// 自写 level-9 deflate 压缩器：逐函数移植 zlib 1.3.1 的 deflate.c（deflate_slow）
// 与 trees.c，纯 C# 实现、零外部依赖，输出与 Python zlib.compressobj(9, DEFLATED, 15)
// 的原始 deflate 流逐字节一致。仅支持 level 9（默认策略）的压缩。
// 对外只暴露 Compress(byte[])：输入原始数据，返回未加 zlib 头/尾的 deflate 流。
// 现行图标工具已改用 Zopfli9.cs（压缩率更高），本文件保留作 level-9 对照/兼容入口，不参与 build.ps1 / test.ps1。
// 编译：csc /target:library /codepage:65001 /warn:4 /warnaserror+ /r:System.dll 开发\tools\Deflate9.cs

using System;
using System.Collections.Generic;

internal static class Deflate9
{
    // -------- 常量（对应 zlib 的 deflate.h / trees.c / deflate.c）--------
    private const int MIN_MATCH = 3;
    private const int MAX_MATCH = 258;
    private const int MIN_LOOKAHEAD = MAX_MATCH + MIN_MATCH + 1;   // 262
    private const int WSIZE = 1 << 15;                              // 32768
    private const int WMASK = WSIZE - 1;                           // 32767
    private const int MAX_DIST = WSIZE - MIN_LOOKAHEAD;            // 32506
    private const int TOO_FAR = 4096;
    private const int WIN_INIT = MAX_MATCH;
    private const int MAX_STORED = 65535;
    private const int Buf_size = 16;

    private const int LENGTH_CODES = 29;
    private const int LITERALS = 256;
    private const int L_CODES = LITERALS + 1 + LENGTH_CODES;        // 286
    private const int D_CODES = 30;
    private const int BL_CODES = 19;
    private const int MAX_BL_BITS = 7;
    private const int HEAP_SIZE = 2 * L_CODES + 1;                  // 573
    private const int MAX_BITS = 15;
    private const int END_BLOCK = 256;
    private const int REP_3_6 = 16;
    private const int REPZ_3_10 = 17;
    private const int REPZ_11_138 = 18;
    private const int STORED_BLOCK = 0;
    private const int STATIC_TREES = 1;
    private const int DYN_TREES = 2;
    private const int NIL = 0;

    // level 9 配置（configuration_table[9]）：good=32, lazy=258, nice=258, chain=4096
    private const int GOOD_MATCH = 32;
    private const int MAX_LAZY_MATCH = 258;
    private const int NICE_MATCH = 258;
    private const int MAX_CHAIN_LENGTH = 4096;

    private static readonly int[] ExtraLbits =
        new[] { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };
    private static readonly int[] ExtraDbits =
        new[] { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };
    private static readonly int[] ExtraBlbits =
        new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 3, 7 };
    private static readonly int[] BlOrder =
        new[] { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };

    private static readonly int[] LengthCode = new int[MAX_MATCH - MIN_MATCH + 1];
    private static readonly int[] DistCode = new int[512];
    private static readonly int[] BaseLength = new int[LENGTH_CODES];
    private static readonly int[] BaseDist = new int[D_CODES];
    private static readonly int[] StaticLtreeLen = new int[L_CODES + 2];
    private static readonly int[] StaticLtreeCode = new int[L_CODES + 2];
    private static readonly int[] StaticDtreeLen = new int[D_CODES];
    private static readonly int[] StaticDtreeCode = new int[D_CODES];

    static Deflate9()
    {
        InitStaticTables();
    }

    // 对应 trees.c 的 tr_static_init()
    private static void InitStaticTables()
    {
        int length = 0;
        int code = 0;
        for (code = 0; code < LENGTH_CODES - 1; code++)
        {
            BaseLength[code] = length;
            for (int n = 0; n < (1 << ExtraLbits[code]); n++)
                LengthCode[length++] = code;
        }
        LengthCode[length - 1] = 28;   // length 255 用 code 28 表示

        int dist = 0;
        for (code = 0; code < 16; code++)
        {
            BaseDist[code] = dist;
            for (int n = 0; n < (1 << ExtraDbits[code]); n++)
                DistCode[dist++] = code;
        }
        dist >>= 7;
        for (; code < D_CODES; code++)
        {
            BaseDist[code] = dist << 7;
            for (int n = 0; n < (1 << (ExtraDbits[code] - 7)); n++)
                DistCode[256 + dist++] = code;
        }

        int[] blCount = new int[MAX_BITS + 1];
        int idx = 0;
        while (idx <= 143) { StaticLtreeLen[idx++] = 8; blCount[8]++; }
        while (idx <= 255) { StaticLtreeLen[idx++] = 9; blCount[9]++; }
        while (idx <= 279) { StaticLtreeLen[idx++] = 7; blCount[7]++; }
        while (idx <= 287) { StaticLtreeLen[idx++] = 8; blCount[8]++; }
        DeflateState.GenCodes(StaticLtreeLen, StaticLtreeCode, L_CODES + 1, blCount);

        for (int k = 0; k < D_CODES; k++)
        {
            StaticDtreeLen[k] = 5;
            StaticDtreeCode[k] = DeflateState.BiReverse(k, 5);
        }
    }

    // -------- 对外接口 --------
    public static byte[] Compress(byte[] data)
    {
        DeflateState s = new DeflateState(data);
        return s.Run();
    }

    // -------- ct_data 树描述 --------
    private sealed class TreeDesc
    {
        public int[] Freq;
        public int[] Dad;
        public int[] Len;
        public int[] Code;
        public int[] StreeLen;
        public int[] ExtraBits;
        public int ExtraBase;
        public int Elems;
        public int MaxLength;
        public int MaxCode;
    }

    // -------- 主状态 --------
    private sealed class DeflateState
    {
        private readonly byte[] _input;
        private int _nextIn;
        private int _availIn;
        private readonly List<byte> _out = new List<byte>(16384);

        // 窗口与哈希链
        private byte[] window;
        private int[] prev;
        private int[] head;
        private int windowSize;
        private int insH;
        private int hashSize;
        private int hashBits;
        private int hashMask;
        private int hashShift;
        private long blockStart;
        private int matchLength;
        private int prevMatch;
        private int matchAvailable;
        private int strstart;
        private int matchStart;
        private int lookahead;
        private int prevLength;
        private int maxChainLength;
        private int maxLazyMatch;
        private int strategy;
        private int goodMatch;
        private int niceMatch;
        private int insert;

        // Huffman 树
        private int[] dynLtreeFreq, dynLtreeDad, dynLtreeLen, dynLtreeCode;
        private int[] dynDtreeFreq, dynDtreeDad, dynDtreeLen, dynDtreeCode;
        private int[] blTreeFreq, blTreeDad, blTreeLen, blTreeCode;
        private TreeDesc lDesc, dDesc, blDesc;
        private int[] blCount;
        private int[] heap;
        private int heapLen;
        private int heapMax;
        private int[] depth;

        // 符号缓冲与长度统计
        private byte[] symBuf;
        private int litBufsize;
        private int symNext;
        private int symEnd;
        private long optLen;
        private long staticLen;

        // 位缓冲
        private int biBuf;
        private int biValid;
        private int highWater;

        public DeflateState(byte[] data)
        {
            _input = data;
            _nextIn = 0;
            _availIn = data.Length;

            w_size = WSIZE;
            w_mask = WMASK;
            windowSize = 2 * WSIZE;
            window = new byte[windowSize];
            prev = new int[WSIZE];
            head = new int[1 << 15];

            hashBits = 15;
            hashSize = 1 << hashBits;
            hashMask = hashSize - 1;
            hashShift = (hashBits + MIN_MATCH - 1) / MIN_MATCH;   // 5

            litBufsize = 1 << 14;                                 // 16384
            symEnd = (litBufsize - 1) * 3;                        // 49149
            symBuf = new byte[symEnd + 3];

            strategy = 0;
            goodMatch = GOOD_MATCH;
            maxLazyMatch = MAX_LAZY_MATCH;
            niceMatch = NICE_MATCH;
            maxChainLength = MAX_CHAIN_LENGTH;
        }

        private int w_size;
        private int w_mask;

        public byte[] Run()
        {
            lmInit();
            treeInit();
            DeflateSlow(0);   // flush == Z_FINISH
            return _out.ToArray();
        }

        // 对应 deflate.c 的 lm_init()
        private void lmInit()
        {
            windowSize = 2 * w_size;
            ClearHash();
            maxLazyMatch = MAX_LAZY_MATCH;
            goodMatch = GOOD_MATCH;
            niceMatch = NICE_MATCH;
            maxChainLength = MAX_CHAIN_LENGTH;
            strstart = 0;
            blockStart = 0;
            lookahead = 0;
            insert = 0;
            matchLength = prevLength = MIN_MATCH - 1;
            matchAvailable = 0;
            insH = 0;
        }

        // 对应 trees.c 的 _tr_init()
        private void treeInit()
        {
            dynLtreeFreq = new int[HEAP_SIZE]; dynLtreeDad = new int[HEAP_SIZE];
            dynLtreeLen = new int[HEAP_SIZE]; dynLtreeCode = new int[HEAP_SIZE];
            dynDtreeFreq = new int[2 * D_CODES + 1]; dynDtreeDad = new int[2 * D_CODES + 1];
            dynDtreeLen = new int[2 * D_CODES + 1]; dynDtreeCode = new int[2 * D_CODES + 1];
            blTreeFreq = new int[2 * BL_CODES + 1]; blTreeDad = new int[2 * BL_CODES + 1];
            blTreeLen = new int[2 * BL_CODES + 1]; blTreeCode = new int[2 * BL_CODES + 1];
            blCount = new int[MAX_BITS + 1];
            heap = new int[2 * L_CODES + 1];
            depth = new int[2 * L_CODES + 1];

            lDesc = new TreeDesc();
            lDesc.Freq = dynLtreeFreq; lDesc.Dad = dynLtreeDad; lDesc.Len = dynLtreeLen;
            lDesc.Code = dynLtreeCode; lDesc.StreeLen = StaticLtreeLen;
            lDesc.ExtraBits = ExtraLbits;
            lDesc.ExtraBase = LITERALS + 1; lDesc.Elems = L_CODES; lDesc.MaxLength = MAX_BITS;

            dDesc = new TreeDesc();
            dDesc.Freq = dynDtreeFreq; dDesc.Dad = dynDtreeDad; dDesc.Len = dynDtreeLen;
            dDesc.Code = dynDtreeCode; dDesc.StreeLen = StaticDtreeLen;
            dDesc.ExtraBits = ExtraDbits;
            dDesc.ExtraBase = 0; dDesc.Elems = D_CODES; dDesc.MaxLength = MAX_BITS;

            blDesc = new TreeDesc();
            blDesc.Freq = blTreeFreq; blDesc.Dad = blTreeDad; blDesc.Len = blTreeLen;
            blDesc.Code = blTreeCode; blDesc.StreeLen = null;
            blDesc.ExtraBits = ExtraBlbits; blDesc.ExtraBase = 0;
            blDesc.Elems = BL_CODES; blDesc.MaxLength = MAX_BL_BITS;

            biBuf = 0;
            biValid = 0;
            InitBlock();
        }

        private void ClearHash()
        {
            head[hashSize - 1] = NIL;
            Array.Clear(head, 0, hashSize - 1);
        }

        private void InitBlock()
        {
            for (int n = 0; n < L_CODES; n++) dynLtreeFreq[n] = 0;
            for (int n = 0; n < D_CODES; n++) dynDtreeFreq[n] = 0;
            for (int n = 0; n < BL_CODES; n++) blTreeFreq[n] = 0;
            dynLtreeFreq[END_BLOCK] = 1;
            optLen = staticLen = 0;
            symNext = 0;
        }

        // -------- 输出与位流（对应 put_byte / put_short / send_bits）--------
        private void PutByte(int value)
        {
            _out.Add((byte)(value & 0xff));
        }

        private void PutShort(int value)
        {
            _out.Add((byte)(value & 0xff));
            _out.Add((byte)((value >> 8) & 0xff));
        }

        internal static int BiReverse(int code, int len)
        {
            int res = 0;
            do
            {
                res |= code & 1;
                code >>= 1;
                res <<= 1;
            } while (--len > 0);
            return res >> 1;
        }

        private void SendBits(int value, int length)
        {
            if (biValid > Buf_size - length)
            {
                int val = value;
                biBuf |= ((val & 0xffff) << biValid) & 0xffff;
                PutShort(biBuf);
                biBuf = (val & 0xffff) >> (Buf_size - biValid);
                biValid += length - Buf_size;
            }
            else
            {
                biBuf |= ((value & 0xffff) << biValid) & 0xffff;
                biValid += length;
            }
        }

        private void SendCode(int treeCode, int treeLen)
        {
            SendBits(treeCode, treeLen);
        }

        private void BiFlush()
        {
            if (biValid == 16)
            {
                PutShort(biBuf);
                biBuf = 0;
                biValid = 0;
            }
            else if (biValid >= 8)
            {
                PutByte(biBuf);
                biBuf >>= 8;
                biValid -= 8;
            }
        }

        private void BiWindup()
        {
            if (biValid > 8)
            {
                PutShort(biBuf);
            }
            else if (biValid > 0)
            {
                PutByte(biBuf);
            }
            biBuf = 0;
            biValid = 0;
        }

        // -------- 树构造（对应 trees.c 的 build_tree / gen_bitlen / gen_codes）--------
        private bool Smaller(int[] treeFreq, int n, int m)
        {
            return treeFreq[n] < treeFreq[m] || (treeFreq[n] == treeFreq[m] && depth[n] <= depth[m]);
        }

        private void PqDownHeap(int[] treeFreq, int k)
        {
            int v = heap[k];
            int j = k << 1;
            while (j <= heapLen)
            {
                if (j < heapLen && Smaller(treeFreq, heap[j + 1], heap[j]))
                    j++;
                if (Smaller(treeFreq, v, heap[j]))
                    break;
                heap[k] = heap[j];
                k = j;
                j <<= 1;
            }
            heap[k] = v;
        }

        private void BuildTree(TreeDesc desc)
        {
            int[] treeFreq = desc.Freq;
            int[] treeDad = desc.Dad;
            int[] treeLen = desc.Len;
            int[] treeCode = desc.Code;
            int[] streeLen = desc.StreeLen;
            int elems = desc.Elems;
            int maxCode = -1;

            heapLen = 0;
            heapMax = HEAP_SIZE;

            for (int n = 0; n < elems; n++)
            {
                if (treeFreq[n] != 0)
                {
                    heap[++heapLen] = maxCode = n;
                    depth[n] = 0;
                }
                else
                {
                    treeLen[n] = 0;
                }
            }

            while (heapLen < 2)
            {
                int nd = heap[++heapLen] = (maxCode < 2 ? ++maxCode : 0);
                treeFreq[nd] = 1;
                depth[nd] = 0;
                optLen--;
                if (streeLen != null) staticLen -= streeLen[nd];
            }
            desc.MaxCode = maxCode;

            for (int n = heapLen / 2; n >= 1; n--)
                PqDownHeap(treeFreq, n);

            int node = elems;
            do
            {
                int top = heap[1];
                heap[1] = heap[heapLen--];
                PqDownHeap(treeFreq, 1);
                int m = heap[1];
                heap[--heapMax] = top;
                heap[--heapMax] = m;
                treeFreq[node] = treeFreq[top] + treeFreq[m];
                depth[node] = (depth[top] >= depth[m] ? depth[top] : depth[m]) + 1;
                treeDad[top] = treeDad[m] = (ushort)node;
                heap[1] = node++;
                PqDownHeap(treeFreq, 1);
            } while (heapLen >= 2);

            heap[--heapMax] = heap[1];
            GenBitlen(desc, maxCode);
            GenCodes(treeLen, treeCode, maxCode, blCount);
        }

        private void GenBitlen(TreeDesc desc, int maxCode)
        {
            int[] treeFreq = desc.Freq;
            int[] treeDad = desc.Dad;
            int[] treeLen = desc.Len;
            int[] streeLen = desc.StreeLen;
            int[] extra = desc.ExtraBits;
            int extraBase = desc.ExtraBase;
            int maxLength = desc.MaxLength;

            for (int bits = 0; bits <= MAX_BITS; bits++) blCount[bits] = 0;
            treeLen[heap[heapMax]] = 0;

            int overflow = 0;
            int h;
            for (h = heapMax + 1; h < HEAP_SIZE; h++)
            {
                int n = heap[h];
                int bits = treeLen[treeDad[n]] + 1;
                if (bits > maxLength) { bits = maxLength; overflow++; }
                treeLen[n] = bits;
                if (n > maxCode) continue;
                blCount[bits]++;
                int xbits = 0;
                if (n >= extraBase) xbits = extra[n - extraBase];
                int f = treeFreq[n];
                optLen += (long)f * (bits + xbits);
                if (streeLen != null) staticLen += (long)f * (streeLen[n] + xbits);
            }
            if (overflow == 0) return;

            do
            {
                int bits = maxLength - 1;
                while (blCount[bits] == 0) bits--;
                blCount[bits]--;
                blCount[bits + 1] += 2;
                blCount[maxLength]--;
                overflow -= 2;
            } while (overflow > 0);

            for (int bits = maxLength; bits != 0; bits--)
            {
                int n = blCount[bits];
                while (n != 0)
                {
                    int m = heap[--h];
                    if (m > maxCode) continue;
                    if (treeLen[m] != bits)
                    {
                        optLen += ((long)bits - treeLen[m]) * treeFreq[m];
                        treeLen[m] = bits;
                    }
                    n--;
                }
            }
        }

        internal static void GenCodes(int[] treeLen, int[] treeCode, int maxCode, int[] blCount)
        {
            int[] nextCode = new int[MAX_BITS + 1];
            int code = 0;
            for (int bits = 1; bits <= MAX_BITS; bits++)
            {
                code = (code + blCount[bits - 1]) << 1;
                nextCode[bits] = code;
            }
            for (int n = 0; n <= maxCode; n++)
            {
                int len = treeLen[n];
                if (len == 0) continue;
                treeCode[n] = BiReverse(nextCode[len]++, len);
            }
        }

        // -------- 符号统计（对应 _tr_tally_lit / _tr_tally_dist）--------
        private int TallyLit(int lc)
        {
            symBuf[symNext++] = 0;
            symBuf[symNext++] = 0;
            symBuf[symNext++] = (byte)lc;
            dynLtreeFreq[lc]++;
            return symNext == symEnd ? 1 : 0;
        }

        private int TallyDist(int distance, int length0)
        {
            int len = (ushort)length0;
            int dist = (ushort)distance;
            symBuf[symNext++] = (byte)dist;
            symBuf[symNext++] = (byte)(dist >> 8);
            symBuf[symNext++] = (byte)len;
            dist--;
            dynLtreeFreq[LengthCode[len] + LITERALS + 1]++;
            dynDtreeFreq[DCode(dist)]++;
            return symNext == symEnd ? 1 : 0;
        }

        private static int DCode(int dist)
        {
            return dist < 256 ? DistCode[dist] : DistCode[256 + (dist >> 7)];
        }

        // -------- 树扫描与发送（scan_tree / send_tree / build_bl_tree / send_all_trees）--------
        private void ScanTree(int[] treeLen, int[] treeFreq, int maxCode)
        {
            int prevlen = -1;
            int nextlen = treeLen[0];
            int count = 0;
            int maxCount = 7;
            int minCount = 4;
            if (nextlen == 0) { maxCount = 138; minCount = 3; }
            treeLen[maxCode + 1] = 0xffff;

            for (int n = 0; n <= maxCode; n++)
            {
                int curlen = nextlen;
                nextlen = treeLen[n + 1];
                if (++count < maxCount && curlen == nextlen)
                    continue;
                else if (count < minCount)
                {
                    blTreeFreq[curlen] += count;
                }
                else if (curlen != 0)
                {
                    if (curlen != prevlen) blTreeFreq[curlen]++;
                    blTreeFreq[REP_3_6]++;
                }
                else if (count <= 10)
                {
                    blTreeFreq[REPZ_3_10]++;
                }
                else
                {
                    blTreeFreq[REPZ_11_138]++;
                }
                count = 0;
                prevlen = curlen;
                if (nextlen == 0) { maxCount = 138; minCount = 3; }
                else if (curlen == nextlen) { maxCount = 6; minCount = 3; }
                else { maxCount = 7; minCount = 4; }
            }
        }

        private void SendTree(int[] treeLen, int maxCode)
        {
            int[] treeCode = blTreeCode;
            int[] treeLen2 = blTreeLen;
            int prevlen = -1;
            int nextlen = treeLen[0];
            int count = 0;
            int maxCount = 7;
            int minCount = 4;
            if (nextlen == 0) { maxCount = 138; minCount = 3; }

            for (int n = 0; n <= maxCode; n++)
            {
                int curlen = nextlen;
                nextlen = treeLen[n + 1];
                if (++count < maxCount && curlen == nextlen)
                    continue;
                else if (count < minCount)
                {
                    do { SendCode(treeCode[curlen], treeLen2[curlen]); } while (--count != 0);
                }
                else if (curlen != 0)
                {
                    if (curlen != prevlen)
                    {
                        SendCode(treeCode[curlen], treeLen2[curlen]);
                        count--;
                    }
                    SendCode(treeCode[REP_3_6], treeLen2[REP_3_6]);
                    SendBits(count - 3, 2);
                }
                else if (count <= 10)
                {
                    SendCode(treeCode[REPZ_3_10], treeLen2[REPZ_3_10]);
                    SendBits(count - 3, 3);
                }
                else
                {
                    SendCode(treeCode[REPZ_11_138], treeLen2[REPZ_11_138]);
                    SendBits(count - 11, 7);
                }
                count = 0;
                prevlen = curlen;
                if (nextlen == 0) { maxCount = 138; minCount = 3; }
                else if (curlen == nextlen) { maxCount = 6; minCount = 3; }
                else { maxCount = 7; minCount = 4; }
            }
        }

        private int BuildBlTree()
        {
            ScanTree(dynLtreeLen, dynLtreeFreq, lDesc.MaxCode);
            ScanTree(dynDtreeLen, dynDtreeFreq, dDesc.MaxCode);
            BuildTree(blDesc);

            int maxBlindex;
            for (maxBlindex = BL_CODES - 1; maxBlindex >= 3; maxBlindex--)
            {
                if (blTreeLen[BlOrder[maxBlindex]] != 0) break;
            }
            optLen += 3 * ((long)maxBlindex + 1) + 5 + 5 + 4;
            return maxBlindex;
        }

        private void SendAllTrees(int lcodes, int dcodes, int blcodes)
        {
            SendBits(lcodes - 257, 5);
            SendBits(dcodes - 1, 5);
            SendBits(blcodes - 4, 4);
            for (int rank = 0; rank < blcodes; rank++)
            {
                SendBits(blTreeLen[BlOrder[rank]], 3);
            }
            SendTree(dynLtreeLen, lcodes - 1);
            SendTree(dynDtreeLen, dcodes - 1);
        }

        // -------- 块压缩（compress_block / _tr_stored_block / _tr_flush_block）--------
        private void CompressBlock(int[] ltreeCode, int[] ltreeLen, int[] dtreeCode, int[] dtreeLen)
        {
            int sx = 0;
            while (sx < symNext)
            {
                int dist = symBuf[sx++] & 0xff;
                dist += (symBuf[sx++] & 0xff) << 8;
                int lc = symBuf[sx++];
                if (dist == 0)
                {
                    SendCode(ltreeCode[lc], ltreeLen[lc]);
                }
                else
                {
                    int code = LengthCode[lc];
                    SendCode(ltreeCode[code + LITERALS + 1], ltreeLen[code + LITERALS + 1]);
                    int extra = ExtraLbits[code];
                    if (extra != 0)
                    {
                        lc -= BaseLength[code];
                        SendBits(lc, extra);
                    }
                    dist--;
                    code = DCode(dist);
                    SendCode(dtreeCode[code], dtreeLen[code]);
                    extra = ExtraDbits[code];
                    if (extra != 0)
                    {
                        dist -= BaseDist[code];
                        SendBits(dist, extra);
                    }
                }
            }
            SendCode(ltreeCode[END_BLOCK], ltreeLen[END_BLOCK]);
        }

        private void StoredBlock(int storedLen, int last)
        {
            SendBits((STORED_BLOCK << 1) + last, 3);
            BiWindup();
            PutShort((ushort)storedLen);
            PutShort((ushort)~storedLen);
            if (storedLen > 0)
            {
                int start = (int)blockStart;
                for (int i = 0; i < storedLen; i++)
                    _out.Add(window[start + i]);
            }
        }

        private void FlushBlock(int last)
        {
            long optLenb;
            long staticLenb;
            int maxBlindex = 0;
            int storedLen = (int)(strstart - blockStart);
            bool bufValid = blockStart >= 0;

            BuildTree(lDesc);
            BuildTree(dDesc);
            maxBlindex = BuildBlTree();

            optLenb = (optLen + 3 + 7) >> 3;
            staticLenb = (staticLen + 3 + 7) >> 3;
            if (staticLenb <= optLenb)
                optLenb = staticLenb;

            if (storedLen + 4 <= optLenb && bufValid)
            {
                StoredBlock(storedLen, last);
            }
            else if (staticLenb == optLenb)
            {
                SendBits((STATIC_TREES << 1) + last, 3);
                CompressBlock(StaticLtreeCode, StaticLtreeLen, StaticDtreeCode, StaticDtreeLen);
            }
            else
            {
                SendBits((DYN_TREES << 1) + last, 3);
                SendAllTrees(lDesc.MaxCode + 1, dDesc.MaxCode + 1, maxBlindex + 1);
                CompressBlock(dynLtreeCode, dynLtreeLen, dynDtreeCode, dynDtreeLen);
            }
            InitBlock();
            if (last != 0)
                BiWindup();
        }

        // -------- 填充窗口（deflate.c 的 fill_window）--------
        private void FillWindow()
        {
            do
            {
                int more = windowSize - lookahead - strstart;

                if (strstart >= w_size + MAX_DIST)
                {
                    int copy = w_size - more;
                    Array.Copy(window, w_size, window, 0, copy);
                    matchStart -= w_size;
                    strstart -= w_size;
                    blockStart -= w_size;
                    if (insert > strstart)
                        insert = strstart;
                    SlideHash();
                    more += w_size;
                }
                if (_availIn == 0) break;

                int n = ReadBuf(window, strstart + lookahead, more);
                lookahead += n;

                if (lookahead + insert >= MIN_MATCH)
                {
                    int str = strstart - insert;
                    insH = window[str];
                    insH = ((insH << hashShift) ^ window[str + 1]) & hashMask;
                    while (insert != 0)
                    {
                        insH = ((insH << hashShift) ^ window[str + MIN_MATCH - 1]) & hashMask;
                        prev[str & w_mask] = head[insH];
                        head[insH] = str;
                        str++;
                        insert--;
                        if (lookahead + insert < MIN_MATCH)
                            break;
                    }
                }
            } while (lookahead < MIN_LOOKAHEAD && _availIn != 0);

            if (highWater < windowSize)
            {
                int curr = strstart + lookahead;
                if (highWater < curr)
                {
                    int init = windowSize - curr;
                    if (init > WIN_INIT) init = WIN_INIT;
                    Array.Clear(window, curr, init);
                    highWater = curr + init;
                }
                else if (highWater < curr + WIN_INIT)
                {
                    int init = curr + WIN_INIT - highWater;
                    if (init > windowSize - highWater)
                        init = windowSize - highWater;
                    Array.Clear(window, highWater, init);
                    highWater += init;
                }
            }
        }

        private int ReadBuf(byte[] buf, int offset, int size)
        {
            int len = _availIn;
            int avail = size;
            if (len > avail) len = avail;
            if (len == 0) return 0;
            _availIn -= len;
            Array.Copy(_input, _nextIn, buf, offset, len);
            _nextIn += len;
            return len;
        }

        private void SlideHash()
        {
            int n = hashSize;
            int p = hashSize - 1;
            do
            {
                int m = head[p];
                head[p] = m >= w_size ? m - w_size : NIL;
                p--;
            } while (--n != 0);
            n = w_size;
            p = w_size - 1;
            do
            {
                int m = prev[p];
                prev[p] = m >= w_size ? m - w_size : NIL;
                p--;
            } while (--n != 0);
        }

        // -------- 最长匹配（deflate.c 的 longest_match，非 UNALIGNED_OK 分支）--------
        private int LongestMatch(int curMatch)
        {
            int chainLength = maxChainLength;
            int scan = strstart;
            int bestLen = prevLength;
            int nice = niceMatch;
            int limit = strstart > MAX_DIST ? strstart - MAX_DIST : NIL;

            int strend = strstart + MAX_MATCH;
            int scanEnd1 = window[scan + bestLen - 1];
            int scanEnd = window[scan + bestLen];

            if (prevLength >= goodMatch)
                chainLength >>= 2;
            if (nice > lookahead)
                nice = lookahead;

            do
            {
                int match = curMatch;
                if (window[match + bestLen] != scanEnd ||
                    window[match + bestLen - 1] != scanEnd1 ||
                    window[match] != window[scan] ||
                    window[match + 1] != window[scan + 1])
                    continue;

                scan += 2;
                match += 2;
                do
                {
                } while (window[++scan] == window[++match] &&
                         window[++scan] == window[++match] &&
                         window[++scan] == window[++match] &&
                         window[++scan] == window[++match] &&
                         window[++scan] == window[++match] &&
                         window[++scan] == window[++match] &&
                         window[++scan] == window[++match] &&
                         window[++scan] == window[++match] &&
                         scan < strend);

                int len = MAX_MATCH - (strend - scan);
                scan = strend - MAX_MATCH;

                if (len > bestLen)
                {
                    matchStart = curMatch;
                    bestLen = len;
                    if (len >= nice) break;
                    scanEnd1 = window[scan + bestLen - 1];
                    scanEnd = window[scan + bestLen];
                }
            } while ((curMatch = prev[curMatch & w_mask]) > limit && --chainLength != 0);

            if (bestLen <= lookahead) return bestLen;
            return lookahead;
        }

        private void InsertString(int str, out int matchHead)
        {
            insH = ((insH << hashShift) ^ window[str + MIN_MATCH - 1]) & hashMask;
            matchHead = prev[str & w_mask] = head[insH];
            head[insH] = str;
        }

        // -------- 主压缩循环（deflate.c 的 deflate_slow）--------
        private void DeflateSlow(int flush)
        {
            for (;;)
            {
                if (lookahead < MIN_LOOKAHEAD)
                {
                    FillWindow();
                    if (lookahead == 0) break;
                }

                int hashHead;
                hashHead = NIL;
                if (lookahead >= MIN_MATCH)
                {
                    InsertString(strstart, out hashHead);
                }

                prevLength = matchLength;
                prevMatch = matchStart;
                matchLength = MIN_MATCH - 1;

                if (hashHead != NIL && prevLength < maxLazyMatch && strstart - hashHead <= MAX_DIST)
                {
                    matchLength = LongestMatch(hashHead);
                    if (matchLength <= 5 && (strategy == 1 || (matchLength == MIN_MATCH &&
                        strstart - matchStart > TOO_FAR)))
                    {
                        matchLength = MIN_MATCH - 1;
                    }
                }

                if (prevLength >= MIN_MATCH && matchLength <= prevLength)
                {
                    int maxInsert = strstart + lookahead - MIN_MATCH;
                    int bflush = TallyDist(strstart - 1 - prevMatch, prevLength - MIN_MATCH);

                    lookahead -= prevLength - 1;
                    prevLength -= 2;
                    do
                    {
                        if (++strstart <= maxInsert)
                        {
                            InsertString(strstart, out hashHead);
                        }
                    } while (--prevLength != 0);
                    matchAvailable = 0;
                    matchLength = MIN_MATCH - 1;
                    strstart++;

                    if (bflush != 0) FlushBlock(0);
                }
                else if (matchAvailable != 0)
                {
                    int bflush = TallyLit(window[strstart - 1]);
                    if (bflush != 0) FlushBlock(0);
                    strstart++;
                    lookahead--;
                }
                else
                {
                    matchAvailable = 1;
                    strstart++;
                    lookahead--;
                }
            }

            if (matchAvailable != 0)
            {
                TallyLit(window[strstart - 1]);
                matchAvailable = 0;
            }
            insert = strstart < MIN_MATCH - 1 ? strstart : MIN_MATCH - 1;
            FlushBlock(1);
        }
    }
}
