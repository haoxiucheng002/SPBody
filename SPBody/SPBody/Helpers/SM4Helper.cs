using Serilog;
using System.Buffers;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using static SPBody.Helpers.EntityClass;
using ILogger = Serilog.ILogger;

namespace SPBody.Helpers
{
    public class SM4Helper
    {
        private static readonly ILogger _logger = Log.ForContext<SM4Helper>();

        public static async Task<List<ParameterFileConfig>> EncryptAsync(string operationId, List<ParameterFileConfig> accountLines,string sm4Key,CancellationToken cancellationToken = default)
        {
            // 参数验证
            ArgumentNullException.ThrowIfNull(accountLines);
            ArgumentException.ThrowIfNullOrEmpty(sm4Key);

            var logInfoTag = $"[{operationId}] [SM4加密]";

            // 初始化SM4上下文（只做一次）
            var Sm4ctx = SM4UTIL.Set_Encrypt_ECB_ctx(sm4Key);

            // 配置并行选项
            var parallelOptions = new ParallelOptions
            {
                // 使用CPU核心数的75%，避免过度竞争
                MaxDegreeOfParallelism = Math.Max(1, (int)Math.Ceiling(Environment.ProcessorCount * 0.75)),
                CancellationToken = cancellationToken
            };

            _logger.Information($"{logInfoTag} SM4字段加密开始，数据量：{accountLines.Count}，并行度：{parallelOptions.MaxDegreeOfParallelism}");

            try
            {
                // 使用 Task.StartAsync 将并行操作放到线程池中
                await Task.Run(() =>
                {
                    Parallel.ForEach(accountLines, parallelOptions, (row, state) =>
                    {
                        // 检查取消请求
                        if (cancellationToken.IsCancellationRequested)
                        {
                            _logger.Warning($"{logInfoTag} 检测到取消请求，停止处理");
                            state.Break();
                            return;
                        }

                        // 跳过无效数据
                        if (string.IsNullOrEmpty(row.Khbz) ||
                            string.IsNullOrEmpty(row.Jymm) ||
                            string.IsNullOrEmpty(row.Khdm))
                        {
                            _logger.Debug($"{logInfoTag} 跳过无效数据：KHBZ={row.Khbz}, JYMM={row.Jymm}, KHDM={row.Khdm}");
                            return;
                        }

                        try
                        {
                            // 执行加密
                            row.Khbz_c = SM4UTIL.Encrypt_ECB2(row.Khbz, Sm4ctx);
                            row.Jymm_c = SM4UTIL.Encrypt_ECB2(row.Jymm, Sm4ctx);
                            row.Khdm_c = SM4UTIL.Encrypt_ECB2(row.Khdm, Sm4ctx);
                        }
                        catch (Exception ex)
                        {
                            _logger.Error($"{logInfoTag} 加密失败：KHBZ={row.Khbz}, 错误：{ex.Message}");
                            // 可以选择抛出或继续
                            throw;
                        }
                    });
                }, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _logger.Warning($"{logInfoTag} 操作被取消");
                throw; // 重新抛出，让上层处理
            }
            catch (AggregateException aex)
            {
                // 处理 Parallel.ForEach 中的异常
                foreach (var ex in aex.InnerExceptions)
                {
                    _logger.Error($"{logInfoTag} 并行处理失败：{ex.Message}");
                }
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error($"{logInfoTag} 执行失败：{ex.Message}");
                throw;
            }

            _logger.Information($"{logInfoTag} 加密完成，处理数据量：{accountLines.Count}");

            return accountLines;
        }
    }
    public class SM4UTIL
    {
        private static readonly ThreadLocal<char[]> _base64Buffer = new(() => new char[1024]);

        //提供接口调用
        public static string Encrypt_ECB_Plus(string plainText, string secretKey)
        {
            SM4_Context Sm4ctx = Set_Encrypt_ECB_ctx(secretKey);
            return Convert.ToBase64String(SM4.Sm4_encrypt_ecb(Sm4ctx, Encoding.UTF8.GetBytes(plainText)));
        }

        public static byte[] Encrypt_ECB_Plus_byte(string plainText, string secretKey)
        {
            SM4_Context Sm4ctx = Set_Encrypt_ECB_ctx(secretKey);
            return SM4.Sm4_encrypt_ecb(Sm4ctx, Encoding.UTF8.GetBytes(plainText));
        }

