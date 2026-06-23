using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace SPBody.Models
{
    /// <summary>
    /// 报告生成请求
    /// </summary>
    public class ReportRequest
    {
        /// <summary>
        /// 计划ID
        /// </summary>
        [DefaultValue("30")]
        public string? PlanId { get; set; }

        /// <summary>
        /// 任务信息列表
        /// </summary>
        [Required(ErrorMessage = "TaskInfo is required")]
        [MinLength(1, ErrorMessage = "At least one task is required")]
        public List<TaskInfo> TaskInfo { get; set; } = [];
    }

    /// <summary>
    /// 任务信息
    /// </summary>
    public class TaskInfo
    {
        /// <summary>
        /// 任务ID
        /// </summary>
        [Required(ErrorMessage = "ReportId is required")]
        [DefaultValue("TASK1770000000000")]
        public string TaskId { get; set; } = string.Empty;

        public string LastVersion { get; set; } = string.Empty;

        public string LastTps { get; set; } = string.Empty;

        /// <summary>
        /// 柜台类型列表
        /// </summary>
        public List<string> CounterType { get; set; } = [];
    }
}
