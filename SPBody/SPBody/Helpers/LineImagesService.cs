using ScottPlot;
using ScottPlot.TickGenerators;
using Serilog;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SPBody.Controllers;
using System.Text.Json.Nodes;
using static SPBody.Helpers.JsonHelper;
using Color = ScottPlot.Color;
using ILogger = Serilog.ILogger;
using ImageSharpColor = SixLabors.ImageSharp.Color;
namespace SPBody.Helpers
{
    public class LineImagesService
    {
        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();
        #region TPS 图   
        //public static bool GenTpsImage(TpsResponse tpsRows,string imageName)
        public static bool GenTpsImage(JsonNode tpsRows,string imageName)
        {
            try
            {
                using var ms = GenTpsImageStream(tpsRows);
                if (ms == null)
                {
                    _logger.Error("生成TPS图表失败");
                    return false;
                } 
                var image = SixLabors.ImageSharp.Image.Load(ms);
                string imagesPath = Path.Combine(ConfigInfo.ImagesPath(), imageName);
                image.Save(imagesPath);
                return true;
            }
            catch (Exception ex)
            {
                _logger.Error(ex.Message, "生成TPS图表失败");
                return false;
            }
        }
        public static Stream? GenTpsImageStream(JsonNode tpsResponse, int targetDisplayPoints = 10)
        {
            // 修改这里：直接检查列表数量
            if (tpsResponse == null ||
                (tpsResponse["Successful Transactions per Second"] == null && tpsResponse["Failed Transactions per Second"] == null))
                return null;

            try
            {
                const string fontName = "Arial";
                const int fontSize = 14;
                const int width = 1000;
                const int height = 400;

                // 转换数据为图表所需格式
                var (successYValues, failedYValues, timeLabels) = TpsDataParse(tpsResponse);


                DateTime[] timeStamps = timeLabels.Select(t => DateTime.ParseExact(t, "HH:mm:ss", null)).ToArray();
                double[] xValues = [.. timeStamps.Select(t => t.ToOADate())];

                if (successYValues.Length == 0 && failedYValues.Length == 0)
                    return null;

                var plt = new Plot();

                int dataCount = successYValues.Length;
                // 跳过点位，只显示约 targetDisplayPoints 个点
                double[] plotSuccessY = successYValues;
                double[] plotFailedY = failedYValues;
                string[] plotLabels = timeLabels;
                double[] plotXValues = xValues;  // ✅ 新增：同步过滤X轴


                if (dataCount > targetDisplayPoints)
                {
                    int step = (int)Math.Ceiling((double)dataCount / targetDisplayPoints);

                    var filteredSuccessY = new List<double>();
                    var filteredFailedY = new List<double>();
                    var filteredLabels = new List<string>();
                    var filteredXValues = new List<double>();  // ✅ 新增

                    for (int i = 0; i < dataCount; i += step)
                    {
                        filteredSuccessY.Add(successYValues[i]);
                        filteredFailedY.Add(failedYValues[i]);
                        filteredLabels.Add(timeLabels[i]);
                        filteredXValues.Add(xValues[i]);  // ✅ 新增
                    }

                    // 确保包含最后一个点
                    if (filteredSuccessY.Count > 0 && filteredSuccessY.Last() != successYValues.Last())
                    {
                        filteredSuccessY.Add(successYValues.Last());
                        filteredFailedY.Add(failedYValues.Last());
                        filteredLabels.Add(timeLabels.Last());
                        filteredXValues.Add(xValues.Last());  // ✅ 新增
                    }

                    plotSuccessY = [.. filteredSuccessY];
                    plotFailedY = [.. filteredFailedY];
                    plotLabels = [.. filteredLabels];
                    plotXValues = [.. filteredXValues];  // ✅ 新增
                }



                // 设置 X 轴刻度标签
                //plt.Axes.Bottom.SetTicks(plotXValues, plotLabels);
                var xManualTicks = new ScottPlot.TickGenerators.NumericManual(plotXValues, plotLabels);
                plt.Axes.Bottom.TickGenerator = xManualTicks;


                // 添加成功TPS曲线
                var successLine = plt.Add.Scatter(plotXValues, plotSuccessY);
                successLine.Color = Rgb(0, 15, 255);
                successLine.LineWidth = 2;
                successLine.MarkerSize = 5;
                successLine.MarkerShape = MarkerShape.FilledCircle;
                successLine.LegendText = string.Empty;

                // 添加失败TPS曲线
                var failedLine = plt.Add.Scatter(plotXValues, plotFailedY);
                failedLine.Color = Rgb(255, 40, 255);
                failedLine.LineWidth = 2;
                failedLine.MarkerSize = 5;
                failedLine.MarkerShape = MarkerShape.FilledCircle;
                failedLine.LegendText = string.Empty; 


                plt.Legend.ManualItems.Clear();
                // 手动创建图例项（方块图标）
                var successLegendItem = new ScottPlot.LegendItem
                {
                    LabelText = "Successful Transactions Second",
                    MarkerShape = MarkerShape.FilledSquare,  // 方块图例图标
                    MarkerSize = 4,// 图例图标大小    
                    MarkerLineWidth = 4,// 图例图标边框宽度
                    MarkerStyle = MarkerStyle.None, // 无边框
                    LineStyle = new LineStyle(),// 无线条
                    FillColor = Rgb(0, 15, 255),
                    FillStyle = new FillStyle { Color = Rgb(0, 15, 255) }  // 确保填充
                };

                var FailedLegendItem = new ScottPlot.LegendItem
                {
                    LabelText = "Failed Transactions Second",
                    MarkerShape = MarkerShape.FilledSquare,  // 方块图例图标
                    MarkerSize = 4,// 图例图标大小    
                    MarkerLineWidth = 4,// 图例图标边框宽度
                    MarkerStyle = MarkerStyle.None, // 无边框
                    LineStyle = new LineStyle(),// 无线条
                    FillColor = Rgb(255, 40, 255),
                    FillStyle = new FillStyle { Color = Rgb(255, 40, 255) }  // 确保填充
                };
                plt.Legend.ManualItems.Add(successLegendItem);
                plt.Legend.ManualItems.Add(FailedLegendItem);

                // 设置标签样式
                plt.Axes.Bottom.TickLabelStyle.FontSize = fontSize;//字体大小
                plt.Axes.Bottom.TickLabelStyle.Rotation = 0;//倾斜度
                plt.Axes.Bottom.TickLabelStyle.Alignment = Alignment.UpperLeft;//对齐方式
                plt.Axes.Bottom.TickLabelStyle.OffsetX = -3;//水平偏移

                // 设置Y轴标签样式
                plt.Axes.Left.TickLabelStyle.FontSize = fontSize;

                // 移除顶部边距（因为已经设置了范围）
                plt.Axes.Margins(0,0,0,0);

                // 隐藏次要刻度线
                plt.Axes.Left.MinorTickStyle.Color = Colors.Transparent;

                //自定义线条样式：点划线（2像素实线 + 2像素空白）
                var customLinePattern = new LinePattern([2, 3], 0, "MyDenserDashed");

                // 设置标题和轴标签
                //plt.Title("TPS Trend");

                plt.Axes.Bottom.FrameLineStyle.Color = Colors.Gray;  // X轴线条灰色
                plt.Axes.Left.FrameLineStyle.Color = Colors.Gray;    // Y轴线条灰色

                // 设置轴线样式（实线、虚线等）
                plt.Axes.Top.FrameLineStyle.Pattern = customLinePattern;//
                plt.Axes.Right.FrameLineStyle.Pattern = customLinePattern;
                plt.Axes.Top.FrameLineStyle.Color = Colors.Gray;
                plt.Axes.Right.FrameLineStyle.Color = Colors.Gray;

                //plt.YLabel("Number of transactions/sec");

                // 获取标签对象并设置样式
                var yLabel = plt.Axes.Left.Label;
                var xLabel = plt.Axes.Bottom.Label;
                

                yLabel.FontName = fontName; //标题字体
                yLabel.FontSize = fontSize;
                yLabel.Bold = false;
                yLabel.Italic = true;

                xLabel.FontName = fontName;
                xLabel.FontSize = fontSize;
                xLabel.Bold = false;
                xLabel.Italic = true;

                /*图例设置*/
                // 添加图例
                plt.ShowLegend();
                // 将图例移动到数据区域外部（左上角）
                plt.Legend.IsVisible = true;
                plt.Legend.Alignment = Alignment.UpperLeft;  // 图例相对于数据区域的位置
                // 关键：通过 Margin 将图例移出数据区域
                plt.Legend.Margin = new PixelPadding(left: -60, right: 0, top: -40, bottom: 0);
                plt.Legend.BackgroundColor = Colors.Transparent; // 设置图例背景为透明
                // 去掉图例边框（关键设置）
                plt.Legend.OutlineStyle.Width = 0;  // 边框宽度设为0
                plt.Legend.ShadowColor = Colors.Transparent;  // 设置阴影颜色为透明，确保没有阴影效果
                // 关键：设置图例横向排列
                plt.Legend.Orientation = Orientation.Horizontal;            // 横向排列（而不是默认的垂直）

                plt.Legend.FontSize = fontSize;
                plt.Legend.FontName = fontName;

                /*网格线*/
                // 设置网格样式
                plt.Grid.XAxisStyle.MajorLineStyle.Width = 1;
                plt.Grid.XAxisStyle.MajorLineStyle.Color = Colors.Gray.WithAlpha(.3);
                plt.Grid.XAxisStyle.MajorLineStyle.Pattern = customLinePattern;// 虚线

                plt.Grid.YAxisStyle.MajorLineStyle.Width = 1;
                plt.Grid.YAxisStyle.MajorLineStyle.Color = Colors.Gray.WithAlpha(.3);
                plt.Grid.YAxisStyle.MajorLineStyle.Pattern = customLinePattern;    // 虚线
                plt.FigureBackground.Color = Colors.Transparent;  // 关键：透明背景
                plt.DataBackground.Color = Colors.Transparent;


                // 调整边距
                plt.Layout.Fixed(new PixelPadding(
                    left: 70,
                    right: 40,
                    top: 50,
                    bottom: 50
                ));

                // 获取成功和失败TPS曲线中的最大值
                double maxValue = Math.Max(plotSuccessY.Max(), plotFailedY.Max());

                // 根据最大值计算Y轴刻度间隔（除以6后向下取整到数量级）
                int intervalx = RoundToSignificant(maxValue);

                // 原始最大值（用于计算）
                double newMax = maxValue;

                // 获取最大值的位数基数（1-2位返回1，3位返回10，4位返回100...）
                int pit = GetBaseByDigit(maxValue);

                // 将最大值向上取整到基数的倍数（如 1234 → 1300，基数100）
                double yMax = Math.Ceiling(newMax / pit) * pit;

                // 设置Y轴范围：最大值加上补齐值（整除时加间隔，否则加间隔+间隔/2）
                plt.Axes.SetLimits(bottom: 0, top: yMax + GetResult(yMax, intervalx));

                // 获取Y轴对象
                var yAxis = plt.Axes.Left;

                // 设置Y轴为固定间隔刻度生成器（使用计算出的间隔值）
                yAxis.TickGenerator = new ScottPlot.TickGenerators.NumericFixedInterval(intervalx)
                {
                    LabelFormatter = (value) => value.ToString("F0")  // 刻度标签保留整数
                };

                /// <summary>
                /// 计算Y轴顶部补齐值
                /// </summary>
                /// <param name="a">当前Y轴最大值</param>
                /// <param name="b">刻度间隔</param>
                /// <returns>整除时返回间隔，否则返回间隔 + 间隔/2</returns>
                static double GetResult(double a, double b)
                {
                    // 如果能整除，返回 b
                    if (a % b == 0)
                        return b;

                    // 不能整除，返回 b + b/2（整数除法）
                    return b + b / 2;
                }

                /// <summary>
                /// 计算Y轴刻度间隔（将最大值除以6后向下取整到数量级）
                /// </summary>
                /// <param name="x">数据最大值</param>
                /// <returns>刻度间隔值（如：20, 60, 200, 600, 2000...）</returns>
                static int RoundToSignificant(double x)
                {
                    double y = x / 6.0;  // 期望显示6个刻度，计算每个刻度的间隔

                    // 如果小于10，直接返回
                    if (y < 10) return (int)y;

                    // 获取数量级（10的幂次）
                    double magnitude = Math.Pow(10, Math.Floor(Math.Log10(y)));

                    // 向下取整：只保留第一位数字，后面全为0（如 1245 → 1000）
                    int result = (int)(Math.Floor(y / magnitude) * magnitude);

                    return result;
                }

                /// <summary>
                /// 获取数值的位数基数（用于向上取整）
                /// </summary>
                /// <param name="value">数值</param>
                /// <returns>1-2位返回1，3位返回10，4位返回100，5位返回1000...</returns>
                static int GetBaseByDigit(double value)
                {
                    long absValue = (long)Math.Abs(value);
                    if (absValue == 0) return 1;

                    int digitCount = absValue.ToString().Length;

                    // 1位或2位返回1，否则返回10^(digitCount-2)
                    if (digitCount <= 2) return 1;

                    return (int)Math.Pow(10, digitCount - 2);
                }


                byte[] imageBytes = plt.GetImageBytes(width, height);


                /*背景图*/
                // 使用 ImageSharp 添加渐变背景
                using var chartImage = SixLabors.ImageSharp.Image.Load<Rgba32>(imageBytes);
                // 定义渐变颜色（从上到下）
                var startColor = SixLabors.ImageSharp.Color.FromRgb(254, 254, 254);  // 白色
                var endColor = SixLabors.ImageSharp.Color.FromRgb(229, 236, 246);      // 蓝色
                // 创建渐变背景
                using var gradientBg = new Image<Rgba32>(width, height);
                gradientBg.Mutate(ctx =>
                {
                    // 创建线性渐变画刷
                    var brush = new LinearGradientBrush(
                        new PointF(0, 0),           // 起始点（左上角）
                        new PointF(0, height),      // 结束点（左下角，实现上下渐变）
                        GradientRepetitionMode.None,
                        new ColorStop(0f, startColor),
                        new ColorStop(1f, endColor)
                    );

                    // 填充整个画布
                    ctx.Fill(brush, new Rectangle(0, 0, width, height));
                });
                // 将图表绘制在渐变背景上
                gradientBg.Mutate(ctx => ctx.DrawImage(chartImage, new Point(0, 0), 1f));


                var ms = new MemoryStream();
                gradientBg.SaveAsPng(ms);
                ms.Position = 0;  // 重置位置到开头
                return ms;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"生成TPS图表失败: {ex.Message}");
                return null;
            }
        }
        private static (double[] successYValues, double[] failedYValues, string[] timeLabels) TpsDataParse(JsonNode tpsResponse)
        {
            // 修改这里：直接检查列表数量，因为还没有 HasData 属性
            if (tpsResponse == null ||
                (tpsResponse["Successful Transactions per Second"] == null && tpsResponse["Failed Transactions per Second"] == null))
            {
                return (Array.Empty<double>(), Array.Empty<double>(), Array.Empty<string>());
            }

            var successPoints = tpsResponse["Successful Transactions per Second"];
            var failedPoints = tpsResponse["Failed Transactions per Second"];

            // 收集所有时间点
            var allTimes = new HashSet<DateTime>();
            var successDict = new Dictionary<DateTime, double>();
            var failedDict = new Dictionary<DateTime, double>();
            if(successPoints == null || failedPoints == null)
                return (Array.Empty<double>(), Array.Empty<double>(), Array.Empty<string>());

            foreach (var point in successPoints.AsArray())
            {
                var timeStr = point?[0]?.GetValue<string>();
                var valueStr = point?[1]?.GetValue<double?>();

                if (timeStr == null || valueStr == null) continue;

                var time = DateTime.Parse(timeStr);
                var value = valueStr.Value;
                allTimes.Add(time);
                successDict[time] = value;
            }

            foreach (var point in failedPoints.AsArray())
            {
                var timeStr = point?[0]?.GetValue<string>();
                var valueStr = point?[1]?.GetValue<double?>();

                if (timeStr == null || valueStr == null) continue;

                var time = DateTime.Parse(timeStr);
                var value = valueStr.Value;
                allTimes.Add(time);
                failedDict[time] = value;
            }

            // 按时间排序
            var sortedTimes = allTimes.OrderBy(t => t).ToList();

            var successValues = new List<double>();
            var failedValues = new List<double>();
            var timeLabels = new List<string>();

            foreach (var time in sortedTimes)
            {
                successValues.Add(successDict.GetValueOrDefault(time, 0));
                failedValues.Add(failedDict.GetValueOrDefault(time, 0));
                timeLabels.Add(time.ToString("HH:mm:ss"));
            }

            return (successValues.ToArray(), failedValues.ToArray(), timeLabels.ToArray());
        }

