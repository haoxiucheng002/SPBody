using System.Text;
using static SPBody.Helpers.EntityClass;

namespace SPBody.Helpers
{
    public class BodyFieldReplace
    {
        private static readonly string KhdbbhPattern = "\"khdbbh\":\"";
        public static string BuildHqpjBody(string khbz, string jymm, string khdm, string yybdm)
        {
            StringBuilder sb = new(256);
            //_sb.Clear();
            sb.Append("{\"jymm\":\"").Append(jymm)
               .Append("\",\"khdm\":\"").Append(khdm)
               .Append("\",\"khbz\":\"").Append(khbz)
               .Append("\",\"khbzlx\":\"Z\",\"khdbbh\":\"6.1.0\",\"lhxx\":\"123\",\"mmjmlx\":\"0\",\"sessionid\":\"0\",\"token\":\"0\",\"urlscbz\":\"0\",\"userId\":\"25537095\",\"yybdm\":\"")
               .Append(yybdm).Append("\"}");
            return sb.ToString();
        }
 
        public static string ApiBody(string body, ResponseResult userData)
        {
            // 1. 使用StringBuilder进行高性能替换
            var result = new StringBuilder(body);

            // 2. 替换所有用户字段 - 优先使用_c字段，如果没有则使用非_c字段
            ReplaceField(result, "khbz_c", userData.Khbz_c);
            ReplaceField(result, "khdm_c", userData.Khdm_c);
            ReplaceField(result, "jymm_c", userData.Jymm_c);
            ReplaceField(result, "gddm", userData.Gddm);
            ReplaceField(result, "yybdm", userData.Yybdm);
            ReplaceField(result, "jysdm", userData.Jysdm);
            ReplaceField(result, "yhdm", userData.Yhdm);
            ReplaceField(result, "jypj", userData.Jypj);

            // 3. 特殊字段处理 - 使用快速字符串搜索
            string currentStr = result.ToString();
            // 处理mmjmlx
            if (!currentStr.Contains("\"mmjmlx\":\"1\""))
            {
                // 快速定位并替换
                int idx = currentStr.IndexOf("\"mmjmlx\":\"");
                if (idx >= 0)
                {
                    int endIdx = currentStr.IndexOf('"', idx + 11);
                    result.Remove(idx, endIdx - idx + 1);
                    result.Insert(idx, "\"mmjmlx\":\"1\"");
                }
                else
                {
                    // 插入字段
                    int insertIdx = currentStr.LastIndexOf('}') - 1;
                    result.Insert(insertIdx, ",\"mmjmlx\":\"1\"");
                }
            }

            // 处理khdbbh
            currentStr = result.ToString();
            int khdbbhIdx = currentStr.AsSpan().IndexOf(KhdbbhPattern.AsSpan());
            if (khdbbhIdx >= 0)
            {
                int startValIdx = khdbbhIdx + 10;
                int endIdx = currentStr.IndexOf('"', startValIdx);

                if (!IsVersionGreaterOrEqual(currentStr[startValIdx..endIdx], "6.2.0"))
                {
                    int length = endIdx - khdbbhIdx + 1;
                    result.Remove(khdbbhIdx, length);
                    result.Insert(khdbbhIdx, "\"khdbbh\":\"9.2.0\"");
                }
            }
            else
            {
                int insertIdx = currentStr.LastIndexOf('}') - 1;
                result.Insert(insertIdx, ",\"khdbbh\":\"9.2.0\"");
            }

            return result.ToString();
        }

        private static void ReplaceField(StringBuilder sb, string fieldName, string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                sb.Replace("{" + fieldName + "_c}", value);
                sb.Replace("{" + fieldName + "}", value);
            }
        }

        private static bool IsVersionGreaterOrEqual(string v1, string v2)
        {
            var parts1 = v1.Split('.');
            var parts2 = v2.Split('.');

            for (int i = 0; i < Math.Max(parts1.Length, parts2.Length); i++)
            {
                int p1 = i < parts1.Length ? int.Parse(parts1[i]) : 0;
                int p2 = i < parts2.Length ? int.Parse(parts2[i]) : 0;

                if (p1 > p2) return true;
                if (p1 < p2) return false;
            }
            return true;
        }
    }
}
