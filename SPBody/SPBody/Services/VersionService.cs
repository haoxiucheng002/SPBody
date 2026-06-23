// Services/VersionService.cs
using SPBody.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SPBody.Services
{
    public class VersionService
    {
        // 硬编码的版本数据
        private static readonly List<VersionInfoModels> _versions =
        [
            /*
             * ✨新功能
             * 🚀性能提升
             * 🎨界面优化
             * 💡 新特性
             * 🗑️删除
             * 🔧优化
             * 🔨修复
             */ 

            //new() {
            //    Id = 3,
            //    VersionNumber = "2.0.0.0",
            //    ReleaseDate = "2024-02-01",
            //    Description = "重大更新：全新界面，性能优化",
            //    NewFeatures = new List<string>
            //    {
            //        "✨ 全新现代化界面设计",
            //        "🚀 性能提升50%，扫描速度大幅提升",
            //        "🎨 支持多主题切换（亮色/暗色）",
            //        "📁 新增批量文件处理功能"
            //    },
            //    BugFixes = new List<string>
            //    {
            //        "🔧 修复内存泄漏问题",
            //        "🔧 修复大文件扫描时崩溃的问题",
            //        "🔧 修复配置文件保存失败的问题"
            //    }
            //},
            new ()
            {
                Id = 3,
                Version = "1.2.2.1",
                ReleaseDate = "2026-06-09",
                Description = "功能完善与缺陷修复",
                NewFeatures =
                [
                    "✨ 新增：InfluxDb查询相关接口",
                    "✨ 新增：流量回放功能",
                    "✨ 新增：普米监控相关接口",
                ],
                BugFixes =
                [
                    "🔨 修复：测试报告内容完善，与图片格式异常问题"
                ]
            },
            new ()
            {
                Id = 2,
                Version = "1.2.2.0",
                ReleaseDate = "2026-05-15",
                Description = "功能优化和问题修复 Debug",
                NewFeatures =
                [
                    "✨ 新增文件过滤功能",
                    "✨ 支持导出扫描结果"
                ],
                BugFixes =
                [
                    "✨ 修复某些配置文件无法读取的问题",
                    "🔨 修复界面卡顿问题"
                ]
            },
            new ()
            {
                Id = 1,
                Version = "1.0.0.0",
                ReleaseDate = "2026-03-04",
                Description = "初始版本发布",
                NewFeatures =
                [
                    "✨ 新增：包体加密接口",
                    "✨ 新增：包体加密状态查询接口",
                    "✨ 新增：用例文件信息查询接口",
                    "✨ 新增：下载参数化文件接口",
                    "✨ 新增：获取版本信息接口"
                ],
                BugFixes = []
            }
        ];

        /// <summary>
        /// 获取所有版本（按版本号降序排列）
        /// </summary>
        public List<VersionInfoModels> GetAllVersions()
        {
            return [.. _versions.OrderByDescending(v => v.Version)];
        }

        /// <summary>
        /// 根据ID获取版本信息
        /// </summary>
        public VersionInfoModels? GetVersionById(int id)
        {
            return _versions.FirstOrDefault(v => v.Id == id);
        }

        /// <summary>
        /// 根据版本号获取版本信息
        /// </summary>
        public VersionInfoModels? GetVersionByNumber(string version)
        {
            return _versions.FirstOrDefault(v => v.Version == version);
        }

        
    }
}