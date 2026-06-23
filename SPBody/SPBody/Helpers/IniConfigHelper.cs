using System.Collections.Concurrent;
using System.Text;

namespace SPBody.Helpers
{
    /// <summary>
    /// INI 配置文件读取助手（静态类，支持多文件）
    /// </summary>
    public static class IniConfigHelper
    {
        // 缓存已加载的配置，避免重复加载
        private static readonly ConcurrentDictionary<string, IConfigurationRoot> _configCache = new();

        /// <summary>
        /// 获取或加载配置
        /// </summary>
        private static IConfigurationRoot GetOrLoadConfiguration(string iniFilePath)
        {
            return _configCache.GetOrAdd(iniFilePath, path =>
            {
                var builder = new ConfigurationBuilder()
                    .AddIniFile(path, optional: false, reloadOnChange: true);
                return builder.Build();
            });
        }

        /// <summary>
        /// 重新加载指定配置文件
        /// </summary>
        public static void Reload(string iniFilePath)
        {
            if (_configCache.TryRemove(iniFilePath, out var oldConfig))
            {
                if (oldConfig is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
            // 下次访问时会重新加载
        }

        /// <summary>
        /// 获取字符串值
        /// </summary>
        public static string GetValue(string iniFilePath, string section, string key, string defaultValue = "")
        {
            var config = GetOrLoadConfiguration(iniFilePath);
            var value = config[$"{section}:{key}"];
            var ddd = string.IsNullOrEmpty(value) ? defaultValue : value;
            return string.IsNullOrEmpty(value) ? defaultValue : value;
        }

        /// <summary>
        /// 获取整数值
        /// </summary>
        public static int GetInt(string iniFilePath, string section, string key, int defaultValue = 0)
        {
            if (int.TryParse(GetValue(iniFilePath, section, key), out var result))
                return result;
            return defaultValue;
        }

        /// <summary>
        /// 获取布尔值
        /// </summary>
        public static bool GetBool(string iniFilePath, string section, string key, bool defaultValue = false)
        {
            var value = GetValue(iniFilePath, section, key);
            if (string.IsNullOrEmpty(value))
                return defaultValue;

            return value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("1") ||
                   value.Equals("on", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 获取浮点数值
        /// </summary>
        public static double GetDouble(string iniFilePath, string section, string key, double defaultValue = 0)
        {
            if (double.TryParse(GetValue(iniFilePath, section, key), out var result))
                return result;
            return defaultValue;
        }

        /// <summary>
        /// 检查配置节是否存在
        /// </summary>
        public static bool HasSection(string iniFilePath, string section)
        {
            var config = GetOrLoadConfiguration(iniFilePath);
            var children = config.GetSection(section).GetChildren();
            return children?.Any() == true;
        }

        /// <summary>
        /// 检查键是否存在
        /// </summary>
        public static bool HasKey(string iniFilePath, string section, string key)
        {
            var config = GetOrLoadConfiguration(iniFilePath);
            var value = config[$"{section}:{key}"];
            return !string.IsNullOrEmpty(value);
        }

        /// <summary>
        /// 获取所有配置节
        /// </summary>
        public static IEnumerable<string> GetSections(string iniFilePath)
        {
            var config = GetOrLoadConfiguration(iniFilePath);
            return config.GetChildren().Select(c => c.Key);
        }

        /// <summary>
        /// 清除所有缓存的配置
        /// </summary>
        public static void ClearCache()
        {
            foreach (var config in _configCache.Values)
            {
                if (config is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
            _configCache.Clear();
        }


        /// <summary>
        /// 设置键值对（如果存在则更新，不存在则添加）
        /// </summary>
        public static void SetValue(string iniFilePath, string section, string key, string value)
        {
            var lines = File.Exists(iniFilePath)
                ? File.ReadAllLines(iniFilePath, Encoding.UTF8).ToList()
                : [];

            bool sectionFound = false;
            bool keyFound = false;
            int currentIndex = 0;

            // 遍历查找目标 section 和 key
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i].Trim();

                // 找到目标 section
                if (line.Equals($"[{section}]", StringComparison.OrdinalIgnoreCase))
                {
                    sectionFound = true;
                    currentIndex = i + 1;

                    // 在当前 section 中查找 key
                    for (int j = currentIndex; j < lines.Count; j++)
                    {
                        var nextLine = lines[j].Trim();

                        // 遇到下一个 section 则停止
                        if (nextLine.StartsWith("[") && nextLine.EndsWith("]"))
                            break;

                        // 检查是否为注释或空行
                        if (nextLine.StartsWith(";") || nextLine.StartsWith("#") || string.IsNullOrEmpty(nextLine))
                            continue;

                        // 查找目标 key
                        var equalIndex = nextLine.IndexOf('=');
                        if (equalIndex > 0)
                        {
                            var existingKey = nextLine[..equalIndex].Trim();
                            if (existingKey.Equals(key, StringComparison.OrdinalIgnoreCase))
                            {
                                // 更新已存在的 key
                                lines[j] = $"{key}={value}";
                                keyFound = true;
                                break;
                            }
                        }
                    }
                    break;
                }
            }

            // 如果 section 存在但 key 不存在，添加新 key
            if (sectionFound && !keyFound)
            {
                // 找到 section 的结束位置
                int insertIndex = currentIndex;
                while (insertIndex < lines.Count)
                {
                    var line = lines[insertIndex].Trim();
                    if (line.StartsWith("[") && line.EndsWith("]"))
                        break;
                    insertIndex++;
                }
                lines.Insert(insertIndex, $"{key}={value}");
            }
            // 如果 section 不存在，添加整个 section
            else if (!sectionFound)
            {
                if (lines.Count > 0 && !string.IsNullOrEmpty(lines.Last()))
                    lines.Add(string.Empty);
                lines.Add($"[{section}]");
                lines.Add($"{key}={value}");
            }

            // 写入文件
            File.WriteAllLines(iniFilePath, lines, Encoding.UTF8);

            // 重新加载配置
            Reload(iniFilePath);
        }
    }
}