        public static string Decrypt_ECB_Plus(string cipherText, string secretKey)
        {
            var ctx = new SM4_Context();
            byte[] keyBytes = Encoding.UTF8.GetBytes(secretKey);
            SM4.Sm4_setkey_dec(ctx, keyBytes);
            byte[] decrypted = SM4.Sm4_decrypt_ecb(ctx, Convert.FromBase64String(cipherText));
            return Encoding.UTF8.GetString(decrypted);
        }

        //新写法2.0
        private static readonly ArrayPool<byte> _bytePool = ArrayPool<byte>.Shared;
        public static string Encrypt_ECB2(string plainText, SM4_Context Sm4ctx)
        {
            // 复用线程本地的 StringBuilder 和 Buffer
            int byteCount = Encoding.UTF8.GetByteCount(plainText);
            int paddingLen = (16 - byteCount % 16) % 16;
            int totalLen = byteCount + paddingLen;

            // 租用字节数组
            byte[] plainBytes = _bytePool.Rent(byteCount);
            byte[] encrypted = _bytePool.Rent(totalLen);

            try
            {
                // 转换为字节
                int actualSize = Encoding.UTF8.GetBytes(plainText, 0, plainText.Length, plainBytes, 0);

                // 加密（直接写入 encrypted 数组）
                EncryptToBuffer(Sm4ctx, plainBytes, actualSize, encrypted);

                // Base64 编码到 pooled buffer
                int base64Len = ((totalLen + 2) / 3) * 4;
                char[] base64Buffer = ArrayPool<char>.Shared.Rent(base64Len);
                try
                {
                    int written = Convert.ToBase64CharArray(encrypted, 0, totalLen, base64Buffer, 0);
                    return new string(base64Buffer, 0, written);
                }
                finally
                {
                    ArrayPool<char>.Shared.Return(base64Buffer);
                }
            }
            finally
            {
                _bytePool.Return(plainBytes);
                _bytePool.Return(encrypted);
            }
        }
        private static void EncryptToBuffer(SM4_Context ctx, byte[] input, int inputLen, byte[] output)
        {
            int paddingLen = (16 - inputLen % 16) % 16;
            int totalLen = inputLen + paddingLen;

            Span<byte> inBlock = stackalloc byte[16];
            Span<byte> outBlock = stackalloc byte[16];

            for (int i = 0; i < totalLen; i += 16)
            {
                // 拷贝输入块
                if (i < inputLen)
                {
                    int copyLen = Math.Min(16, inputLen - i);
                    input.AsSpan(i, copyLen).CopyTo(inBlock);
                    if (copyLen < 16)
                        inBlock.Slice(copyLen).Clear();
                }
                else
                {
                    inBlock.Clear();
                }

                SM4.Sm4_one_round_Span(ctx.sk, inBlock, outBlock);
                outBlock.CopyTo(output.AsSpan(i, 16));
            }
        }
        private static byte[] EncryptEcbOptimized(SM4_Context ctx, byte[] input)
        {
            // 计算填充长度
            int paddingLen = (16 - input.Length % 16) % 16;
            int totalLen = input.Length + paddingLen;

            // 从池中租用数组
            byte[] paddedInput = _bytePool.Rent(totalLen);
            try
            {
                Array.Copy(input, 0, paddedInput, 0, input.Length);
                // 不需要填充0，因为Rent的数组可能包含脏数据，但SM4算法补0，需要清一下
                if (paddingLen > 0)
                    Array.Clear(paddedInput, input.Length, paddingLen);

                // 租用输出数组
                byte[] output = _bytePool.Rent(totalLen);
                try
                {
                    byte[] inBlock = _bytePool.Rent(16);
                    byte[] outBlock = _bytePool.Rent(16);
                    try
                    {
                        for (int i = 0; i < totalLen; i += 16)
                        {
                            Array.Copy(paddedInput, i, inBlock, 0, 16);
                            SM4.Sm4_one_round_Span(ctx.sk, inBlock, outBlock);
                            Array.Copy(outBlock, 0, output, i, 16);
                        }

                        // 返回新数组（因为调用方期望独立的数组）
                        byte[] result = new byte[totalLen];
                        Array.Copy(output, 0, result, 0, totalLen);
                        return result;
                    }
                    finally
                    {
                        _bytePool.Return(inBlock);
                        _bytePool.Return(outBlock);
                    }
                }
                finally
                {
                    _bytePool.Return(output);
                }
            }
            finally
            {
                _bytePool.Return(paddedInput);
            }
        }
        //新写法，占用CPU 61%
        public static string Encrypt_ECB(string plainText, SM4_Context Sm4ctx)
        {
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            byte[] encrypted = SM4.Sm4_encrypt_ecb(Sm4ctx, plainBytes);

            // 计算所需大小
            int requiredSize = (encrypted.Length + 2) / 3 * 4;

            // 获取或创建足够大的 buffer
            char[] buffer = _base64Buffer.Value!;
            if (buffer == null || buffer.Length < requiredSize)
            {
                buffer = new char[requiredSize];
                _base64Buffer.Value = buffer;
            }

            int bufferSize = Convert.ToBase64CharArray(encrypted, 0, encrypted.Length, buffer, 0);
            return new string(buffer, 0, bufferSize);
        }
        public static string Encrypt_ECB(byte[] plainBytes, string secretKey)
        {
            var ctx = new SM4_Context();
            byte[] keyBytes = Encoding.UTF8.GetBytes(secretKey);
            SM4.Sm4_setkey_enc(ctx, keyBytes);
            return Convert.ToBase64String(SM4.Sm4_encrypt_ecb(ctx, plainBytes));
        }
        public static SM4_Context Set_Encrypt_ECB_ctx(string secretKey)
        {
            var ctx = new SM4_Context();
            SM4.Sm4_setkey(ctx.sk, Encoding.UTF8.GetBytes(secretKey));
            return ctx;
        }
        public static string Encrypt_ECB(SM4_Context ctx, string plainText)
        {
            return Convert.ToBase64String(SM4.Sm4_encrypt_ecb(ctx, Encoding.UTF8.GetBytes(plainText)));
        }
        public static string Encrypt_ECB(long[] sk, string plainText)
        {
            return Convert.ToBase64String(SM4.Sm4_encrypt_ecb(sk, Encoding.UTF8.GetBytes(plainText)));
        }
        public static byte[] Encrypt_ECB(byte[] plainBytes, byte[] keyBytes)
        {
            var ctx = new SM4_Context();
            SM4.Sm4_setkey_enc(ctx, keyBytes);
            byte[] encrypted = SM4.Sm4_encrypt_ecb(ctx, plainBytes);
            return encrypted;
        }
        public static string Decrypt_ECB(string cipherText, string secretKey)
        {
            var ctx = new SM4_Context();
            byte[] keyBytes = Encoding.UTF8.GetBytes(secretKey);
            SM4.Sm4_setkey_dec(ctx, keyBytes);
            byte[] decrypted = SM4.Sm4_decrypt_ecb(ctx, Convert.FromBase64String(cipherText));
            return Encoding.UTF8.GetString(decrypted);
        }
        public static byte[] Decrypt_ECB2(string cipherText, string secretKey)
        {
            var ctx = new SM4_Context();
            byte[] keyBytes = Encoding.UTF8.GetBytes(secretKey);
            SM4.Sm4_setkey_dec(ctx, keyBytes);
            byte[] decrypted = SM4.Sm4_decrypt_ecb(ctx, Convert.FromBase64String(cipherText));
            return decrypted;
        }
        public static string GenerateAppSign(string url, string msgId, string data)
        {
            string strSeed = url + GetMd5Hash(data) + msgId;
            return GetSha256Hash(strSeed);
        }
        public static string GetMd5Hash(string input)
        {
            // 创建MD5实例
            using MD5 md5 = MD5.Create();
            // 将输入字符串转换为字节数组并计算哈希值
            //byte[] inputBytes = Encoding.UTF8.GetBytes(input);
            byte[] hashBytes = md5.ComputeHash(Encoding.UTF8.GetBytes(input));

            // 将字节数组转换为十六进制字符串
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < hashBytes.Length; i++)
            {
                sb.Append(hashBytes[i].ToString("x2"));
            }
            return sb.ToString();
        }
        public static string GetSha256Hash(string input)
        {
            // 创建 SHA256 算法实例
            using (SHA256 sha256Hash = SHA256.Create())
            {
                // 计算输入字符串的哈希值
                byte[] hashBytes = sha256Hash.ComputeHash(Encoding.UTF8.GetBytes(input));

                // 将字节数组转换为十六进制字符串
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < hashBytes.Length; i++)
                {
                    sb.Append(hashBytes[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }
    }
    public class SM4
    {
        //public static int SM4_ENCRYPT = 1;
        //public static int SM4_DECRYPT = 0;

        private static long GET_ULONG_BE(byte[] b, int i)
        {
            long n = (long)(b[i] & 0xff) << 24 | (long)((b[i + 1] & 0xff) << 16) | (long)((b[i + 2] & 0xff) << 8) | b[i + 3] & 0xff & 0xffffffffL;
            return n;
        }

        private static void PUT_ULONG_BE(long n, byte[] b, int i)
        {
            b[i] = (byte)(int)(0xFF & n >> 24);
            b[i + 1] = (byte)(int)(0xFF & n >> 16);
            b[i + 2] = (byte)(int)(0xFF & n >> 8);
            b[i + 3] = (byte)(int)(0xFF & n);
        }

        private static long SHL(long x, int n)
        {
            return (x & 0xFFFFFFFF) << n;
        }

        private static long ROTL(long x, int n)
        {
            return SHL(x, n) | x >> (32 - n);
        }

        private static void SWAP(long[] sk, int i)
        {
            long t = sk[i];
            sk[i] = sk[(31 - i)];
            sk[(31 - i)] = t;
        }

        public static byte[] SboxTable = new byte[] {
        0xd6, 0x90, 0xe9, 0xfe, 0xcc, 0xe1, 0x3d, 0xb7,
        0x16, 0xb6, 0x14, 0xc2, 0x28, 0xfb, 0x2c, 0x05,
        0x2b, 0x67, 0x9a, 0x76, 0x2a, 0xbe, 0x04, 0xc3,
        0xaa, 0x44, 0x13, 0x26, 0x49, 0x86, 0x06, 0x99,
        0x9c, 0x42, 0x50, 0xf4, 0x91, 0xef, 0x98, 0x7a,
        0x33, 0x54, 0x0b, 0x43, 0xed, 0xcf, 0xac, 0x62,
        0xe4, 0xb3, 0x1c, 0xa9, 0xc9, 0x08, 0xe8, 0x95,
        0x80, 0xdf, 0x94, 0xfa, 0x75, 0x8f, 0x3f, 0xa6,
        0x47, 0x07, 0xa7, 0xfc, 0xf3, 0x73, 0x17, 0xba,
        0x83, 0x59, 0x3c, 0x19, 0xe6, 0x85, 0x4f, 0xa8,
        0x68, 0x6b, 0x81, 0xb2, 0x71, 0x64, 0xda, 0x8b,
        0xf8, 0xeb, 0x0f, 0x4b, 0x70, 0x56, 0x9d, 0x35,
        0x1e, 0x24, 0x0e, 0x5e, 0x63, 0x58, 0xd1, 0xa2,
        0x25, 0x22, 0x7c, 0x3b, 0x01, 0x21, 0x78, 0x87,
        0xd4, 0x00, 0x46, 0x57, 0x9f, 0xd3, 0x27, 0x52,
        0x4c, 0x36, 0x02, 0xe7, 0xa0, 0xc4, 0xc8, 0x9e,
        0xea, 0xbf, 0x8a, 0xd2, 0x40, 0xc7, 0x38, 0xb5,
        0xa3, 0xf7, 0xf2, 0xce, 0xf9, 0x61, 0x15, 0xa1,
        0xe0, 0xae, 0x5d, 0xa4, 0x9b, 0x34, 0x1a, 0x55,
        0xad, 0x93, 0x32, 0x30, 0xf5, 0x8c, 0xb1, 0xe3,
        0x1d, 0xf6, 0xe2, 0x2e, 0x82, 0x66, 0xca, 0x60,
        0xc0, 0x29, 0x23, 0xab, 0x0d, 0x53, 0x4e, 0x6f,
        0xd5, 0xdb, 0x37, 0x45, 0xde, 0xfd, 0x8e, 0x2f,
        0x03, 0xff, 0x6a, 0x72, 0x6d, 0x6c, 0x5b, 0x51,
        0x8d, 0x1b, 0xaf, 0x92, 0xbb, 0xdd, 0xbc, 0x7f,
        0x11, 0xd9, 0x5c, 0x41, 0x1f, 0x10, 0x5a, 0xd8,
        0x0a, 0xc1, 0x31, 0x88, 0xa5, 0xcd, 0x7b, 0xbd,
        0x2d, 0x74, 0xd0, 0x12, 0xb8, 0xe5, 0xb4, 0xb0,
        0x89, 0x69, 0x97, 0x4a, 0x0c, 0x96, 0x77, 0x7e,
        0x65, 0xb9, 0xf1, 0x09, 0xc5, 0x6e, 0xc6, 0x84,
        0x18, 0xf0, 0x7d, 0xec, 0x3a, 0xdc, 0x4d, 0x20,
        0x79, 0xee, 0x5f, 0x3e, 0xd7, 0xcb, 0x39, 0x48
    };

        public static uint[] FK = {
        0xa3b1bac6,
        0x56aa3350,
        0x677d9197,
        0xb27022dc
    };

        public static uint[] CK = {
        0x00070e15,0x1c232a31,0x383f464d,0x545b6269,
        0x70777e85,0x8c939aa1,0xa8afb6bd,0xc4cbd2d9,
        0xe0e7eef5,0xfc030a11,0x181f262d,0x343b4249,
        0x50575e65,0x6c737a81,0x888f969d,0xa4abb2b9,
        0xc0c7ced5,0xdce3eaf1,0xf8ff060d,0x141b2229,
        0x30373e45,0x4c535a61,0x686f767d,0x848b9299,
        0xa0a7aeb5,0xbcc3cad1,0xd8dfe6ed,0xf4fb0209,
        0x10171e25,0x2c333a41,0x484f565d,0x646b7279
    };

        private static byte Sm4Sbox(byte inch)
        {
            int i = inch & 0xFF;
            byte retVal = SboxTable[i];
            return retVal;
        }

        private static long Sm4Lt(long ka)
        {
            byte[] a = new byte[4];
            byte[] b = new byte[4];
            PUT_ULONG_BE(ka, a, 0);
            b[0] = Sm4Sbox(a[0]);
            b[1] = Sm4Sbox(a[1]);
            b[2] = Sm4Sbox(a[2]);
            b[3] = Sm4Sbox(a[3]);
            long bb = GET_ULONG_BE(b, 0);
            long c = bb ^ ROTL(bb, 2) ^ ROTL(bb, 10) ^ ROTL(bb, 18) ^ ROTL(bb, 24);
            return c;
        }

        private static long Sm4F(long x0, long x1, long x2, long x3, long rk)
        {
            return x0 ^ Sm4Lt(x1 ^ x2 ^ x3 ^ rk);
        }

        private static long Sm4CalciRK(long ka)
        {
            byte[] a = new byte[4];
            byte[] b = new byte[4];
            PUT_ULONG_BE(ka, a, 0);
            b[0] = Sm4Sbox(a[0]);
            b[1] = Sm4Sbox(a[1]);
            b[2] = Sm4Sbox(a[2]);
            b[3] = Sm4Sbox(a[3]);
            long bb = GET_ULONG_BE(b, 0);
            long rk = bb ^ ROTL(bb, 13) ^ ROTL(bb, 23);
            return rk;
        }

        public static void Sm4_setkey(long[] SK, byte[] key)
        {
            long[] MK = new long[4];
            long[] k = new long[36];
            int i = 0;
            MK[0] = GET_ULONG_BE(key, 0);
            MK[1] = GET_ULONG_BE(key, 4);
            MK[2] = GET_ULONG_BE(key, 8);
            MK[3] = GET_ULONG_BE(key, 12);
            k[0] = MK[0] ^ (long)FK[0];
            k[1] = MK[1] ^ (long)FK[1];
            k[2] = MK[2] ^ (long)FK[2];
            k[3] = MK[3] ^ (long)FK[3];
            for (; i < 32; i++)
            {
                k[(i + 4)] = (k[i] ^ Sm4CalciRK(k[(i + 1)] ^ k[(i + 2)] ^ k[(i + 3)] ^ (long)CK[i]));
                SK[i] = k[(i + 4)];
            }
        }

        public static void Sm4_one_round(long[] sk, byte[] input, byte[] output)
        {
            int i = 0;
            long[] ulbuf = new long[36];
            ulbuf[0] = GET_ULONG_BE(input, 0);
            ulbuf[1] = GET_ULONG_BE(input, 4);
            ulbuf[2] = GET_ULONG_BE(input, 8);
            ulbuf[3] = GET_ULONG_BE(input, 12);
            while (i < 32)
            {
                ulbuf[(i + 4)] = Sm4F(ulbuf[i], ulbuf[(i + 1)], ulbuf[(i + 2)], ulbuf[(i + 3)], sk[i]);
                i++;
            }
            PUT_ULONG_BE(ulbuf[35], output, 0);
            PUT_ULONG_BE(ulbuf[34], output, 4);
            PUT_ULONG_BE(ulbuf[33], output, 8);
            PUT_ULONG_BE(ulbuf[32], output, 12);
        }

        public static void Sm4_one_round_Span(long[] sk, Span<byte> input, Span<byte> output)
        {
            if (input.Length < 16 || output.Length < 16)
                throw new ArgumentException("Buffer too small");

            long[] ulbuf = new long[36];  // 这个是必需的，但可以优化

            ulbuf[0] = GET_ULONG_BE_SPAN(input, 0);
            ulbuf[1] = GET_ULONG_BE_SPAN(input, 4);
            ulbuf[2] = GET_ULONG_BE_SPAN(input, 8);
            ulbuf[3] = GET_ULONG_BE_SPAN(input, 12);

            for (int i = 0; i < 32; i++)
            {
                ulbuf[i + 4] = Sm4F(ulbuf[i], ulbuf[i + 1], ulbuf[i + 2], ulbuf[i + 3], sk[i]);
            }

            PUT_ULONG_BE_SPAN(ulbuf[35], output, 0);
            PUT_ULONG_BE_SPAN(ulbuf[34], output, 4);
            PUT_ULONG_BE_SPAN(ulbuf[33], output, 8);
            PUT_ULONG_BE_SPAN(ulbuf[32], output, 12);
        }
        private static long GET_ULONG_BE_SPAN(Span<byte> b, int i)
        {
            return (long)(b[i] & 0xff) << 24 |
                   (long)((b[i + 1] & 0xff) << 16) |
                   (long)((b[i + 2] & 0xff) << 8) |
                   (b[i + 3] & 0xff) & 0xffffffffL;
        }
        private static void PUT_ULONG_BE_SPAN(long n, Span<byte> b, int i)
        {
            b[i] = (byte)(n >> 24);
            b[i + 1] = (byte)(n >> 16);
            b[i + 2] = (byte)(n >> 8);
            b[i + 3] = (byte)n;
        }

        private static byte[] padding_encrypt_with_0(byte[] input)
        {
            byte[] ret;
            int p = 16 - input.Length % 16;
            /*if (p == 16)
            {
                p = 0;
            }*/
            ret = new byte[input.Length + p];
            Array.Copy(input, 0, ret, 0, input.Length);
            /*for (int i = 0; i < p; i++)
            {
                ret[input.Length + i] = (byte)0;
            }*/
            return ret;
        }

        private static byte[] padding_decrypt_with_0(byte[] input)
        {
            byte[] ret;
            int p = 0;
            for (int i = 0; i < input.Length; i++)
            {
                int n = input[input.Length - 1 - i];
                if (n == 0)
                {
                    p++;
                }
                else
                {
                    break;
                }
            }
            ret = new byte[input.Length - p];
            Array.Copy(input, 0, ret, 0, input.Length - p);
            return ret;
        }
        public static void Sm4_setkey_enc(SM4_Context ctx, byte[] key)
        {
            //ctx.mode = SM4_ENCRYPT;
            Sm4_setkey(ctx.sk, key);
        }

        public static void Sm4_setkey_dec(SM4_Context ctx, byte[] key)
        {
            //ctx.mode = SM4_DECRYPT;
            Sm4_setkey(ctx.sk, key);
            int i;
            for (i = 0; i < 16; i++)
            {
                SWAP(ctx.sk, i);
            }
        }

        // 新增：线程本地缓存，避免频繁创建数组
        private static readonly ThreadLocal<byte[]> _inBytesCache = new(() => new byte[16]);
        private static readonly ThreadLocal<byte[]> _outBytesCache = new(() => new byte[16]);


        public static byte[] Sm4_encrypt_ecb123(SM4_Context ctx, byte[] input)
        {
            input = padding_encrypt_with_0(input);
            int length = input.Length;
            byte[] bins = new byte[length];
            Array.Copy(input, 0, bins, 0, length);
            byte[] bous = new byte[length];
            for (int i = 0; length > 0; length -= 16, i++)
            {
                byte[] inBytes = new byte[16];
                byte[] outBytes = new byte[16];
                Array.Copy(bins, i * 16, inBytes, 0, length > 16 ? 16 : length);
                Sm4_one_round(ctx.sk, inBytes, outBytes);
                Array.Copy(outBytes, 0, bous, i * 16, length > 16 ? 16 : length);
            }
            return bous;
        }
        public static byte[] Sm4_encrypt_ecb(SM4_Context ctx, byte[] input)
        {
            input = padding_encrypt_with_0(input);
            int length = input.Length;
            byte[] bous = new byte[length];

            // 复用线程本地缓存的数组，避免频繁new
            byte[] inBytes = _inBytesCache.Value!;
            byte[] outBytes = _outBytesCache.Value!;

            for (int i = 0; length > 0; length -= 16, i++)
            {
                int copyLength = length > 16 ? 16 : length;
                // 直接拷贝到缓存数组（减少数组创建）
                Array.Copy(input, i * 16, inBytes, 0, copyLength);

                // 补0（因为input已经padding过，这里copyLength=16，可省略）
                if (copyLength < 16)
                {
                    Array.Clear(inBytes, copyLength, 16 - copyLength);
                }

                Sm4_one_round(ctx.sk, inBytes, outBytes);
                Array.Copy(outBytes, 0, bous, i * 16, copyLength);
            }
            return bous;
        }
        public static byte[] Sm4_encrypt_ecb(long[] sk, byte[] input)
        {
            input = padding_encrypt_with_0(input);
            int length = input.Length;
            byte[] bins = new byte[length];
            Array.Copy(input, 0, bins, 0, length);
            byte[] bous = new byte[length];
            for (int i = 0; length > 0; length -= 16, i++)
            {
                byte[] inBytes = new byte[16];
                byte[] outBytes = new byte[16];
                Array.Copy(bins, i * 16, inBytes, 0, length > 16 ? 16 : length);
                Sm4_one_round(sk, inBytes, outBytes);
                Array.Copy(outBytes, 0, bous, i * 16, length > 16 ? 16 : length);
            }
            return bous;
        }

        public static byte[] Sm4_decrypt_ecb(SM4_Context ctx, byte[] input)
        {
            int length = input.Length;
            byte[] bins = new byte[length];
            Array.Copy(input, 0, bins, 0, length);
            byte[] bous = new byte[length];
            for (int i = 0; length > 0; length -= 16, i++)
            {
                byte[] inBytes = new byte[16];
                byte[] outBytes = new byte[16];
                Array.Copy(bins, i * 16, inBytes, 0, length > 16 ? 16 : length);
                Sm4_one_round(ctx.sk, inBytes, outBytes);
                Array.Copy(outBytes, 0, bous, i * 16, length > 16 ? 16 : length);
            }
            if (bous[bous.Length - 1] == 0)
            {
                bous = padding_decrypt_with_0(bous);
            }
            else
            {
                bous = padding_decrypt_with_missing(bous);
            }
            bous = padding_decrypt_with_0(bous);
            return bous;
        }
        private static byte[] padding_decrypt_with_missing(byte[] input)
        { 
            byte[] ret;
            int p = input[input.Length - 1];
            ret = new byte[input.Length - p];
            Array.Copy(input, 0, ret, 0, input.Length - p);
            return ret;
        }
    }

    public class SM4_Context
    {
        public long[] sk;

        public SM4_Context()
        {
            this.sk = new long[32];
        }
    }
}
