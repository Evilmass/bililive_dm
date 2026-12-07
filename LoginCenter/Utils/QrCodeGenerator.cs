using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LoginCenter.Utils
{
    /// <summary>
    /// Self-contained ISO/IEC 18004 QR Code encoder (Byte mode, Versions 1-40, EC levels L/M/Q/H)
    /// and crisp WPF BitmapSource renderer. Zero external dependencies.
    /// </summary>
    internal sealed class QrCode
    {
        public enum Ecc
        {
            Low = 0,
            Medium = 1,
            Quartile = 2,
            High = 3
        }

        private static readonly int[] EccFormatBits = { 1, 0, 3, 2 }; // L=01, M=00, Q=11, H=10

        // Error correction codewords per block [ecc, version]
        private static readonly sbyte[,] EccCodewordsPerBlock =
        {
            // Version: 0,  1,  2,  3,  4,  5,  6,  7,  8,  9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40
            { -1,  7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 }, // Low
            { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 }, // Medium
            { -1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 }, // Quartile
            { -1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 }, // High
        };

        // Number of error correction blocks [ecc, version]
        private static readonly sbyte[,] NumErrorCorrectionBlocks =
        {
            { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4,  4,  4,  4,  4,  6,  6,  6,  6,  7,  8,  8,  9,  9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 }, // Low
            { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5,  5,  8,  9,  9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 }, // Medium
            { -1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8,  8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68 }, // Quartile
            { -1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81 }, // High
        };

        private const int PenaltyN1 = 3;
        private const int PenaltyN2 = 3;
        private const int PenaltyN3 = 40;
        private const int PenaltyN4 = 10;

        public int Version { get; }
        public int Size { get; }
        public Ecc ErrorCorrectionLevel { get; }
        public int Mask { get; }

        private readonly bool[,] _modules;
        private readonly bool[,] _isFunction;

        public bool GetModule(int x, int y)
        {
            return x >= 0 && x < Size && y >= 0 && y < Size && _modules[y, x];
        }

        public static QrCode EncodeText(string text, Ecc ecl = Ecc.Medium)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            byte[] data = Encoding.UTF8.GetBytes(text);
            return EncodeBinary(data, ecl);
        }

        public static QrCode EncodeBinary(byte[] data, Ecc ecl = Ecc.Medium)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            int version = -1;
            int dataUsedBits = 0;
            for (int v = 1; v <= 40; v++)
            {
                int ccBits = v <= 9 ? 8 : 16;
                int totalBits = 4 + ccBits + data.Length * 8;
                int capacityBits = GetNumDataCodewords(v, ecl) * 8;
                if (totalBits <= capacityBits)
                {
                    version = v;
                    dataUsedBits = totalBits;
                    break;
                }
            }
            if (version == -1)
                throw new ArgumentException("Data too long for QR Code.");

            // Build bit buffer (Byte mode indicator = 0b0100)
            var bb = new BitBuffer();
            bb.AppendBits(0x4, 4);
            bb.AppendBits(data.Length, version <= 9 ? 8 : 16);
            for (int i = 0; i < data.Length; i++)
                bb.AppendBits(data[i], 8);

            int dataCapacityBits = GetNumDataCodewords(version, ecl) * 8;
            // Terminator (up to 4 zero bits)
            bb.AppendBits(0, Math.Min(4, dataCapacityBits - bb.BitLength));
            // Pad to byte boundary
            bb.AppendBits(0, (8 - (bb.BitLength % 8)) % 8);
            // Alternating pad bytes 0xEC, 0x11
            for (int padByte = 0xEC; bb.BitLength < dataCapacityBits; padByte ^= 0xEC ^ 0x11)
                bb.AppendBits(padByte, 8);

            byte[] dataCodewords = bb.ToBytes();
            return new QrCode(version, ecl, dataCodewords);
        }

        private QrCode(int version, Ecc ecl, byte[] dataCodewords)
        {
            Version = version;
            ErrorCorrectionLevel = ecl;
            Size = version * 4 + 17;
            _modules = new bool[Size, Size];
            _isFunction = new bool[Size, Size];

            DrawFunctionPatterns();
            byte[] allCodewords = AddEccAndInterleave(dataCodewords);
            DrawCodewords(allCodewords);

            // Evaluate all 8 masks and pick the one with minimum penalty
            int bestMask = 0;
            int minPenalty = int.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                ApplyMask(i);
                DrawFormatBits(i);
                int penalty = GetPenaltyScore();
                if (penalty < minPenalty)
                {
                    bestMask = i;
                    minPenalty = penalty;
                }
                ApplyMask(i); // XOR is self-inverse; revert
            }

            Mask = bestMask;
            ApplyMask(bestMask);
            DrawFormatBits(bestMask);
        }

        public BitmapSource ToBitmapSource(int pixelsPerModule = 8, int borderModules = 4)
        {
            if (pixelsPerModule <= 0) throw new ArgumentOutOfRangeException(nameof(pixelsPerModule));
            if (borderModules < 0) throw new ArgumentOutOfRangeException(nameof(borderModules));

            int imgModules = Size + borderModules * 2;
            int width = imgModules * pixelsPerModule;
            int height = width;
            int stride = width * 4;
            byte[] pixels = new byte[height * stride];

            // Fill white (BGRA = 255, 255, 255, 255)
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = 255;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    if (!_modules[y, x]) continue;
                    int px0 = (x + borderModules) * pixelsPerModule;
                    int py0 = (y + borderModules) * pixelsPerModule;
                    for (int dy = 0; dy < pixelsPerModule; dy++)
                    {
                        int rowOffset = (py0 + dy) * stride;
                        for (int dx = 0; dx < pixelsPerModule; dx++)
                        {
                            int idx = rowOffset + (px0 + dx) * 4;
                            pixels[idx] = 0;       // B
                            pixels[idx + 1] = 0;   // G
                            pixels[idx + 2] = 0;   // R
                            pixels[idx + 3] = 255; // A
                        }
                    }
                }
            }

            var bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            bmp.Freeze();
            return bmp;
        }

        private void DrawFunctionPatterns()
        {
            // Timing patterns
            for (int i = 0; i < Size; i++)
            {
                SetFunctionModule(6, i, i % 2 == 0);
                SetFunctionModule(i, 6, i % 2 == 0);
            }

            // Three finder patterns (with separators)
            DrawFinderPattern(3, 3);
            DrawFinderPattern(Size - 4, 3);
            DrawFinderPattern(3, Size - 4);

            // Alignment patterns
            int[] alignPos = GetAlignmentPatternPositions(Version);
            int numAlign = alignPos.Length;
            for (int i = 0; i < numAlign; i++)
            {
                for (int j = 0; j < numAlign; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == numAlign - 1) || (i == numAlign - 1 && j == 0))
                        continue;
                    DrawAlignmentPattern(alignPos[i], alignPos[j]);
                }
            }

            // Reserve format info (dummy mask 0) and version info
            DrawFormatBits(0);
            DrawVersion();
        }

        private void DrawFormatBits(int mask)
        {
            int data = (EccFormatBits[(int)ErrorCorrectionLevel] << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++)
                rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            // First copy around top-left finder
            for (int i = 0; i <= 5; i++)
                SetFunctionModule(8, i, GetBit(bits, i));
            SetFunctionModule(8, 7, GetBit(bits, 6));
            SetFunctionModule(8, 8, GetBit(bits, 7));
            SetFunctionModule(7, 8, GetBit(bits, 8));
            for (int i = 9; i < 15; i++)
                SetFunctionModule(14 - i, 8, GetBit(bits, i));

            // Second copy around bottom-left and top-right finders
            for (int i = 0; i < 8; i++)
                SetFunctionModule(Size - 1 - i, 8, GetBit(bits, i));
            for (int i = 8; i < 15; i++)
                SetFunctionModule(8, Size - 15 + i, GetBit(bits, i));
            SetFunctionModule(8, Size - 8, true); // Dark module
        }

        private void DrawVersion()
        {
            if (Version < 7) return;
            int rem = Version;
            for (int i = 0; i < 12; i++)
                rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = (Version << 12) | rem;

            for (int i = 0; i < 18; i++)
            {
                bool color = GetBit(bits, i);
                int a = Size - 11 + i % 3;
                int b = i / 3;
                SetFunctionModule(a, b, color);
                SetFunctionModule(b, a, color);
            }
        }

        private void DrawFinderPattern(int x, int y)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    int xx = x + dx;
                    int yy = y + dy;
                    if (xx >= 0 && xx < Size && yy >= 0 && yy < Size)
                        SetFunctionModule(xx, yy, dist != 2 && dist != 4);
                }
            }
        }

        private void DrawAlignmentPattern(int x, int y)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                    SetFunctionModule(x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }
        }

        private void SetFunctionModule(int x, int y, bool isDark)
        {
            _modules[y, x] = isDark;
            _isFunction[y, x] = true;
        }

        private byte[] AddEccAndInterleave(byte[] data)
        {
            int numBlocks = NumErrorCorrectionBlocks[(int)ErrorCorrectionLevel, Version];
            int blockEccLen = EccCodewordsPerBlock[(int)ErrorCorrectionLevel, Version];
            int rawCodewords = GetNumRawDataModules(Version) / 8;
            int numShortBlocks = numBlocks - rawCodewords % numBlocks;
            int shortBlockLen = rawCodewords / numBlocks;

            byte[][] blocks = new byte[numBlocks][];
            byte[] rsDiv = ReedSolomonComputeDivisor(blockEccLen);
            for (int i = 0, k = 0; i < numBlocks; i++)
            {
                int datLen = shortBlockLen - blockEccLen + (i < numShortBlocks ? 0 : 1);
                byte[] dat = new byte[datLen];
                Array.Copy(data, k, dat, 0, datLen);
                k += datLen;

                byte[] ecc = ReedSolomonComputeRemainder(dat, rsDiv);
                byte[] block = new byte[shortBlockLen + 1];
                Array.Copy(dat, 0, block, 0, datLen);
                Array.Copy(ecc, 0, block, shortBlockLen - blockEccLen + (i < numShortBlocks ? 0 : 1), blockEccLen);
                blocks[i] = block;
            }

            byte[] result = new byte[rawCodewords];
            int idx = 0;
            // Interleave data codewords
            for (int i = 0; i < shortBlockLen - blockEccLen + 1; i++)
            {
                for (int j = 0; j < numBlocks; j++)
                {
                    if (i != shortBlockLen - blockEccLen || j >= numShortBlocks)
                        result[idx++] = blocks[j][i];
                }
            }
            // Interleave ECC codewords
            for (int i = 0; i < blockEccLen; i++)
            {
                for (int j = 0; j < numBlocks; j++)
                {
                    int eccOffset = shortBlockLen - blockEccLen + (j < numShortBlocks ? 0 : 1);
                    result[idx++] = blocks[j][eccOffset + i];
                }
            }
            return result;
        }

        private void DrawCodewords(byte[] data)
        {
            int i = 0; // Bit index into data
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? Size - 1 - vert : vert;
                        if (!_isFunction[y, x] && i < data.Length * 8)
                        {
                            _modules[y, x] = GetBit(data[i >> 3], 7 - (i & 7));
                            i++;
                        }
                    }
                }
            }
        }

        private void ApplyMask(int mask)
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    if (_isFunction[y, x]) continue;
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = (x * y) % 2 + (x * y) % 3 == 0; break;
                        case 6: invert = ((x * y) % 2 + (x * y) % 3) % 2 == 0; break;
                        case 7: invert = ((x + y) % 2 + (x * y) % 3) % 2 == 0; break;
                        default: throw new ArgumentOutOfRangeException(nameof(mask));
                    }
                    _modules[y, x] ^= invert;
                }
            }
        }

        private int GetPenaltyScore()
        {
            int result = 0;

            // Adjacent modules in row having same color, and finder-like patterns
            for (int y = 0; y < Size; y++)
            {
                bool runColor = false;
                int runX = 0;
                int[] runHistory = new int[7];
                for (int x = 0; x < Size; x++)
                {
                    if (_modules[y, x] == runColor)
                    {
                        runX++;
                        if (runX == 5) result += PenaltyN1;
                        else if (runX > 5) result++;
                    }
                    else
                    {
                        FinderPenaltyAddHistory(runX, runHistory);
                        if (!runColor) result += FinderPenaltyCountPatterns(runHistory) * PenaltyN3;
                        runColor = _modules[y, x];
                        runX = 1;
                    }
                }
                result += FinderPenaltyTerminateAndCount(runColor, runX, runHistory) * PenaltyN3;
            }

            // Adjacent modules in column having same color, and finder-like patterns
            for (int x = 0; x < Size; x++)
            {
                bool runColor = false;
                int runY = 0;
                int[] runHistory = new int[7];
                for (int y = 0; y < Size; y++)
                {
                    if (_modules[y, x] == runColor)
                    {
                        runY++;
                        if (runY == 5) result += PenaltyN1;
                        else if (runY > 5) result++;
                    }
                    else
                    {
                        FinderPenaltyAddHistory(runY, runHistory);
                        if (!runColor) result += FinderPenaltyCountPatterns(runHistory) * PenaltyN3;
                        runColor = _modules[y, x];
                        runY = 1;
                    }
                }
                result += FinderPenaltyTerminateAndCount(runColor, runY, runHistory) * PenaltyN3;
            }

            // 2x2 blocks of same color
            for (int y = 0; y < Size - 1; y++)
            {
                for (int x = 0; x < Size - 1; x++)
                {
                    bool color = _modules[y, x];
                    if (color == _modules[y, x + 1] && color == _modules[y + 1, x] && color == _modules[y + 1, x + 1])
                        result += PenaltyN2;
                }
            }

            // Balance of dark and light modules
            int dark = 0;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    if (_modules[y, x]) dark++;
            int total = Size * Size;
            int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            result += k * PenaltyN4;
            return result;
        }

        private int FinderPenaltyCountPatterns(int[] runHistory)
        {
            int n = runHistory[1];
            bool core = n > 0 && runHistory[2] == n && runHistory[3] == n * 3 && runHistory[4] == n && runHistory[5] == n;
            return (core && runHistory[0] >= n * 4 && runHistory[6] >= n ? 1 : 0)
                 + (core && runHistory[6] >= n * 4 && runHistory[0] >= n ? 1 : 0);
        }

        private int FinderPenaltyTerminateAndCount(bool currentRunColor, int currentRunLength, int[] runHistory)
        {
            if (currentRunColor)
            {
                FinderPenaltyAddHistory(currentRunLength, runHistory);
                currentRunLength = 0;
            }
            currentRunLength += Size;
            FinderPenaltyAddHistory(currentRunLength, runHistory);
            return FinderPenaltyCountPatterns(runHistory);
        }

        private void FinderPenaltyAddHistory(int currentRunLength, int[] runHistory)
        {
            if (runHistory[0] == 0) currentRunLength += Size;
            Array.Copy(runHistory, 0, runHistory, 1, runHistory.Length - 1);
            runHistory[0] = currentRunLength;
        }

        private static int[] GetAlignmentPatternPositions(int ver)
        {
            if (ver == 1) return new int[0];
            int numAlign = ver / 7 + 2;
            int step = (ver == 32) ? 26 : ((ver * 4 + numAlign * 2 + 1) / (numAlign * 2 - 2)) * 2;
            int[] result = new int[numAlign];
            result[0] = 6;
            for (int i = numAlign - 1, pos = ver * 4 + 10; i >= 1; i--, pos -= step)
                result[i] = pos;
            return result;
        }

        private static int GetNumRawDataModules(int ver)
        {
            int result = (16 * ver + 128) * ver + 64;
            if (ver >= 2)
            {
                int numAlign = ver / 7 + 2;
                result -= (25 * numAlign - 10) * numAlign - 55;
                if (ver >= 7) result -= 36;
            }
            return result;
        }

        private static int GetNumDataCodewords(int ver, Ecc ecl)
        {
            return GetNumRawDataModules(ver) / 8
                 - EccCodewordsPerBlock[(int)ecl, ver] * NumErrorCorrectionBlocks[(int)ecl, ver];
        }

        private static byte[] ReedSolomonComputeDivisor(int degree)
        {
            byte[] result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < result.Length; j++)
                {
                    result[j] = (byte)ReedSolomonMultiply(result[j], root);
                    if (j + 1 < result.Length)
                        result[j] ^= result[j + 1];
                }
                root = ReedSolomonMultiply(root, 0x02);
            }
            return result;
        }

        private static byte[] ReedSolomonComputeRemainder(byte[] data, byte[] divisor)
        {
            byte[] result = new byte[divisor.Length];
            foreach (byte b in data)
            {
                byte factor = (byte)(b ^ result[0]);
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++)
                    result[i] ^= (byte)ReedSolomonMultiply(divisor[i], factor);
            }
            return result;
        }

        private static int ReedSolomonMultiply(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return z;
        }

        private static bool GetBit(int x, int i)
        {
            return ((x >> i) & 1) != 0;
        }

        private sealed class BitBuffer
        {
            private readonly List<byte> _bytes = new List<byte>();
            public int BitLength { get; private set; }

            public void AppendBits(int val, int len)
            {
                for (int i = len - 1; i >= 0; i--)
                {
                    if ((BitLength & 7) == 0) _bytes.Add(0);
                    if (((val >> i) & 1) != 0)
                        _bytes[BitLength >> 3] |= (byte)(1 << (7 - (BitLength & 7)));
                    BitLength++;
                }
            }

            public byte[] ToBytes()
            {
                return _bytes.ToArray();
            }
        }
    }
}
