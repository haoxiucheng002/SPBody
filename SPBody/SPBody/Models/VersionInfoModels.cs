namespace SPBody.Models
{
    public class VersionInfoModels
    {
        public int Id { get; set; }
        public required string Version { get; set; }           // 版本号，如：2.0.0
        public required string ReleaseDate { get; set; }              // 发布日期 (yyyy-MM-dd)
        public required string Description { get; set; }              // 版本描述
        public required List<string> NewFeatures { get; set; }        // 新功能列表
        public required List<string> BugFixes { get; set; }           // 修复问题列表
    }
}
