using Serilog;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SPBody.Controllers;
using SPBody.Services;
using System.Reflection;
using System.Runtime.InteropServices;
using static SPBody.Helpers.EntityClass;
using ILogger = Serilog.ILogger;
using ImageSharpColor = SixLabors.ImageSharp.Color;

namespace SPBody.Helpers
{
    public class TableImagesService
    {

        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();

        #region AGG 图
        public static bool GenAggImage(List<InfluxService.InfluxAggData> aggRows, string imageName)
        {
            try
            {
                var ms = GenAggImageStream(aggRows);
                if (ms == null)
                {
                    _logger.Error("生成Agg图表失败");
                    return false;
                }
                var image = SixLabors.ImageSharp.Image.Load(ms);
                string imagesPath = Path.Combine(ConfigInfo.ImagesPath(), imageName);
                image.Save(imagesPath);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "生成表格图片失败");
                return false;
            }
        }
        //public static Stream GenAggImageStream(List<string[]> rows, int width = 1200, string title = "")
        //{
        //    try
        //    {
        //        string[] headers =
        //        [
        //            "Label", 
        //            "# Samples", 
        //            "Average", 
        //            "Median", 
        //            "90% Line",
        //            "95% Line", 
        //            "99% Line", 
        //            "Min)", 
        //            "Maximum)",
        //            "Error %", 
        //            "Throughput", 
        //            "Received KB/sec", 
        //            "Sent KB/sec"
        //        ];
        //
        //        // 配置参数
        //        const int padding = 1;
        //        int titleHeight = string.IsNullOrEmpty(title) ? 0 : 50;
        //        const int headerHeight = 25;
        //        const int rowHeight = 20;
        //        const int cellPadding = 10;
        //
        //        // 计算列宽
        //        int[] columnWidths = CalculateColumnWidths(headers, rows, cellPadding);
        //        int totalWidth = Math.Max(width, columnWidths.Count() + padding * 2);
        //        int totalHeight = padding * 2 + titleHeight + headerHeight + rows.Count * rowHeight;
        //
        //        // 创建图像
        //        using var image = new SixLabors.ImageSharp.Image<Rgba32>(totalWidth, totalHeight);
        //
        //        // 加载字体
        //        var fonts = LoadFonts();
        //
        //        // 绘制表格
        //        image.Mutate(ctx =>
        //        {
        //            // 设置白色背景
        //            //ctx.Fill(ImageSharpColor.White);
        //            ctx.BackgroundColor(ImageSharpColor.White);
        //
        //
        //            int startX = padding;
        //            int startY = padding;
        //
        //            // 绘制标题
        //            if (!string.IsNullOrEmpty(title))
        //            {
        //                DrawTitle(ctx, title, startX, startY, totalWidth - padding * 2, titleHeight, fonts.TitleFont);
        //                startY += titleHeight;
        //            }
        //
        //            // 绘制表头
        //            DrawHeader(ctx, headers, columnWidths, startX, startY, headerHeight, fonts.HeaderFont);
        //            startY += headerHeight;
        //
        //            // 绘制数据行
        //            for (int i = 0; i < rows.Count; i++)
        //            {
        //                DrawRow(ctx, rows[i], columnWidths, startX, startY + i * rowHeight, rowHeight,
        //                    i % 2 == 1, fonts.ContentFont);
        //            }
        //
        //            // 绘制表格边框
        //            DrawTableBorders(ctx, startX, padding + titleHeight, totalWidth - padding,
        //                totalHeight - padding, columnWidths, headerHeight, rowHeight, rows.Count);
        //        });
        //        // 保存到内存流
        //        var ms = new MemoryStream();
        //        image.Save(ms, new SixLabors.ImageSharp.Formats.Png.PngEncoder());
        //        ms.Position = 0;
        //        return ms;
        //    }
        //    catch (Exception ex)
        //    {
        //        return null;
        //    }
        //}
        public static Stream? GenAggImageStream(List<InfluxService.InfluxAggData> reports, int width = 1100, string title = "")
        {
            try
            {
                if (reports == null || reports.Count == 0)
                    return null;

                // 定义表头（匹配 PerformanceReport 的属性）
                string[] headers =
                [
                    "Label",
                    "# Samples",
                    "Average",
                    "Median",
                    "90% Line",
                    "95% Line",
                    "99% Line",
                    "Min",
                    "Maximum",
                    "Error %",
                    "Throughput",
                    "Received KB/sec",
                    "Sent KB/sec"
                ];

                // 配置参数
                const int padding = 1;
                int titleHeight = string.IsNullOrEmpty(title) ? 0 : 50;
                const int headerHeight = 25;
                const int rowHeight = 20;
                const int cellPadding = 10;

                // 从实体类中提取数据行
                var rows = reports.Select(r => new[]
                {
                    r.Label,
                    r.Samples.ToString(),
                    r.Average.ToString(),
                    r.Median.ToString(),
                    r.Percent90Line.ToString(),
                    r.Percent95Line.ToString(),
                    r.Percent99Line.ToString(),
                    r.Min.ToString(),
                    r.Maximum.ToString(),
                    r.ErrorPercent,
                    r.Throughput.ToString("F0"),
                    r.ReceivedKBPerSec.ToString("F0"),
                    r.SentKBPerSec.ToString("F0")
                }).ToList();

                // 计算列宽
                int[] columnWidths = CalculateColumnWidths(headers, rows, cellPadding);
                int totalWidth = Math.Max(width, columnWidths.Sum() + padding * 2);
                int totalHeight = padding * 2 + titleHeight + headerHeight + rows.Count * rowHeight + padding;

                // 创建图像
                using var image = new SixLabors.ImageSharp.Image<Rgba32>(totalWidth, totalHeight);

                // 加载字体
                var (TitleFont, HeaderFont, ContentFont) = LoadFonts();

                // 绘制表格
                image.Mutate(ctx =>
                {
                    // 设置白色背景
                    ctx.BackgroundColor(ImageSharpColor.White);

                    int startX = padding;
                    int startY = padding;

                    // 绘制标题
                    if (!string.IsNullOrEmpty(title))
                    {
                        DrawTitle(ctx, title, startX, startY, totalWidth - padding * 2, titleHeight, TitleFont!);
                        startY += titleHeight;
                    }

                    // 绘制表头
                    DrawHeader(ctx, headers, columnWidths, startX, startY, headerHeight, HeaderFont!);
                    startY += headerHeight;

                    // 绘制数据行
                    for (int i = 0; i < rows.Count; i++)
                    {
                        DrawRow(ctx, rows[i], columnWidths, startX, startY + i * rowHeight, rowHeight,i % 2 == 1, ContentFont!);
                    }

                    // 绘制表格边框
                    DrawTableBorders(ctx, startX, padding + titleHeight, totalWidth - padding,
                        totalHeight - padding, columnWidths, headerHeight, rowHeight, rows.Count);
                });

                // 保存到内存流
                var ms = new MemoryStream();
                image.Save(ms, new SixLabors.ImageSharp.Formats.Png.PngEncoder());
                ms.Position = 0;
                return ms;
            }
            catch (Exception ex)
            {
                // 记录日志
                Console.WriteLine($"生成聚合报告图片失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 异步生成表格图片
        /// </summary>
        //public async Task<SixLabors.ImageSharp.Image> GenerateTableImageAsync(
        //    List<JsonHelper.AggImagesStream> aggRows,
        //    int width = 1200,
        //    string title = "")
        //{
        //    return await Task.StartAsync(() => GenAggImage(aggRows, width, title));
        //}

        /// <summary>
        /// 计算列宽
        /// </summary>
        private static int[] CalculateColumnWidths(string[] headers, List<string[]> rows, int cellPadding)
        {
            int[] widths = new int[headers.Length];

            for (int i = 0; i < headers.Length; i++)
            {
                // 估算文本宽度（每个字符约8像素，可以更精确计算）
                int maxWidth = headers[i].Length * 8;

                foreach (var row in rows)
                {
                    if (i < row.Length && !string.IsNullOrEmpty(row[i]))
                    {
                        maxWidth = Math.Max(maxWidth, row[i].Length * 8);
                    }
                }

                widths[i] = maxWidth + cellPadding * 2;
            }

            return widths;
        }

        /// <summary>
        /// 绘制标题
        /// </summary>
        private static void DrawTitle(IImageProcessingContext ctx, string title, int x, int y, int width, int height, Font font)
        {
            var rect = new Rectangle(x, y, width, height);

            // 绘制标题背景
            //ctx.Fill(ImageSharpColor.LightBlue, rect);
            ctx.BackgroundColor(ImageSharpColor.LightBlue, rect);

            // 绘制标题文字（居中）
            var textOptions = new RichTextOptions(font)
            {
                Origin = new PointF(x + width / 2, y + height / 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            ctx.DrawText(textOptions, title, ImageSharpColor.DarkBlue);

            // 绘制标题下边框
            ctx.DrawLine(ImageSharpColor.DarkGray, 2, new PointF(x, y + height), new PointF(x + width, y + height));
        }

        /// <summary>
        /// 绘制表头
        /// </summary>
        private static void DrawHeader(IImageProcessingContext ctx, string[] headers, int[] columnWidths,
            int startX, int startY, int height, Font font)
        {
            int currentX = startX;

            for (int i = 0; i < headers.Length; i++)
            {
                var rect = new Rectangle(currentX, startY, columnWidths[i], height);

                // 绘制表头背景
                ctx.Fill(ImageSharpColor.LightGray, rect);

                // 绘制表头文字（居中）
                var textOptions = new RichTextOptions(font)
                {
                    Origin = new PointF(currentX + columnWidths[i] / 2, startY + height / 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                ctx.DrawText(textOptions, headers[i], ImageSharpColor.Black);

                currentX += columnWidths[i];
            }
        }

        /// <summary>
        /// 绘制数据行
        /// </summary>
        private static void DrawRow(IImageProcessingContext ctx, string[] rowData, int[] columnWidths,
            int startX, int startY, int height, bool isAlternateRow, Font font)
        {
            int currentX = startX;

            for (int i = 0; i < columnWidths.Length; i++)
            {
                var rect = new Rectangle(currentX, startY, columnWidths[i], height);

                // 交替行背景色
                if (isAlternateRow)
                {
                    ctx.Fill(ImageSharpColor.LightGray.WithAlpha(0.3f), rect);
                }

                // 获取单元格内容
                string cellText = i < rowData.Length ? rowData[i] : "";

                // 绘制文字（左对齐，垂直居中）
                var textOptions = new RichTextOptions(font)
                {
                    Origin = new PointF(currentX + 8, startY + height / 2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center
                };

                ctx.DrawText(textOptions, cellText, ImageSharpColor.Black);

                currentX += columnWidths[i];
            }
        }

        /// <summary>
        /// 绘制表格边框
        /// </summary>
        private static void DrawTableBorders(IImageProcessingContext ctx, int startX, int startY, int endX, int endY,
            int[] columnWidths, int headerHeight, int rowHeight, int rowCount)
        {
            int currentX = startX;
            int tableWidth = endX - startX;
            int tableHeight = endY - startY;

            // 绘制外边框（使用 Fill 确保边框完整）
            ctx.Fill(ImageSharpColor.DarkGray, new Rectangle(startX, startY, tableWidth, 1)); // 上
            ctx.Fill(ImageSharpColor.DarkGray, new Rectangle(startX, endY - 1, tableWidth, 1)); // 下
            ctx.Fill(ImageSharpColor.DarkGray, new Rectangle(startX, startY, 1, tableHeight)); // 左
            ctx.Fill(ImageSharpColor.DarkGray, new Rectangle(endX - 1, startY, 1, tableHeight)); // 右

            // 绘制垂直内边框（列分隔线）
            currentX = startX;
            for (int i = 0; i < columnWidths.Length - 1; i++)
            {
                currentX += columnWidths[i];
                ctx.Fill(ImageSharpColor.DarkGray, new Rectangle(currentX, startY, 1, tableHeight));
            }

            // 绘制水平内边框（行分隔线）
            // 表头下边框（加粗）
            ctx.Fill(ImageSharpColor.DarkGray, new Rectangle(startX, startY + headerHeight - 1, tableWidth, 2));

            // 数据行之间的分隔线
            for (int i = 1; i <= rowCount; i++)
            {
                int lineY = startY + headerHeight + i * rowHeight;
                ctx.Fill(ImageSharpColor.DarkGray, new Rectangle(startX, lineY - 1, tableWidth, 1));
            }
        }
        #endregion
        #region 字体
        /// 优先从嵌入资源加载字体
        public static (Font? TitleFont, Font? HeaderFont, Font? ContentFont) LoadFonts()
        {
            // 1. 优先从嵌入资源加载字体（最可靠）
            var (title, header, content) = LoadFontsFromEmbedded();
            if (title != null)
            {
                return (title, header, content);
            }

            // 2. 备选：从系统字体目录加载（支持跨平台）
            var (sysTitle, sysHeader, sysContent) = LoadFontsFromSystem();
            if (sysTitle != null)
            {
                return (sysTitle, sysHeader, sysContent);
            }

            // 3. 最终降级：返回 null，让调用方处理（不抛异常）
            _logger?.Warning("所有字体加载方案都失败，图表将使用默认字体，中文可能显示异常");
            return (null, null, null);
        }
        /// 从嵌入的资源加载字体（推荐方式）
        private static (Font? TitleFont, Font? HeaderFont, Font? ContentFont) LoadFontsFromEmbedded()
        {
            try
            {
                var fontCollection = new FontCollection();
                var assembly = Assembly.GetExecutingAssembly();


                var allResources = assembly.GetManifestResourceNames();
                foreach (var resource in allResources)
                {
                    Console.WriteLine(resource);
                }
                // 获取所有嵌入资源名称（用于调试）
                // var allResources = assembly.GetManifestResourceNames();
                // _logger?.Debug($"可用资源: {string.Join(", ", allResources)}");

                // 注意：替换 "YourProjectName" 为你的项目默认命名空间
                // 资源名称格式：{项目默认命名空间}.{文件夹名}.{文件名}
                //string boldFontName = "SPBody.Fonts.NotoSansCJKsc-Bold.otf";
                string regularFontName = "SPBody.Fonts.NotoSansCJKsc-Regular.otf";

                // 加载常规字体
                using var fontStream = assembly.GetManifestResourceStream(regularFontName);
                if (fontStream == null)
                {
                    _logger?.Warning($"未找到嵌入字体资源: {regularFontName}");
                    return (null, null, null);
                }

                var family = fontCollection.Add(fontStream);

                // 创建不同大小的字体
                Font titleFont = family.CreateFont(18, FontStyle.Bold);
                Font headerFont = family.CreateFont(14, FontStyle.Bold);
                Font contentFont = family.CreateFont(12, FontStyle.Regular);

                _logger?.Information($"成功从嵌入资源加载字体: Noto Sans SC");
                return (titleFont, headerFont, contentFont);
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "从嵌入资源加载字体失败");
                return (null, null, null);
            }
        }
        /// 从操作系统字体目录加载字体（跨平台备选方案）
        private static (Font? TitleFont, Font? HeaderFont, Font? ContentFont) LoadFontsFromSystem()
        {
            try
            {
                var fontCollection = new FontCollection();

                // 根据操作系统选择字体路径
                string[] fontPaths;

                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    fontPaths =
                    [
                @"C:\Windows\Fonts\msyh.ttc",      // 微软雅黑
                @"C:\Windows\Fonts\simhei.ttf",    // 黑体
                @"C:\Windows\Fonts\SimSun.ttc"     // 宋体
            ];
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    fontPaths =
                    [
                "/usr/share/fonts/truetype/noto/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf"
            ];
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    fontPaths =
                    [
                "/System/Library/Fonts/PingFang.ttc",
                "/Library/Fonts/Arial Unicode.ttf"
            ];
                }
                else
                {
                    return (null, null, null);
                }

                foreach (var fontPath in fontPaths)
                {
                    if (File.Exists(fontPath))
                    {
                        try
                        {
                            var family = fontCollection.Add(fontPath);
                            _logger?.Information($"成功加载系统字体: {fontPath}");
                            return (
                                family.CreateFont(18, FontStyle.Bold),
                                family.CreateFont(14, FontStyle.Bold),
                                family.CreateFont(12, FontStyle.Regular)
                            );
                        }
                        catch (Exception ex)
                        {
                            _logger?.Warning($"加载字体 {fontPath} 失败: {ex.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "从系统加载字体失败");
            }

            return (null, null, null);
        }
        #endregion
    }
}
