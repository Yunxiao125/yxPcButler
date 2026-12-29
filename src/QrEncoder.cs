using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YxPcButler
{
    /// <summary>
    /// Self-contained ISO/IEC 18004 QR Code encoder (Byte mode, ECC Level L, Versions 1-10).
    /// Supports up to 271 UTF-8 bytes with zero external dependencies.
    /// </summary>
    public static class QrEncoder
    {
        // Version 1..10 ECC Level L parameters:
        // TotalDataCodewords, EcCodewordsPerBlock, Group1Blocks, Group1DataCw, Group2Blocks, Group2DataCw
        private static readonly int[][] VersionParamsL = new int[][]
        {
            null,
            new int[] { 19,  7, 1, 19, 0,  0 }, // V1 (21x21)
            new int[] { 34, 10, 1, 34, 0,  0 }, // V2 (25x25)
            new int[] { 55, 15, 1, 55, 0,  0 }, // V3 (29x29)
            new int[] { 80, 20, 1, 80, 0,  0 }, // V4 (33x33)
            new int[] { 108, 26, 1, 108, 0, 0 }, // V5 (37x37)
            new int[] { 136, 18, 2, 68, 0,  0 }, // V6 (41x41)
            new int[] { 156, 20, 2, 78, 0,  0 }, // V7 (45x45)
            new int[] { 194, 24, 2, 97, 0,  0 }, // V8 (49x49)
            new int[] { 232, 30, 2, 116, 0, 0 }, // V9 (53x53)
            new int[] { 274, 18, 2, 68, 2, 69 }, // V10 (57x57)
        };

        // Alignment pattern center coordinates (ISO/IEC 18004 Table E.1)
        private static readonly int[][] AlignmentCoords = new int[][]
        {
            null,
            new int[] { },
            new int[] { 6, 18 },
            new int[] { 6, 22 },
            new int[] { 6, 26 },
            new int[] { 6, 30 },
            new int[] { 6, 34 },
            new int[] { 6, 22, 38 },
            new int[] { 6, 24, 42 },
            new int[] { 6, 26, 46 },
            new int[] { 6, 28, 50 },
        };

        private static readonly byte[] GfExp = new byte[512];
        private static readonly byte[] GfLog = new byte[256];

        static QrEncoder()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                GfExp[i] = (byte)x;
                GfLog[x] = (byte)i;
                x <<= 1;
                if ((x & 0x100) != 0) x ^= 0x11D;
            }
            for (int i = 255; i < 512; i++)
            {
                GfExp[i] = GfExp[i - 255];
            }
        }

        private static byte GfMul(byte a, byte b)
        {
            if (a == 0 || b == 0) return 0;
            return GfExp[GfLog[a] + GfLog[b]];
        }

        private static byte[] PolyMul(byte[] p, byte[] q)
        {
            byte[] res = new byte[p.Length + q.Length - 1];
            for (int i = 0; i < p.Length; i++)
            {
                for (int j = 0; j < q.Length; j++)
                {
                    res[i + j] ^= GfMul(p[i], q[j]);
                }
            }
            return res;
        }

        private static byte[] ComputeRsGenerator(int degree)
        {
            byte[] gen = new byte[] { 1 };
            for (int i = 0; i < degree; i++)
            {
                gen = PolyMul(gen, new byte[] { 1, GfExp[i] });
            }
            return gen;
        }

        private static byte[] ComputeRsRemainder(byte[] data, int ecLen)
        {
            byte[] gen = ComputeRsGenerator(ecLen);
            byte[] buf = new byte[data.Length + ecLen];
            Array.Copy(data, 0, buf, 0, data.Length);
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = buf[i];
                if (factor != 0)
                {
                    for (int j = 0; j < gen.Length; j++)
                    {
                        buf[i + j] ^= GfMul(gen[j], factor);
                    }
                }
            }
            byte[] rem = new byte[ecLen];
            Array.Copy(buf, data.Length, rem, 0, ecLen);
            return rem;
        }

        private static void AppendBits(List<bool> bits, int value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                bits.Add(((value >> i) & 1) != 0);
            }
        }

        public static bool[,] Encode(string text)
        {
            byte[] payload = Encoding.UTF8.GetBytes(text ?? "");
            int version = -1;
            for (int v = 1; v <= 10; v++)
            {
                int ccBits = v >= 10 ? 16 : 8;
                int totalBitsNeeded = 4 + ccBits + payload.Length * 8;
                int capacityBits = VersionParamsL[v][0] * 8;
                if (totalBitsNeeded <= capacityBits)
                {
                    version = v;
                    break;
                }
            }
            if (version < 0)
                throw new ArgumentException("QR payload too long (max 271 bytes).");

            int[] vp = VersionParamsL[version];
            int totalDataCw = vp[0];
            int ecCwPerBlock = vp[1];
            int g1Blocks = vp[2];
            int g1DataCw = vp[3];
            int g2Blocks = vp[4];
            int g2DataCw = vp[5];

            // Build bit stream: Byte mode (0100) + count + data + terminator + padding
            List<bool> bits = new List<bool>(totalDataCw * 8);
            AppendBits(bits, 0x4, 4);
            AppendBits(bits, payload.Length, version >= 10 ? 16 : 8);
            for (int i = 0; i < payload.Length; i++)
            {
                AppendBits(bits, payload[i], 8);
            }
            int dataCapBits = totalDataCw * 8;
            int termLen = Math.Min(4, dataCapBits - bits.Count);
            AppendBits(bits, 0, termLen);
            while (bits.Count % 8 != 0) bits.Add(false);

            byte[] dataCw = new byte[totalDataCw];
            int byteCount = bits.Count / 8;
            for (int i = 0; i < byteCount; i++)
            {
                byte b = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    b = (byte)((b << 1) | (bits[i * 8 + bit] ? 1 : 0));
                }
                dataCw[i] = b;
            }
            byte[] padBytes = new byte[] { 0xEC, 0x11 };
            int padIdx = 0;
            for (int i = byteCount; i < totalDataCw; i++)
            {
                dataCw[i] = padBytes[padIdx & 1];
                padIdx++;
            }

            // Split into blocks & compute RS ECC
            List<byte[]> dataBlocks = new List<byte[]>();
            List<byte[]> ecBlocks = new List<byte[]>();
            int offset = 0;
            for (int i = 0; i < g1Blocks; i++)
            {
                byte[] blk = new byte[g1DataCw];
                Array.Copy(dataCw, offset, blk, 0, g1DataCw);
                offset += g1DataCw;
                dataBlocks.Add(blk);
                ecBlocks.Add(ComputeRsRemainder(blk, ecCwPerBlock));
            }
            for (int i = 0; i < g2Blocks; i++)
            {
                byte[] blk = new byte[g2DataCw];
                Array.Copy(dataCw, offset, blk, 0, g2DataCw);
                offset += g2DataCw;
                dataBlocks.Add(blk);
                ecBlocks.Add(ComputeRsRemainder(blk, ecCwPerBlock));
            }

            // Interleave codewords
            List<byte> finalCw = new List<byte>(totalDataCw + (g1Blocks + g2Blocks) * ecCwPerBlock);
            int maxDataLen = Math.Max(g1DataCw, g2DataCw);
            for (int col = 0; col < maxDataLen; col++)
            {
                for (int b = 0; b < dataBlocks.Count; b++)
                {
                    if (col < dataBlocks[b].Length) finalCw.Add(dataBlocks[b][col]);
                }
            }
            for (int col = 0; col < ecCwPerBlock; col++)
            {
                for (int b = 0; b < ecBlocks.Count; b++)
                {
                    finalCw.Add(ecBlocks[b][col]);
                }
            }

            int dim = 17 + 4 * version;
            bool[,] isFunc = new bool[dim, dim];
            bool[,] baseMat = new bool[dim, dim];

            // Finder patterns + separators
            PlaceFinder(baseMat, isFunc, 0, 0);
            PlaceFinder(baseMat, isFunc, 0, dim - 7);
            PlaceFinder(baseMat, isFunc, dim - 7, 0);

            // Alignment patterns
            int[] ac = AlignmentCoords[version];
            for (int r = 0; r < ac.Length; r++)
            {
                for (int c = 0; c < ac.Length; c++)
                {
                    int cr = ac[r];
                    int cc = ac[c];
                    // Skip corners overlapping finders
                    if ((cr <= 8 && cc <= 8) || (cr <= 8 && cc >= dim - 9) || (cr >= dim - 9 && cc <= 8))
                        continue;
                    PlaceAlignment(baseMat, isFunc, cr, cc);
                }
            }

            // Timing patterns
            for (int i = 8; i < dim - 8; i++)
            {
                bool dark = (i % 2) == 0;
                baseMat[6, i] = dark; isFunc[6, i] = true;
                baseMat[i, 6] = dark; isFunc[i, 6] = true;
            }

            // Reserve format info strips
            for (int i = 0; i < 9; i++)
            {
                isFunc[8, i] = true;
                isFunc[i, 8] = true;
            }
            for (int i = 0; i < 8; i++)
            {
                isFunc[8, dim - 1 - i] = true;
                isFunc[dim - 1 - i, 8] = true;
            }
            // Dark module
            baseMat[4 * version + 9, 8] = true;
            isFunc[4 * version + 9, 8] = true;

            // Reserve version info strips for V7..V10
            if (version >= 7)
            {
                int vInfo = ComputeVersionInfo(version);
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((vInfo >> i) & 1) != 0;
                    int r = i / 3;
                    int c = dim - 11 + (i % 3);
                    baseMat[r, c] = bit; isFunc[r, c] = true;
                    baseMat[c, r] = bit; isFunc[c, r] = true;
                }
            }

            // Place data bits in zig-zag
            int bitIdx = 0;
            int totalBits = finalCw.Count * 8;
            bool upward = true;
            for (int rightCol = dim - 1; rightCol >= 1; rightCol -= 2)
            {
                if (rightCol == 6) rightCol = 5;
                for (int vert = 0; vert < dim; vert++)
                {
                    int row = upward ? (dim - 1 - vert) : vert;
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int col = rightCol - dx;
                        if (isFunc[row, col]) continue;
                        bool dark = false;
                        if (bitIdx < totalBits)
                        {
                            dark = ((finalCw[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                            bitIdx++;
                        }
                        baseMat[row, col] = dark;
                    }
                }
                upward = !upward;
            }

            // Evaluate all 8 masks and choose lowest penalty score
            int bestMask = 0;
            int bestPenalty = int.MaxValue;
            bool[,] bestMat = null;

            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] m = (bool[,])baseMat.Clone();
                for (int r = 0; r < dim; r++)
                {
                    for (int c = 0; c < dim; c++)
                    {
                        if (!isFunc[r, c] && MaskBit(mask, r, c))
                            m[r, c] = !m[r, c];
                    }
                }
                PlaceFormatInfo(m, 0x01, mask); // ECC L = 01
                int penalty = EvaluatePenalty(m);
                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    bestMask = mask;
                    bestMat = m;
                }
            }

            return bestMat;
        }

        private static bool MaskBit(int mask, int r, int c)
        {
            switch (mask)
            {
                case 0: return ((r + c) % 2) == 0;
                case 1: return (r % 2) == 0;
                case 2: return (c % 3) == 0;
                case 3: return ((r + c) % 3) == 0;
                case 4: return (((r / 2) + (c / 3)) % 2) == 0;
                case 5: return ((r * c) % 2 + (r * c) % 3) == 0;
                case 6: return ((((r * c) % 2) + ((r * c) % 3)) % 2) == 0;
                case 7: return ((((r + c) % 2) + ((r * c) % 3)) % 2) == 0;
                default: return false;
            }
        }

        private static void PlaceFinder(bool[,] mat, bool[,] isFunc, int top, int left)
        {
            int dim = mat.GetLength(0);
            for (int r = -1; r <= 7; r++)
            {
                for (int c = -1; c <= 7; c++)
                {
                    int rr = top + r;
                    int cc = left + c;
                    if (rr < 0 || rr >= dim || cc < 0 || cc >= dim) continue;
                    isFunc[rr, cc] = true;
                    if (r == -1 || r == 7 || c == -1 || c == 7)
                    {
                        mat[rr, cc] = false;
                    }
                    else
                    {
                        int dist = Math.Max(Math.Abs(r - 3), Math.Abs(c - 3));
                        mat[rr, cc] = (dist != 2);
                    }
                }
            }
        }

        private static void PlaceAlignment(bool[,] mat, bool[,] isFunc, int cr, int cc)
        {
            for (int dr = -2; dr <= 2; dr++)
            {
                for (int dc = -2; dc <= 2; dc++)
                {
                    int dist = Math.Max(Math.Abs(dr), Math.Abs(dc));
                    mat[cr + dr, cc + dc] = (dist != 1);
                    isFunc[cr + dr, cc + dc] = true;
                }
            }
        }

        private static int ComputeFormatInfo(int ecBits, int mask)
        {
            int data = (ecBits << 3) | mask;
            int rem = data << 10;
            for (int i = 14; i >= 10; i--)
            {
                if (((rem >> i) & 1) != 0)
                    rem ^= (0x537 << (i - 10));
            }
            return ((data << 10) | rem) ^ 0x5412;
        }

        private static int ComputeVersionInfo(int version)
        {
            int rem = version << 12;
            for (int i = 17; i >= 12; i--)
            {
                if (((rem >> i) & 1) != 0)
                    rem ^= (0x1F25 << (i - 12));
            }
            return (version << 12) | rem;
        }

        private static void PlaceFormatInfo(bool[,] mat, int ecBits, int mask)
        {
            int dim = mat.GetLength(0);
            int fmt = ComputeFormatInfo(ecBits, mask);

            // Around top-left finder
            for (int i = 0; i <= 5; i++) mat[8, i] = ((fmt >> (14 - i)) & 1) != 0;
            mat[8, 7] = ((fmt >> 8) & 1) != 0;
            mat[8, 8] = ((fmt >> 7) & 1) != 0;
            mat[7, 8] = ((fmt >> 6) & 1) != 0;
            for (int i = 0; i <= 5; i++) mat[5 - i, 8] = ((fmt >> (5 - i)) & 1) != 0;

            // Bottom-left vertical (bits 14..8 from bottom up)
            for (int i = 0; i < 7; i++) mat[dim - 1 - i, 8] = ((fmt >> (14 - i)) & 1) != 0;
            // Top-right horizontal (bits 7..0 from left to right)
            for (int i = 0; i < 8; i++) mat[8, dim - 8 + i] = ((fmt >> (7 - i)) & 1) != 0;
        }

        private static int EvaluatePenalty(bool[,] m)
        {
            int dim = m.GetLength(0);
            int penalty = 0;

            // Rule 1: Runs in rows & cols
            for (int r = 0; r < dim; r++)
            {
                int runLen = 1;
                for (int c = 1; c < dim; c++)
                {
                    if (m[r, c] == m[r, c - 1]) runLen++;
                    else
                    {
                        if (runLen >= 5) penalty += 3 + (runLen - 5);
                        runLen = 1;
                    }
                }
                if (runLen >= 5) penalty += 3 + (runLen - 5);
            }
            for (int c = 0; c < dim; c++)
            {
                int runLen = 1;
                for (int r = 1; r < dim; r++)
                {
                    if (m[r, c] == m[r - 1, c]) runLen++;
                    else
                    {
                        if (runLen >= 5) penalty += 3 + (runLen - 5);
                        runLen = 1;
                    }
                }
                if (runLen >= 5) penalty += 3 + (runLen - 5);
            }

            // Rule 2: 2x2 blocks
            for (int r = 0; r < dim - 1; r++)
            {
                for (int c = 0; c < dim - 1; c++)
                {
                    bool v = m[r, c];
                    if (m[r, c + 1] == v && m[r + 1, c] == v && m[r + 1, c + 1] == v)
                        penalty += 3;
                }
            }

            // Rule 4: Dark balance
            int dark = 0;
            for (int r = 0; r < dim; r++)
                for (int c = 0; c < dim; c++)
                    if (m[r, c]) dark++;
            int total = dim * dim;
            int k = Math.Abs(dark * 20 - total * 10) / total;
            penalty += k * 10;

            return penalty;
        }

        public static BitmapSource RenderBitmapSource(string text, int modulePixels, int quietZoneModules)
        {
            bool[,] mat = Encode(text);
            int dim = mat.GetLength(0);
            int totalModules = dim + quietZoneModules * 2;
            int px = totalModules * modulePixels;
            int stride = px * 4;
            byte[] pixels = new byte[stride * px];

            // Fill crisp white background (guarantees instant scan on every phone camera)
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 255;

            for (int r = 0; r < dim; r++)
            {
                for (int c = 0; c < dim; c++)
                {
                    if (!mat[r, c]) continue;
                    int y0 = (r + quietZoneModules) * modulePixels;
                    int x0 = (c + quietZoneModules) * modulePixels;
                    for (int dy = 0; dy < modulePixels; dy++)
                    {
                        int rowOffset = (y0 + dy) * stride;
                        for (int dx = 0; dx < modulePixels; dx++)
                        {
                            int off = rowOffset + (x0 + dx) * 4;
                            // Deep obsidian ink (#0B0F15) for luxury look while maintaining >18:1 contrast
                            pixels[off] = 21;     // B
                            pixels[off + 1] = 15; // G
                            pixels[off + 2] = 11; // R
                            pixels[off + 3] = 255;
                        }
                    }
                }
            }

            BitmapSource bmp = BitmapSource.Create(px, px, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            bmp.Freeze();
            return bmp;
        }

        public static byte[] RenderPngBytes(string text, int modulePixels, int quietZoneModules)
        {
            BitmapSource bmp = RenderBitmapSource(text, modulePixels, quietZoneModules);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (MemoryStream ms = new MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }
    }
}