        #endregion

        #region 普米 图
        /// <summary>
        /// <summary>
        /// 生成6张图表并直接合并为一张图片（2行3列）
        /// </summary>
        public static bool GenPromImage(List<PromChartData> promRows,string imageName)
        {
            try
            {
                int spacing = 15;
                using var ms = GenPromImageStream(promRows, spacing);
                if (ms == null)
                {
                    _logger.Error("生成Prom图表失败");
                    return false;
                }
                var image = SixLabors.ImageSharp.Image.Load(ms);
                string imagesPath = Path.Combine(ConfigInfo.ImagesPath(), imageName);
                image.Save(imagesPath);
                return true;

            }
            catch (Exception)
            {
                return false;
            }
        }

        private static Stream? GenPromImageStream(List<PromChartData> chartsData, int spacing = 15)
        {
            try
            {
                const int singleWidth = 300;
                const int singleHeight = 300;

                if (chartsData.Count != 6)
                {
                    throw new ArgumentException($"需要 6 个图表数据，实际提供了 {chartsData.Count} 个");
                }

                int rows = 2;
                int cols = 3;

                int totalWidth = cols * singleWidth + (cols - 1) * spacing;
                int totalHeight = rows * singleHeight + (rows - 1) * spacing;

                using var canvas = new SixLabors.ImageSharp.Image<Rgba32>(totalWidth, totalHeight);
                canvas.Mutate(ctx => ctx.BackgroundColor(ImageSharpColor.White));

                for (int i = 0; i < chartsData.Count; i++)
                {
                    var data = chartsData[i];

                    using var chartImage = GenImageSingle(
                        data.XValues,
                        data.YValues,
                        data.TimeLabels,
                        data.Title,
                        data.XLabel,
                        data.YLabel,
                        singleWidth,
                        singleHeight
                    );

                    if (chartImage == null)
                    {
                        return null;
                    }

                    int row = i / cols;
                    int col = i % cols;
                    int x = col * (singleWidth + spacing);
                    int y = row * (singleHeight + spacing);

                    canvas.Mutate(ctx => ctx.DrawImage(chartImage, new Point(x, y), 1f));
                }

                // 保存到内存流而不是文件
                var memoryStream = new MemoryStream();
                canvas.Save(memoryStream, new SixLabors.ImageSharp.Formats.Png.PngEncoder());
                memoryStream.Position = 0; // 重置位置到开头

                return memoryStream;
            }
            catch (Exception ex)
            {

                Console.WriteLine($"生成监控图表失败: {ex.Message}");
                return null;
            }
        }

