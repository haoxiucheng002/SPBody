using SPBody.Helpers;

namespace SPBody.Services
{
    public class LocalMonitor
    {

        public static async Task<string> GetMonitorInfoAsync(CancellationToken cancellationToken = default)
        {
            var monitorInfo = string.Empty;
            bool IsLinux = Tools.IsLinuxEnvironment();
            if (IsLinux)
            {
                var cpuUsage = await GetCpuUsageAsync(cancellationToken);
                var net = await GetCurrentBandwidthAsync(cancellationToken: cancellationToken);
                var netU = net.UploadSpeedFormatted;
                var netD = net.DownloadSpeedFormatted;
                monitorInfo = $"CPU:{cpuUsage} ↑{netU} ↓{netD}";
            }
            return monitorInfo;
        }

        #region CPU使用率
        /// <summary>
        /// 获取CPU使用率（百分比）
        /// </summary>
        public static async Task<string> GetCpuUsageAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                // 第一次读取
                var cpuStats1 = await ReadCpuStatAsync(cancellationToken);
                await Task.Delay(1000, cancellationToken); // 间隔1秒
                                                           // 第二次读取
                var cpuStats2 = await ReadCpuStatAsync(cancellationToken);

                // 计算差值
                var totalDiff = cpuStats2.Total - cpuStats1.Total;
                var idleDiff = cpuStats2.Idle - cpuStats1.Idle;

                if (totalDiff == 0) return "0%";

                // CPU使用率 = (总时间 - 空闲时间) / 总时间 * 100
                double cpuUsage = (totalDiff - idleDiff) * 100.0 / totalDiff;

                return $"{Math.Round(cpuUsage, 0)}%";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取CPU使用率失败: {ex.Message}");
                return "0%";
            }
        }

        private class CpuStat
        {
            public long User { get; set; }
            public long Nice { get; set; }
            public long System { get; set; }
            public long Idle { get; set; }
            public long Iowait { get; set; }
            public long Irq { get; set; }
            public long Softirq { get; set; }
            public long Steal { get; set; }
            public long Guest { get; set; }
            public long GuestNice { get; set; }

            public long Total => User + Nice + System + Idle + Iowait + Irq + Softirq + Steal + Guest + GuestNice;
        }

        private static async Task<CpuStat> ReadCpuStatAsync(CancellationToken cancellationToken)
        {
            var lines = await File.ReadAllLinesAsync("/proc/stat", cancellationToken);
            var cpuLine = lines.FirstOrDefault(l => l.StartsWith("cpu "));

            if (string.IsNullOrEmpty(cpuLine))
                throw new InvalidOperationException("无法读取CPU统计信息");

            var parts = cpuLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            return new CpuStat
            {
                User = long.Parse(parts[1]),
                Nice = long.Parse(parts[2]),
                System = long.Parse(parts[3]),
                Idle = long.Parse(parts[4]),
                Iowait = parts.Length > 5 ? long.Parse(parts[5]) : 0,
                Irq = parts.Length > 6 ? long.Parse(parts[6]) : 0,
                Softirq = parts.Length > 7 ? long.Parse(parts[7]) : 0,
                Steal = parts.Length > 8 ? long.Parse(parts[8]) : 0,
                Guest = parts.Length > 9 ? long.Parse(parts[9]) : 0,
                GuestNice = parts.Length > 10 ? long.Parse(parts[10]) : 0
            };
        }
        #endregion

        #region 网络使用率
        public static async Task<BandwidthResult> GetCurrentBandwidthAsync(int intervalSeconds = 2,string? interfaceName = null,CancellationToken cancellationToken = default)
        {
            try
            {
                // 第一次读取
                var stats1 = await ReadNetworkStatsAsync(cancellationToken);
                await Task.Delay(intervalSeconds * 1000, cancellationToken);
                // 第二次读取
                var stats2 = await ReadNetworkStatsAsync(cancellationToken);

                long totalRx1 = 0, totalTx1 = 0;
                long totalRx2 = 0, totalTx2 = 0;

                foreach (var kv in stats2)
                {
                    // 如果指定了网卡，只统计该网卡
                    if (!string.IsNullOrEmpty(interfaceName) && kv.Key != interfaceName)
                        continue;

                    if (stats1.TryGetValue(kv.Key, out var stat1))
                    {
                        totalRx1 += stat1.receiveBytes;
                        totalTx1 += stat1.transmitBytes;
                    }

                    totalRx2 += kv.Value.receiveBytes;
                    totalTx2 += kv.Value.transmitBytes;
                }

                return new BandwidthResult
                {
                    DownloadSpeed = (totalRx2 - totalRx1) / (double)intervalSeconds,
                    UploadSpeed = (totalTx2 - totalTx1) / (double)intervalSeconds
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取网络带宽失败: {ex.Message}");
                return new BandwidthResult();
            }
        }

        private static async Task<Dictionary<string, (long receiveBytes, long transmitBytes)>> ReadNetworkStatsAsync(CancellationToken cancellationToken)
        {
            var result = new Dictionary<string, (long, long)>();
            var lines = await File.ReadAllLinesAsync("/proc/net/dev", cancellationToken);

            foreach (var line in lines.Skip(2))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                var parts = line.Split(':', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2) continue;

                var interfaceName = parts[0].Trim();
                var values = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);

                if (values.Length >= 9)
                {
                    result[interfaceName] = (
                        long.Parse(values[0]),   // 接收字节
                        long.Parse(values[8])    // 发送字节
                    );
                }
            }

            return result;
        }

        public class BandwidthResult
        {
            /// <summary>下行速度（字节/秒）</summary>
            public double DownloadSpeed { get; set; }

            /// <summary>上行速度（字节/秒）</summary>
            public double UploadSpeed { get; set; }

            /// <summary>格式化的下行速度（bit/s）</summary>
            public string DownloadSpeedFormatted => FormatSpeed(DownloadSpeed * 8);

            /// <summary>格式化的上行速度（bit/s）</summary>
            public string UploadSpeedFormatted => FormatSpeed(UploadSpeed * 8);

            private string FormatSpeed(double bitsPerSecond)
            {
                if (bitsPerSecond >= 1000 * 1000 * 1000)
                    return $"{bitsPerSecond / (1000 * 1000 * 1000):F2}Gb/s";
                if (bitsPerSecond >= 1000 * 1000)
                    return $"{bitsPerSecond / (1000 * 1000):F2}Mb/s";
                if (bitsPerSecond >= 1000)
                    return $"{bitsPerSecond / 1000:F2}Kb/s";
                return $"{bitsPerSecond:F0}b/s";
            }
        }
        #endregion
    }

}
