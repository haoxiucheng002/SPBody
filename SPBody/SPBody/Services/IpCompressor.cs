using System.Text;

namespace SPBody.Services
{
    class IpCompressor
    {
        /// <summary>
        /// 压缩IP地址列表
        /// </summary>
        /// <param name="ipListString">IP地址字符串，用逗号分隔</param>
        /// <returns>简写后的IP地址字符串</returns>
        public static string CompressIpList(List<string> ips)
        {
            if (ips.Count == 0)
                return string.Empty;

            // 单个IP地址直接返回
            if (ips.Count == 1)
                return ips[0];

            // 按前三个部分分组（前三个点分十进制）
            var groups = ips.GroupBy(ip =>
            {
                var parts = ip.Split('.');
                return $"{parts[0]}.{parts[1]}.{parts[2]}";
            });

            var resultParts = new List<string>();

            foreach (var group in groups)
            {
                // 获取每个IP的最后一个部分并排序
                var lastParts = group.Select(ip =>
                {
                    var parts = ip.Split('.');
                    return int.Parse(parts[3]);
                })
                    .OrderBy(x => x)
                    .ToList();

                // 简写最后一个部分
                var compressedPart = CompressLastParts(lastParts);

                // 构建结果
                if (string.IsNullOrEmpty(compressedPart))
                    continue;

                resultParts.Add($"{group.Key}.{compressedPart}");
            }

            return string.Join(",", resultParts);
        }

        /// <summary>
        /// 压缩IP地址的最后一部分数字
        /// </summary>
        private static string CompressLastParts(List<int> numbers)
        {
            if (numbers == null || numbers.Count == 0)
                return string.Empty;

            // 单个数字直接返回
            if (numbers.Count == 1)
                return numbers[0].ToString();

            var result = new StringBuilder();
            result.Append("{");

            int start = numbers[0];
            int end = start;
            bool hasContent = false;

            for (int i = 1; i < numbers.Count; i++)
            {
                if (numbers[i] == end + 1)
                {
                    // 连续数字，更新结束位置
                    end = numbers[i];
                }
                else
                {
                    // 不连续，处理前一个范围
                    AppendRange(result, start, end, ref hasContent);
                    start = numbers[i];
                    end = numbers[i];
                }
            }

            // 处理最后一个范围
            AppendRange(result, start, end, ref hasContent);

            result.Append("}");
            return result.ToString();
        }

        /// <summary>
        /// 添加范围到结果字符串
        /// </summary>
        private static void AppendRange(StringBuilder sb, int start, int end, ref bool hasContent)
        {
            if (hasContent)
                sb.Append(",");

            if (end - start >= 2)
            {
                // 连续3个或以上数字，用波浪线
                sb.Append($"{start}~{end}");
            }
            else if (start == end)
            {
                // 单个数字
                sb.Append(start);
            }
            else
            {
                // 两个连续数字，用逗号分隔
                sb.Append($"{start},{end}");
            }

            hasContent = true;
        }

        /// <summary>
        /// 压缩IP地址列表（优化版本，支持复杂情况）
        /// </summary>
        public static string CompressIpListAdvanced(List<string> ips)
        {
            if (ips.Count == 0)
                return string.Empty;

            // 单个IP直接返回
            if (ips.Count == 1)
                return ips[0];

            var groups = new Dictionary<string, List<int>>();

            // 分组处理
            foreach (var ip in ips)
            {
                var parts = ip.Split('.');
                var prefix = $"{parts[0]}.{parts[1]}.{parts[2]}";
                var lastPart = int.Parse(parts[3]);

                if (!groups.ContainsKey(prefix))
                    groups[prefix] = new List<int>();

                groups[prefix].Add(lastPart);
            }

            var result = new List<string>();

            foreach (var group in groups.OrderBy(g => g.Key))
            {
                var lastParts = group.Value.OrderBy(x => x).ToList();
                var compressed = CompressPartsWithRules(lastParts);

                if (!string.IsNullOrEmpty(compressed))
                    result.Add($"{group.Key}.{compressed}");
            }

            return string.Join(",", result);
        }

        /// <summary>
        /// 按照规则压缩数字部分
        /// </summary>
        private static string CompressPartsWithRules(List<int> numbers)
        {
            if (numbers == null || numbers.Count == 0)
                return string.Empty;

            if (numbers.Count == 1)
                return numbers[0].ToString();

            var ranges = new List<string>();
            int start = numbers[0];
            int count = 1;

            for (int i = 1; i < numbers.Count; i++)
            {
                if (numbers[i] == numbers[i - 1] + 1)
                {
                    // 连续数字
                    count++;
                }
                else
                {
                    // 不连续，处理前一段
                    ranges.Add(FormatRange(start, numbers[i - 1], count));
                    start = numbers[i];
                    count = 1;
                }
            }

            // 处理最后一段
            ranges.Add(FormatRange(start, numbers[numbers.Count - 1], count));

            // 如果只有一个范围且不是简写形式，直接返回
            if (ranges.Count == 1 && !ranges[0].Contains("{") && !ranges[0].Contains("~"))
                return ranges[0];

            return $"{{{string.Join(",", ranges)}}}";
        }

        /// <summary>
        /// 格式化范围
        /// </summary>
        private static string FormatRange(int start, int end, int count)
        {
            if (count == 1)
                return start.ToString();
            else if (count == 2)
                return $"{start},{end}";
            else // count >= 3
                return $"{start}~{end}";
        }

        /// <summary>
        /// 验证IP地址格式
        /// </summary>
        private static bool IsValidIp(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip))
                return false;

            var parts = ip.Split('.');
            if (parts.Length != 4)
                return false;

            foreach (var part in parts)
            {
                if (!int.TryParse(part, out int num))
                    return false;

                if (num < 0 || num > 255)
                    return false;
            }

            return true;
        }


    }
}