        public static bool GenCounterImage(CounterChartData chartData, string imageName)
        {
            var xValues = chartData.XValues;
            var yValues = chartData.YValues;
            var timeLabels = chartData.TimeLabels;
            var title = chartData.Title;
            var image = GenImageSingle(
                xValues: xValues,
                yValues: yValues,
                timeLabels: timeLabels,
                title: title,
                xLabel: "时间 (HH:mm:ss)",
                yLabel: "Requests per Second",
                width: 900,
                height: 600,
                targetDisplayPoints: 10 
            );
            
            if (image == null)
            {
                _logger.Error("生成Counter图表失败");
                return false;
            }
            string imagesPath = Path.Combine(ConfigInfo.ImagesPath(), imageName);
            image.Save(imagesPath);
            return true;
        }

        /// 生成折线图并返回 Image 对象（不保存到本地）
        /// </summary>
        private static SixLabors.ImageSharp.Image? GenImageSingle(double[] xValues, double[] yValues, string[] timeLabels, string title, string xLabel, string yLabel, int width = 800, int height = 600, int targetDisplayPoints = 10)
        {
            try
            {
                Plot plt = new();
                //string fontFilePath = Path.Combine(AppContext.BaseDirectory, "Fonts", "NotoSansCJKsc-Regular.otf");
                //var fontName = Path.GetFileNameWithoutExtension(fontFilePath);
                //ScottPlot.Fonts.AddFontFile("Noto Sans CJK SC", fontFilePath);

                int dataCount = xValues.Length;

                // 跳过点位，只显示约 targetDisplayPoints 个点
                double[] plotX = xValues;
                double[] plotY = yValues;
                string[] plotLabels = timeLabels;

                if (dataCount > targetDisplayPoints)
                {
                    int step = (int)Math.Ceiling((double)dataCount / targetDisplayPoints);

                    var filteredX = new List<double>();
                    var filteredY = new List<double>();
                    var filteredLabels = new List<string>();

                    for (int i = 0; i < dataCount; i += step)
                    {
                        filteredX.Add(xValues[i]);
                        filteredY.Add(yValues[i]);
                        filteredLabels.Add(timeLabels[i]);
                    }

                    if (filteredX.Last() != xValues.Last())
                    {
                        filteredX.Add(xValues.Last());
                        filteredY.Add(yValues.Last());
                        filteredLabels.Add(timeLabels.Last());
                    }

                    plotX = [.. filteredX];
                    plotY = [.. filteredY];
                    plotLabels = [.. filteredLabels];
                }

                var scatter = plt.Add.Scatter(plotX, plotY);
                scatter.Color = Colors.Blue;
                //折线样式
                scatter.LineWidth = 2;
                //折点大小
                scatter.MarkerSize = 3;
                scatter.MarkerShape = MarkerShape.OpenCircle;
                

                // 设置 X 轴刻度标签
                plt.Axes.Bottom.SetTicks(plotX, plotLabels);

                var customFont = new ScottPlot.FontStyle()
                {
                    //Name = fontName,      // 字体名称
                    Size = 12,            // 字号
                    Bold = false,         // 是否粗体
                    Color = Colors.Black  // 字体颜色
                };

                // 设置标签样式：减小字体，旋转角度，调整对齐方式
                plt.Axes.Bottom.TickLabelStyle.FontSize = 11;
                //plt.Axes.Bottom.TickLabelStyle.FontName = fontName; // 设置字体为 Noto Sans CJK SC
                plt.Axes.Bottom.TickLabelStyle.Rotation = 35;  // 35度旋转，避免重叠
                plt.Axes.Bottom.TickLabelStyle.Alignment = Alignment.UpperLeft;//UpperLeft LowerCenter UpperCenter

                //plt.Axes.Left.Label.FontName = fontName; // 设置字体为 Noto Sans CJK SC
                //plt.Axes.Bottom.Label.FontName = fontName; // 设置字体为 Noto Sans CJK SC

                // 关键：设置标签偏移量，让标签向下移动
                // 正值向下移动，负值向上移动
                plt.Axes.Bottom.TickLabelStyle.OffsetX = -3;   // 水平偏移（一般不需要）
                plt.Axes.Bottom.TickLabelStyle.OffsetY = 3;   // 垂直偏移，向下移动x像素

                // 设置标题和Y轴标签
                plt.Title(title);
                //plt.YLabel(yLabel); //左侧标题
               
                // 添加以下代码：设置Y轴从0开始，只显示整数
                plt.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic
                {
                    LabelFormatter = (x) => x.ToString("F0")  // 无小数，显示整数
                };
                plt.Axes.SetLimits(bottom: 0);  // Y轴从0开始

                // 自动调整X轴范围以适应数据
                plt.Axes.AutoScaleX();

                // 获取数据实际范围
                var dataLimits = plt.Axes.GetDataLimits();

                if (plotY.Length == 0 || (dataLimits.Bottom == 0 && dataLimits.Top == 0))
                {
                    // 数据全为0：设置范围0-5，使用 NumericManual 手动指定刻度
                    plt.Axes.SetLimitsY(0, 5);
                    double[] tickPositions = [0, 1, 2, 3, 4, 5];
                    string[] tickLabels = ["0", "1", "2", "3", "4", "5"];
                    plt.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericManual(tickPositions, tickLabels);
                }
                else
                {
                    plt.Axes.SetLimitsY(0, dataLimits.Top);
                    plt.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic
                    {
                        LabelFormatter = (x) => x.ToString("F0")
                    };

                    // 隐藏次要刻度线
                    plt.Axes.Left.MinorTickStyle.Color = Colors.Transparent;
                }

                // 设置网格样式
                plt.Grid.XAxisStyle.MajorLineStyle.Color = Colors.Gray.WithAlpha(.3);
                plt.Grid.YAxisStyle.MajorLineStyle.Color = Colors.Gray.WithAlpha(.3);
                plt.Grid.XAxisStyle.MajorLineStyle.Width = 1;
                plt.Grid.YAxisStyle.MajorLineStyle.Width = 1;

                // 去掉网格线 - 设置线宽为 0
                plt.Grid.XAxisStyle.MajorLineStyle.Width = 0;
                plt.Grid.YAxisStyle.MajorLineStyle.Width = 0;

                // 如果需要去掉次网格线，也设置为 0
                plt.Grid.XAxisStyle.MinorLineStyle.Width = 0;
                plt.Grid.YAxisStyle.MinorLineStyle.Width = 0;

                // 调整边距，给标签留出足够空间
                plt.Layout.Fixed(new PixelPadding(
                    left: 50,   // 左侧边距，给Y轴标签留空间
                    right: 50,  // 右侧边距
                    top: 50,    // 顶部边距，给标题留空间
                    bottom: 55  // 底部边距，给旋转后的X轴标签留空间
                ));
                byte[] imageBytes = plt.GetImageBytes(width, height);
                using var ms = new MemoryStream(imageBytes);
                var image = SixLabors.ImageSharp.Image.Load(ms);

                return image;
            }
            catch (Exception)
            {
                return null;
            }
        }

