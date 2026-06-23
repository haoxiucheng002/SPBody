using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace SPBody.Models
{
    public class GetPromDataRequest
    {

        [Required(ErrorMessage = "IP不能为空")]
        [DefaultValue("localhost")]
        public required string MonitorIp { get; set; }
        
        [Required(ErrorMessage = "开始时间不能为空")]
        [RegularExpression(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}$",
        ErrorMessage = "时间格式必须为 yyyy-MM-dd HH:mm:ss")]
        [DefaultValue("2026-03-26 17:15:53")]
        public required string StartTime { get; set; }
        
        [Required(ErrorMessage = "结束时间不能为空")]
        //[RegularExpression(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}$",
        //ErrorMessage = "时间格式必须为 yyyy-MM-dd HH:mm:ss")]
        [DefaultValue("2026-03-26 17:20:53")]
        public required string EndTime { get; set; }

        // 验证时间是否有效
        public bool IsValidTime()
        {
            bool isValidS = DateTime.TryParseExact(StartTime, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
            // 结束时间验证：允许 "now" 或标准时间格式
            bool isValidE = EndTime == "now" || DateTime.TryParseExact(EndTime, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
            return isValidS && isValidE;
        }
    }

    public class GetCounterDataRequest
    {
        [Required(ErrorMessage = "柜台类型不能为空")]
        [RegularExpression("^(jd1|jd2|jd3|jd4|jd5|rzrq)$", ErrorMessage = "柜台类型只能为 jd1|jd2|jd3|jd4|jd5|rzrq")]
        [DefaultValue("jd1")]
        public required string CounterType { get; set; }

        [Required(ErrorMessage = "开始时间不能为空")]
        [RegularExpression(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}$",
        ErrorMessage = "时间格式必须为 yyyy-MM-dd HH:mm:ss")]
        [DefaultValue("2026-04-30 10:15:53")]
        public required string StartTime { get; set; }

        [Required(ErrorMessage = "结束时间不能为空")]
        //[RegularExpression(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}$",
        //ErrorMessage = "时间格式必须为 yyyy-MM-dd HH:mm:ss")]
        [DefaultValue("2026-04-30 10:20:53")]
        public required string EndTime { get; set; }

        // 验证时间是否有效
        public bool IsValidTime()
        {
            bool isValidS = DateTime.TryParseExact(StartTime, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
            // 结束时间验证：允许 "now" 或标准时间格式
            bool isValidE = EndTime == "now" || DateTime.TryParseExact(EndTime, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
            return isValidS && isValidE;
        }
    }
}