        #endregion

        public static void RegisterChineseFont()
        {
            // 使用你项目中的字体文件路径
            string fontPath = Path.Combine(AppContext.BaseDirectory, "fonts", "NotoSansCJKsc-Regular.otf");
            string fontName = "Noto Sans CJK SC";  

            if (File.Exists(fontPath))
            {
                // 注册字体文件
                ScottPlot.Fonts.AddFontFile(fontName,fontPath);
                Console.WriteLine($"✅ 中文字体已注册: {fontPath}");
            }
            else
            {
                Console.WriteLine($"❌ 字体文件不存在: {fontPath}");
            }
        }

        private static Color Rgb(int r, int g, int b, int alpha = 255)
        {
            return Color.FromARGB((alpha << 24) | (r << 16) | (g << 8) | b);
        }
    }
    #region 实体类
    public class PromChartData
    {
        public double[] XValues { get; set; } = [];
        public double[] YValues { get; set; } = [];
        public string[] TimeLabels { get; set; } = [];
        public string Title { get; set; } = string.Empty;
        public string XLabel { get; set; } = string.Empty;
        public string YLabel { get; set; } = string.Empty;
    }

    public class CounterChartData
    {
        public double[] XValues { get; set; } = [];
        public double[] YValues { get; set; } = [];
        public string[] TimeLabels { get; set; } = [];
        public string Title { get; set; } = string.Empty;
    }
    #endregion
}