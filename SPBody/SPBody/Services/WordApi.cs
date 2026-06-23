using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using System.Text.RegularExpressions;
using Color = DocumentFormat.OpenXml.Wordprocessing.Color;

namespace SPBody.Services
{
    public class WordApi
    {
        #region 字体
        // 创建文档时设置全局字体

        public static void SetSimpleDefaultFont(MainDocumentPart mainPart, int maxHeadingLevel = 9)
        {
            StyleDefinitionsPart stylePart = mainPart.AddNewPart<StyleDefinitionsPart>();
            Styles root = new Styles();

            // 1. 创建默认段落样式
            Style defaultStyle = new Style()
            {
                Type = StyleValues.Paragraph,
                StyleId = "Normal",
                Default = true
            };
            StyleName defaultStyleName = new StyleName() { Val = "Normal" };
            defaultStyle.Append(defaultStyleName);

            StyleRunProperties defaultRunProps = new StyleRunProperties();
            defaultRunProps.Append(new RunFonts()
            {
                Ascii = "SimSun",
                HighAnsi = "SimSun",
                EastAsia = "宋体",
                ComplexScript = "宋体"
            });
            defaultRunProps.Append(new FontSize() { Val = "21" });
            defaultRunProps.Append(new FontSizeComplexScript() { Val = "21" });
            defaultStyle.Append(defaultRunProps);
            root.Append(defaultStyle);

            // 2. 动态创建 1-9 级标题样式
            for (int i = 1; i <= maxHeadingLevel; i++)
            {
                Style heading = new Style()
                {
                    Type = StyleValues.Paragraph,
                    StyleId = $"Heading{i}",
                    CustomStyle = false
                };

                StyleName headingName = new StyleName() { Val = $"heading {i}" };
                heading.Append(headingName);

                // 设置大纲级别（0-8 对应级别 1-9）
                StyleParagraphProperties paraProps = new StyleParagraphProperties();
                paraProps.Append(new OutlineLevel() { Val = i - 1 });

                // 设置不同级别的间距
                int beforeSpacing = i == 1 ? 240 : (i == 2 ? 200 : 160);
                int afterSpacing = i == 1 ? 120 : (i == 2 ? 80 : 60);
                paraProps.Append(new SpacingBetweenLines() { Before = beforeSpacing.ToString(), After = afterSpacing.ToString() });
                heading.Append(paraProps);

                // 设置字体：级别越高字号越大
                StyleRunProperties runProps = new StyleRunProperties();
                runProps.Bold = new Bold();
                int fontSize = i == 1 ? 32 : (i == 2 ? 28 : (i == 3 ? 24 : 22));
                runProps.Append(new FontSize() { Val = (fontSize * 2).ToString() });
                heading.Append(runProps);

                root.Append(heading);
            }

            stylePart.Styles = root;
        }
        public static void SetSimpleDefaultFontOld(MainDocumentPart mainPart)
        {
            // 添加样式定义部分
            StyleDefinitionsPart stylePart = mainPart.AddNewPart<StyleDefinitionsPart>();
            Styles root = new Styles();

            // 1. 创建默认段落样式
            Style defaultStyle = new Style()
            {
                Type = StyleValues.Paragraph,
                StyleId = "Normal",
                Default = true
            };

            StyleName defaultStyleName = new StyleName() { Val = "Normal" };
            defaultStyle.Append(defaultStyleName);

            // 设置字体为宋体
            StyleRunProperties runProperties = new StyleRunProperties();
            runProperties.Append(new RunFonts()
            {
                Ascii = "SimSun",
                HighAnsi = "SimSun",
                EastAsia = "宋体",
                ComplexScript = "宋体"
            });

            // 设置默认字体大小（五号字）
            runProperties.Append(new FontSize() { Val = "21" });
            runProperties.Append(new FontSizeComplexScript() { Val = "21" });

            defaultStyle.Append(runProperties);
            root.Append(defaultStyle);

            // 2. 创建标题1样式（必须有！）
            Style heading1 = new Style()
            {
                Type = StyleValues.Paragraph,
                StyleId = "Heading1",
                CustomStyle = false
            };

            StyleName heading1Name = new StyleName() { Val = "heading 1" };
            heading1.Append(heading1Name);

            // 设置大纲级别（关键！）
            StyleParagraphProperties heading1ParaProps = new StyleParagraphProperties();
            heading1ParaProps.Append(new OutlineLevel() { Val = 0 });
            heading1ParaProps.Append(new SpacingBetweenLines() { Before = "240", After = "120" });
            heading1.Append(heading1ParaProps);

            StyleRunProperties heading1RunProps = new StyleRunProperties();
            heading1RunProps.Bold = new Bold();
            heading1RunProps.Append(new FontSize() { Val = "32" });
            heading1.Append(heading1RunProps);

            root.Append(heading1);

            // 3. 创建标题2样式
            Style heading2 = new Style()
            {
                Type = StyleValues.Paragraph,
                StyleId = "Heading2",
                CustomStyle = false
            };

            StyleName heading2Name = new StyleName() { Val = "heading 2" };
            heading2.Append(heading2Name);

            StyleParagraphProperties heading2ParaProps = new StyleParagraphProperties();
            heading2ParaProps.Append(new OutlineLevel() { Val = 1 });
            heading2ParaProps.Append(new SpacingBetweenLines() { Before = "200", After = "80" });
            heading2.Append(heading2ParaProps);

            StyleRunProperties heading2RunProps = new StyleRunProperties();
            heading2RunProps.Bold = new Bold();
            heading2RunProps.Append(new FontSize() { Val = "28" });
            heading2.Append(heading2RunProps);

            root.Append(heading2);

            // 4. 创建标题3样式
            Style heading3 = new Style()
            {
                Type = StyleValues.Paragraph,
                StyleId = "Heading3",
                CustomStyle = false
            };

            StyleName heading3Name = new StyleName() { Val = "heading 3" };
            heading3.Append(heading3Name);

            StyleParagraphProperties heading3ParaProps = new StyleParagraphProperties();
            heading3ParaProps.Append(new OutlineLevel() { Val = 2 });
            heading3.Append(heading3ParaProps);

            StyleRunProperties heading3RunProps = new StyleRunProperties();
            heading3RunProps.Bold = new Bold();
            heading3RunProps.Append(new FontSize() { Val = "24" });
            heading3.Append(heading3RunProps);

            root.Append(heading3);

            // 保存样式
            stylePart.Styles = root;
        }
        #endregion

        #region 正文
        // 创建段落
        public static Paragraph CreateText(string text, bool isBold, float fontSize, JustificationValues justification, int? indentFirstLine = null)
        {
            Paragraph paragraph = new Paragraph();

            // 创建段落属性
            ParagraphProperties paragraphProperties = new ParagraphProperties();

            // 设置对齐方式
            paragraphProperties.Justification = new Justification()
            {
                Val = justification
            };

            // 设置行间距和段间距
            SpacingBetweenLines spacing = new()
            {
                Before = "100",      // 段前间距 200 twips（约0.35厘米）
                After = "100",         // 段后间距 0 twips
                Line = "280",        // 单倍行距
                LineRule = LineSpacingRuleValues.Auto
            };
            paragraphProperties.SpacingBetweenLines = spacing;


            // 设置缩进 - 这里使用厘米为单位（1厘米=567 twips）
            if (indentFirstLine.HasValue && indentFirstLine.Value > 0)
            {
                // 首行缩进通常为2个字符，1个中文字符≈0.75厘米
                // indentFirstLine.Value = 2 表示缩进2个字符
                int indentTwips = (int)(indentFirstLine.Value * 0.75 * 567);

                paragraphProperties.Indentation = new Indentation()
                {
                    FirstLine = indentTwips.ToString()
                };
            }

            paragraph.AppendChild(paragraphProperties);

            // 创建文本运行
            Run run = new Run();
            RunProperties runProperties = new RunProperties();

            // 设置字体
            runProperties.RunFonts = new RunFonts()
            {
                Ascii = "Times New Roman",
                HighAnsi = "Times New Roman",
                ComplexScript = "Times New Roman"
            };

            if (isBold)
            {
                runProperties.Bold = new Bold();
            }

            runProperties.FontSize = new FontSize()
            {
                Val = (fontSize * 2).ToString()
            };

            runProperties.Color = new Color()
            {
                Val = "000000"
            };

            run.RunProperties = runProperties;
            run.AppendChild(new Text(text));

            paragraph.AppendChild(run);

            return paragraph;
        }


        // 创建空行
        public static Paragraph CreateEmptyLine(JustificationValues justification)
        {
            //return new Paragraph(new StartAsync(new Text("")));
            Paragraph paragraph = new Paragraph();
            // 创建段落属性并设置居中对齐
            ParagraphProperties paragraphProperties = new ParagraphProperties
            {
                Justification = new Justification()
                {
                    Val = justification  // 设置对齐
                }
            };
            paragraph.AppendChild(paragraphProperties);
            paragraph.AppendChild(new Run(new Text("")));
            return paragraph;
        }
        public static Paragraph CreateEmptyLine()
        {
            return CreateEmptyLine(JustificationValues.Left);
        }
        #endregion

        #region 标题
        public static Paragraph CreateTitle(string text, int outlineLevel = 1)
        {
            Paragraph paragraph = new Paragraph();
            ParagraphProperties paragraphProperties = new ParagraphProperties();

            // 方法1：设置大纲级别
            paragraphProperties.Append(new OutlineLevel() { Val = outlineLevel - 1 });

            // 方法2：同时设置样式ID（两种方式都试试）
            paragraphProperties.ParagraphStyleId = new ParagraphStyleId() { Val = $"Heading{outlineLevel}" };

            // 可选：也设置样式名称（有些Word版本需要）
            // paragraphProperties.ParagraphStyleId = new ParagraphStyleId() { Val = $"Heading{outlineLevel}" };

            // 设置其他属性...
            paragraphProperties.Justification = new Justification() { Val = JustificationValues.Left };

            paragraph.AppendChild(paragraphProperties);

            // 创建文本...
            Run run = new Run();
            RunProperties runProperties = new RunProperties();
            runProperties.Bold = new Bold();

            int fontSize = (outlineLevel == 1 ? 20 : (outlineLevel == 2 ? 18 : 16));
            runProperties.Append(new FontSize() { Val = (fontSize * 2).ToString() });

            run.AppendChild(runProperties);
            run.AppendChild(new Text(text));
            paragraph.AppendChild(run);

            return paragraph;
        }
        #endregion

        #region 表格
        public enum TableAlignment
        {
            Left = 0,
            Center = 1,
            Right = 2,
            Start = 3,
            End = 4
        }
        // 创建示例表格
        public class CellMergeInfo
        {
            // 横向合并属性
            public int RowIndex { get; set; }          // 横向合并的行索引
            public int StartColumn { get; set; }       // 起始列索引
            public int EndColumn { get; set; }         // 结束列索引
            public string MergeText { get; set; } = string.Empty;      // 合并后显示的文字

            // 纵向合并属性
            public int StartRow { get; set; }          // 纵向合并起始行
            public int EndRow { get; set; }            // 纵向合并结束行
            public bool IsVerticalMerge { get; set; }  // 是否是纵向合并
        }
        public class TableAlignmentOptions
        {
            public List<JustificationValues> HeaderAlignments { get; set; }
            public List<JustificationValues> DataAlignments { get; set; }

            // 默认构造函数，使用默认对齐规则
            public TableAlignmentOptions()
            {
                // 初始化属性，避免 null 值
                HeaderAlignments = [];
                DataAlignments = [];
                // 默认：表头全部居中对齐
                // 默认：数据行第一列右对齐，第二列左对齐，其他列居中对齐
            }
        }

        // 转换自定义枚举为OpenXML的JustificationValues
        private static TableRowAlignmentValues ConvertTableAlignment(TableAlignment alignment)
        {
            switch (alignment)
            {
                case TableAlignment.Left:
                    return TableRowAlignmentValues.Left;
                case TableAlignment.Center:
                    return TableRowAlignmentValues.Center;
                case TableAlignment.Right:
                    return TableRowAlignmentValues.Right;
                case TableAlignment.Start:
                    // Start通常对应Left
                    return TableRowAlignmentValues.Left;
                case TableAlignment.End:
                    // End通常对应Right
                    return TableRowAlignmentValues.Right;
                default:
                    return TableRowAlignmentValues.Center;
            }
        }
        // 转换自定义枚举为TableRowAlignmentValues

        public static Table CreateSampleTable(List<string> headers, List<List<string>> rows, bool hasBorders = true,
            string width = "8300", 
            List<CellMergeInfo>? mergeInfos = null, 
            List<JustificationValues>? headerAlignments = null,
            List<JustificationValues>? dataAlignments = null, 
            Dictionary<string, JustificationValues>? cellAlignment = null, 
            List<int>? boldRows = null, 
            List<System.Drawing.Color>? rowBackgroundColors = null,
            List<System.Drawing.Color>? headBackgroundColors = null, 
            List<string>? columnWidths = null, 
            TableAlignment tableAlignment = TableAlignment.Center, 
            bool useFontColor = false)
        {
            if (rows == null || rows.Count == 0)
                throw new ArgumentException("行数据不能为空");


            Table table = new();

            // 设置表格属性
            TableProperties tableProperties = new();

            // 设置表格对齐方式
            TableJustification tableJustification = new()
            {
                Val = ConvertTableAlignment(tableAlignment)
            };
            tableProperties.AppendChild(tableJustification);

            // 设置表格布局为自动布局（这样列宽设置会更灵活）
            TableLayout tableLayout = new() { Type = TableLayoutValues.Fixed };
            tableProperties.AppendChild(tableLayout);

            if (hasBorders)
            {
                TableBorders tableBorders = new()
                {
                    TopBorder = new TopBorder() { Val = BorderValues.Single, Size = 4 },
                    BottomBorder = new BottomBorder() { Val = BorderValues.Single, Size = 4 },
                    LeftBorder = new LeftBorder() { Val = BorderValues.Single, Size = 4 },
                    RightBorder = new RightBorder() { Val = BorderValues.Single, Size = 4 },
                    InsideHorizontalBorder = new InsideHorizontalBorder() { Val = BorderValues.Single, Size = 4 },
                    InsideVerticalBorder = new InsideVerticalBorder() { Val = BorderValues.Single, Size = 4 }
                };
                tableProperties.AppendChild(tableBorders);
            }

            if (!string.IsNullOrEmpty(width))
            {
                TableWidth tableWidth = new()
                {
                    Width = width,
                    Type = TableWidthUnitValues.Dxa
                };
                tableProperties.AppendChild(tableWidth);
            }

            table.AppendChild(tableProperties);

            bool hasHeader = headers != null && headers.Count != 0;

            // 首先确定表格有多少列
            int columnCount = 0;
            if (headers != null && headers.Count > 0)
            {
                columnCount = headers.Count;
            }
            else if (rows != null && rows.Count > 0)
            {
                columnCount = rows[0].Count;
            }

            // 在表格属性之后，创建行之前，添加TableGrid定义列宽
            if (columnCount > 0)
            {
                TableGrid tableGrid = new();

                // 计算每列的宽度（单位：twips）
                List<int> finalColumnWidths = CalculateColumnWidthsInTwips(columnCount, width, columnWidths);

                // 为每一列创建GridColumn
                for (int i = 0; i < columnCount; i++)
                {
                    var gridColumn = new GridColumn()
                    {
                        Width = finalColumnWidths[i].ToString()
                    };
                    tableGrid.Append(gridColumn);
                }

                table.AppendChild(tableGrid);
            }

            // 创建列后，需要确保每个单元格都设置了正确的宽度属性
            if (hasHeader)
            {
                // 创建表头行
                TableRow headerRow = new();
                TableRowProperties headerRowProps = new();
                headerRowProps.Append(new TableRowHeight() { Val = 300, HeightType = HeightRuleValues.AtLeast });
                headerRow.AppendChild(headerRowProps);

                System.Drawing.Color? headBackgroundColor = null;
                if (headBackgroundColors != null)
                {
                    headBackgroundColor = headBackgroundColors[0];
                }

                if (headers != null && headers.Count > 0)
                {
                    for (int i = 0; i < headers.Count; i++)
                    {
                        var cell = CreateTableCellWithVerticalCenter(headers[i], true, true, headBackgroundColor);
                        // 设置表头单元格的宽度属性
                        var cellProperties = cell.GetFirstChild<TableCellProperties>();
                        if (cellProperties == null)
                        {
                            cellProperties = new TableCellProperties();
                            cell.AppendChild(cellProperties);
                        }

                        // 设置表头水平对齐方式
                        JustificationValues alignment;
                        if (headerAlignments != null && i < headerAlignments.Count)
                        {
                            alignment = headerAlignments[i];
                        }
                        else
                        {
                            alignment = JustificationValues.Center;
                        }
                        SetCellHorizontalAlignment(cell, alignment);
                        headerRow.Append(cell);
                    }

                }
                table.AppendChild(headerRow);
            }

            // 创建数据行
            for (int rowIndex = 0; rowIndex < rows!.Count; rowIndex++)
            {
                var rowData = rows[rowIndex];
                TableRow dataRow = new();

                bool isRowBold = (boldRows != null && boldRows.Contains(rowIndex));

                System.Drawing.Color? rowBackgroundColor = null;
                if (rowBackgroundColors != null && rowIndex < rowBackgroundColors.Count)
                {
                    rowBackgroundColor = rowBackgroundColors[rowIndex];
                }

                TableRowProperties dataRowProps = new TableRowProperties();
                dataRowProps.Append(new TableRowHeight() { Val = 300, HeightType = HeightRuleValues.AtLeast });
                dataRow.AppendChild(dataRowProps);

                for (int colIndex = 0; colIndex < rowData.Count; colIndex++)
                {

                    var mergeDetail = mergeInfos == null ? null : GetMergeDetail(mergeInfos, rowIndex, colIndex);
                    if (mergeDetail != null)
                    {
                        if (mergeDetail.IsMergeStart)
                        {
                            var cell = CreateTableCellWithVerticalCenter(
                                mergeDetail.CellText,
                                false,
                                isRowBold,
                                rowBackgroundColor);

                            var cellProperties = cell.GetFirstChild<TableCellProperties>();
                            if (cellProperties == null)
                            {
                                cellProperties = new TableCellProperties();
                                cell.AppendChild(cellProperties);
                            }

                            if (rowBackgroundColor.HasValue)
                            {
                                SetCellBackgroundColor(cellProperties, rowBackgroundColor.Value);
                            }

                            if (mergeDetail.HorizontalSpan > 1)
                            {
                                cellProperties.GridSpan = new GridSpan() { Val = mergeDetail.HorizontalSpan };
                            }

                            if (mergeDetail.VerticalSpan > 1)
                            {
                                cellProperties.Append(new VerticalMerge()
                                {
                                    Val = MergedCellValues.Restart
                                });
                            }

                            // 设置单元格宽度
                            TableCellWidth cellWidth = new()
                            {
                                Width = "0", // 设为0，让TableGrid控制宽度
                                Type = TableWidthUnitValues.Auto
                            };
                            cellProperties.Append(cellWidth);

                            JustificationValues alignment;
                            if (dataAlignments != null && colIndex < dataAlignments.Count)
                            {
                                alignment = dataAlignments[colIndex];
                            }
                            else
                            {
                                alignment = GetDefaultDataAlignment(colIndex, hasHeader);
                            }


                            JustificationValues finalAlignment = alignment;
                            //自定义单元格对齐方式
                            if (cellAlignment != null)
                            {
                                var dkey = $"{rowIndex},{colIndex}";
                                if (cellAlignment.ContainsKey(dkey))
                                {
                                    finalAlignment = cellAlignment[dkey];
                                }
                            }
                            SetCellHorizontalAlignment(cell, finalAlignment);


                            dataRow.Append(cell);

                            if (mergeDetail.HorizontalSpan > 1)
                            {
                                colIndex += (mergeDetail.HorizontalSpan - 1);
                            }
                        }
                        else
                        {
                            var cell = CreateTableCellWithVerticalCenter(
                                "",
                                false,
                                isRowBold,
                                rowBackgroundColor);

                            var cellProperties = cell.GetFirstChild<TableCellProperties>();
                            if (cellProperties == null)
                            {
                                cellProperties = new TableCellProperties();
                                cell.AppendChild(cellProperties);
                            }

                            if (rowBackgroundColor.HasValue)
                            {
                                SetCellBackgroundColor(cellProperties, rowBackgroundColor.Value);
                            }

                            if (mergeDetail.VerticalSpan > 1)
                            {
                                cellProperties.Append(new VerticalMerge()
                                {
                                    Val = MergedCellValues.Continue
                                });
                            }

                            // 设置单元格宽度
                            TableCellWidth cellWidth = new TableCellWidth()
                            {
                                Width = "0",
                                Type = TableWidthUnitValues.Auto
                            };
                            cellProperties.Append(cellWidth);

                            JustificationValues alignment;
                            if (dataAlignments != null && colIndex < dataAlignments.Count)
                            {
                                alignment = dataAlignments[colIndex];
                            }
                            else
                            {
                                alignment = GetDefaultDataAlignment(colIndex, hasHeader);
                            }
                            SetCellHorizontalAlignment(cell, alignment);
                            dataRow.Append(cell);

                        }
                    }
                    else
                    {
                        string text = rowData[colIndex];
                        //字体判断，是百分比字符串且大于等于x%，字体标记为红色
                        string? redFontColor = useFontColor && IsGreaterEqual(text, 80) ? "FF0000" : null;
                        TableCell cell = CreateTableCellWithVerticalCenter(text, false, isRowBold, rowBackgroundColor, redFontColor);

                        // 为每个单元格设置宽度属性
                        var cellProperties = cell.GetFirstChild<TableCellProperties>();
                        if (cellProperties == null)
                        {
                            cellProperties = new TableCellProperties();
                            cell.AppendChild(cellProperties);
                        }

                        // 设置单元格宽度
                        TableCellWidth cellWidth = new TableCellWidth()
                        {
                            Width = "0", // 设为0，让TableGrid控制宽度
                            Type = TableWidthUnitValues.Auto
                        };
                        cellProperties.Append(cellWidth);

                        JustificationValues alignment;
                        if (dataAlignments != null && colIndex < dataAlignments.Count)
                        {
                            alignment = dataAlignments[colIndex];
                        }
                        else
                        {
                            alignment = GetDefaultDataAlignment(colIndex, hasHeader);
                        }

                        SetCellHorizontalAlignment(cell, alignment);


                        dataRow.Append(cell);
                    }



                }

                table.AppendChild(dataRow);
            }

            return table;
        }

        public static bool IsGreaterEqual(string input, int number)
        {
            if (string.IsNullOrWhiteSpace(input))
                return false;

            input = input.Trim();

            // 匹配：数字（可包含小数）+ %
            Regex regex = new Regex(@"^\d+(\.\d+)?%$");

            if (!regex.IsMatch(input))
                return false;

            // 提取数字部分并转换为数值
            string numberPart = input.TrimEnd('%');

            if (double.TryParse(numberPart, out double value))
            {
                // 判断是否大于等于number
                return value >= number;
            }

            return false;
        }

        // 计算列宽度的辅助方法（返回twips值）
        private static List<int> CalculateColumnWidthsInTwips(int columnCount, string tableWidth, List<string>? userColumnWidths = null)
        {
            var result = new List<int>();

            // 解析表格总宽度
            int totalTableWidth = ParseWidthToTwips(tableWidth, 8300); // 默认8300 twips

            // 如果用户提供了列宽设置
            if (userColumnWidths != null && userColumnWidths.Count > 0)
            {
                int totalUserWidth = 0;
                var twipsWidths = new List<int>();

                // 首先转换所有用户提供的宽度为twips
                for (int i = 0; i < columnCount; i++)
                {
                    int columnWidth = 0;

                    if (i < userColumnWidths.Count && !string.IsNullOrEmpty(userColumnWidths[i]))
                    {
                        // 解析用户提供的宽度
                        columnWidth = ParseWidthToTwips(userColumnWidths[i], totalTableWidth / columnCount);
                    }
                    else
                    {
                        // 用户没有为这一列指定宽度，计算平均宽度
                        columnWidth = totalTableWidth / columnCount;
                    }

                    twipsWidths.Add(columnWidth);
                    totalUserWidth += columnWidth;
                }

                // 如果用户指定的总宽度不等于表格总宽度，按比例调整
                if (totalUserWidth != 0)
                {
                    double scaleFactor = (double)totalTableWidth / totalUserWidth;
                    for (int i = 0; i < twipsWidths.Count; i++)
                    {
                        result.Add((int)(twipsWidths[i] * scaleFactor));
                    }
                }
                else
                {
                    result = twipsWidths;
                }
            }
            else
            {
                // 用户没有提供列宽设置，平均分配
                int averageWidth = totalTableWidth / columnCount;
                for (int i = 0; i < columnCount; i++)
                {
                    result.Add(averageWidth);
                }
            }

            return result;
        }
        // 解析宽度值转换为twips
        private static int ParseWidthToTwips(string widthValue, int defaultValue)
        {
            if (string.IsNullOrEmpty(widthValue))
                return defaultValue;

            widthValue = widthValue.Trim().ToLower();

            // 去掉可能的单位后缀
            if (widthValue.EndsWith("twips"))
            {
                widthValue = widthValue.Replace("twips", "").Trim();
            }

            if (widthValue == "auto")
            {
                return defaultValue;
            }
            else if (widthValue.EndsWith("%"))
            {
                // 百分比宽度 - 这里我们返回一个固定值，因为百分比需要在表格上下文中计算
                var percentStr = widthValue.Replace("%", "").Trim();
                if (double.TryParse(percentStr, out double percent))
                {
                    return (int)(defaultValue * percent / 100.0);
                }
            }
            else if (widthValue.EndsWith("pt"))
            {
                // 点（point）单位，1pt = 20 twips
                var valueStr = widthValue.Replace("pt", "").Trim();
                if (double.TryParse(valueStr, out double ptValue))
                {
                    return (int)(ptValue * 20);
                }
            }
            else if (widthValue.EndsWith("cm"))
            {
                // 厘米单位，1cm ≈ 567 twips
                var valueStr = widthValue.Replace("cm", "").Trim();
                if (double.TryParse(valueStr, out double cmValue))
                {
                    return (int)(cmValue * 567);
                }
            }
            else if (widthValue.EndsWith("mm"))
            {
                // 毫米单位，1mm ≈ 56.7 twips
                var valueStr = widthValue.Replace("mm", "").Trim();
                if (double.TryParse(valueStr, out double mmValue))
                {
                    return (int)(mmValue * 56.7);
                }
            }
            else if (widthValue.EndsWith("in"))
            {
                // 英寸单位，1in = 1440 twips
                var valueStr = widthValue.Replace("in", "").Trim();
                if (double.TryParse(valueStr, out double inValue))
                {
                    return (int)(inValue * 1440);
                }
            }
            else if (widthValue.EndsWith("px"))
            {
                // 像素单位，1px ≈ 15 twips (近似值)
                var valueStr = widthValue.Replace("px", "").Trim();
                if (double.TryParse(valueStr, out double pxValue))
                {
                    return (int)(pxValue * 15);
                }
            }
            else if (char.IsDigit(widthValue[0]) || widthValue[0] == '-')
            {
                // 纯数字，假定为twips
                if (int.TryParse(widthValue, out int twipsValue))
                {
                    return twipsValue;
                }
            }

            // 默认值
            return defaultValue;
        }
        static JustificationValues GetDefaultDataAlignment(int columnIndex, bool hasHeaders = true)
        {
            // 如果没有表头，所有列都居中对齐
            if (!hasHeaders)
            {
                return JustificationValues.Center;
            }

            // 有表头时使用原有规则
            if (columnIndex == 0)
                return JustificationValues.Right;    // 第一列右对齐
            else if (columnIndex == 1)
                return JustificationValues.Left;     // 第二列左对齐
            else
                return JustificationValues.Center;   // 其他列居中对齐
        }
        // 获取合并详情的方法
        private static MergeDetail? GetMergeDetail(List<CellMergeInfo> mergeInfos, int rowIndex, int colIndex)
        {
            if (mergeInfos == null) return null;

            foreach (var mergeInfo in mergeInfos)
            {
                // 检查横向合并
                if (!mergeInfo.IsVerticalMerge)
                {
                    if (rowIndex == mergeInfo.RowIndex &&
                        colIndex >= mergeInfo.StartColumn &&
                        colIndex <= mergeInfo.EndColumn)
                    {
                        return new MergeDetail
                        {
                            CellText = (colIndex == mergeInfo.StartColumn) ?
                                (string.IsNullOrEmpty(mergeInfo.MergeText) ? "" : mergeInfo.MergeText) : "",
                            HorizontalSpan = mergeInfo.EndColumn - mergeInfo.StartColumn + 1,
                            VerticalSpan = 1,
                            IsMergeStart = colIndex == mergeInfo.StartColumn
                        };
                    }
                }
                // 检查纵向合并
                else
                {
                    if (colIndex == mergeInfo.StartColumn &&
                        rowIndex >= mergeInfo.StartRow &&
                        rowIndex <= mergeInfo.EndRow)
                    {
                        return new MergeDetail
                        {
                            CellText = (rowIndex == mergeInfo.StartRow) ?
                                (string.IsNullOrEmpty(mergeInfo.MergeText) ? "" : mergeInfo.MergeText) : "",
                            HorizontalSpan = 1,
                            VerticalSpan = mergeInfo.EndRow - mergeInfo.StartRow + 1,
                            IsMergeStart = rowIndex == mergeInfo.StartRow
                        };
                    }
                }
            }
            return null;
        }
        private class MergeDetail
        {
            public string CellText { get; set; } = string.Empty;
            public int HorizontalSpan { get; set; } = 1;
            public int VerticalSpan { get; set; } = 1;
            public bool IsMergeStart { get; set; } = true;
        }
        // 创建带垂直居中的表格单元格
        static TableCell CreateTableCellWithVerticalCenter(string text, bool isHeader, bool isBold = false, System.Drawing.Color? backgroundColor = null, string? fontColor = null)
        {
            TableCell cell = new();

            // 单元格属性 - 关键部分
            TableCellProperties cellProperties = new TableCellProperties();

            // 设置垂直居中
            cellProperties.Append(
                new TableCellVerticalAlignment()
                {
                    Val = TableVerticalAlignmentValues.Center
                }
            );

            // 设置单元格宽度
            cellProperties.Append(new TableCellWidth() { Type = TableWidthUnitValues.Auto });

            // 设置背景色（如果有）
            if (backgroundColor.HasValue)
            {
                SetCellBackgroundColor(cellProperties, backgroundColor.Value);
            }

            cell.AppendChild(cellProperties);

            // 段落
            Paragraph paragraph = new Paragraph();

            // 段落属性
            ParagraphProperties paragraphProperties = new ParagraphProperties();

            // 确保没有额外间距影响垂直居中
            paragraphProperties.Append(
                new SpacingBetweenLines()
                {
                    After = "0",
                    Before = "0",
                    Line = "240",
                    LineRule = LineSpacingRuleValues.Auto
                },
                new Indentation()
                {
                    Left = "100"// 缩进：表格内字体与左侧边框距离
                }
            );

            paragraph.AppendChild(paragraphProperties);

            RunProperties runProperties = new RunProperties();
            // 文本运行
            Run run = new Run();
            if (isBold || isHeader)
            {
                runProperties.Bold = new Bold();
            }
            // 单元格字体颜色
            if (!string.IsNullOrEmpty(fontColor))
            {
                runProperties.Append(new Color() { Val = fontColor });
            }

            run.AppendChild(runProperties);

            run.AppendChild(new Text(text));
            paragraph.AppendChild(run);
            cell.AppendChild(paragraph);

            return cell;
        }
        // 设置单元格背景色的辅助方法
        private static void SetCellBackgroundColor(TableCellProperties cellProperties, System.Drawing.Color color)
        {
            // 将System.Drawing.Color转换为十六进制RGB字符串
            string hexColor = string.Format("{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);

            // 创建填充
            Shading shading = new Shading()
            {
                Color = "auto",  // 这个通常设为auto
                Fill = hexColor,  // 设置填充色
                Val = ShadingPatternValues.Clear  // 设置为实心填充
            };

            cellProperties.AppendChild(shading);
        }
        // 设置单元格水平对齐方式
        static void SetCellHorizontalAlignment(TableCell cell, JustificationValues alignment)
        {
            var paragraph = cell.Elements<Paragraph>().FirstOrDefault();
            if (paragraph == null)
                return;

            var paraProperties = paragraph.Elements<ParagraphProperties>().FirstOrDefault();
            if (paraProperties == null)
            {
                paraProperties = new ParagraphProperties();
                paragraph.AppendChild(paraProperties);
            }

            paraProperties.Justification = new Justification() { Val = alignment };
        }
        // 设置单元格字体颜色
        static void SetCellFontColor(TableCell cell, string color)
        {
            Paragraph para = new Paragraph();
            Run run = new Run();

            // 设置字体颜色
            RunProperties runProps = new RunProperties();
            runProps.Append(new Color() { Val = color });
            run.Append(runProps);

            para.Append(run);
            cell.Append(para);
        }
        #endregion

        #region 图片

        // 简化的图片创建方法（最接近CreateTable的风格）
        public static Paragraph CreateImage(MainDocumentPart mainPart, Stream imageStream, int width = 400, int height = 300, string description = "")
        {
            // 参数验证
            ArgumentNullException.ThrowIfNull(mainPart);

            try
            {
                byte[] imageBytes = [];
                using (MemoryStream ms = new())
                {
                    imageStream.CopyTo(ms);
                    imageBytes = ms.ToArray();
                }

                // 添加图片到文档
                //byte[] imageBytes = File.ReadAllBytes(imagePath);
                //string extension = Path.GetExtension(imagePath);
                PartTypeInfo imageType = ImagePartType.Png;

                ImagePart imagePart = mainPart.AddImagePart(imageType);
                using (var stream = new MemoryStream(imageBytes))
                {
                    imagePart.FeedData(stream);
                }

                string relationshipId = mainPart.GetIdOfPart(imagePart);
                JustificationValues alignment = JustificationValues.Center;
                // 创建图片段落
                return CreateImageParagraphInternal(relationshipId, width, height, alignment, description);
            }
            catch
            {
                // 返回空段落或错误段落
                return new Paragraph(new Run(new Text("【图片加载失败】")));
            }
        }
        public static Paragraph CreateImage(MainDocumentPart mainPart, string imagePath, int width = 400, int height = 300, string description = "")
        {
            // 参数验证
            if (mainPart == null) throw new ArgumentNullException(nameof(mainPart));
            if (string.IsNullOrEmpty(imagePath)) throw new ArgumentException("图片路径不能为空");
            if (!File.Exists(imagePath)) throw new FileNotFoundException($"图片不存在: {imagePath}");

            try
            {
                // 添加图片到文档
                byte[] imageBytes = File.ReadAllBytes(imagePath);
                string extension = Path.GetExtension(imagePath);
                PartTypeInfo imageType = GetImagePartType(extension);

                ImagePart imagePart = mainPart.AddImagePart(imageType);
                using (var stream = new MemoryStream(imageBytes))
                {
                    imagePart.FeedData(stream);
                }

                string relationshipId = mainPart.GetIdOfPart(imagePart);
                JustificationValues alignment = JustificationValues.Center;
                // 创建图片段落
                return CreateImageParagraphInternal(relationshipId, Path.GetFileName(imagePath), width, height, alignment, description);
            }
            catch
            {
                // 返回空段落或错误段落
                return new Paragraph(new Run(new Text("【图片加载失败】")));
            }
        }

        // 内部创建图片段落
        private static Paragraph CreateImageParagraphInternal(string relationshipId, string fileName, int width, int height, JustificationValues alignment, string description)
        {
            Paragraph paragraph = new Paragraph();

            // 段落属性
            ParagraphProperties paraProps = new ParagraphProperties
            {
                Justification = new Justification() { Val = alignment }
            };
            paragraph.AppendChild(paraProps);

            // 创建Drawing
            Drawing drawing = new Drawing();

            // Inline对象
            var inline = new DocumentFormat.OpenXml.Drawing.Wordprocessing.Inline();

            // 大小（转换为EMU）
            long emuWidth = width * 9525L;
            long emuHeight = height * 9525L;

            inline.Append(new DocumentFormat.OpenXml.Drawing.Wordprocessing.Extent()
            {
                Cx = emuWidth,
                Cy = emuHeight
            });

            // 效果范围
            inline.Append(new DocumentFormat.OpenXml.Drawing.Wordprocessing.EffectExtent()
            {
                LeftEdge = 0L,
                TopEdge = 0L,
                RightEdge = 0L,
                BottomEdge = 0L
            });

            // 文档属性
            inline.Append(new DocumentFormat.OpenXml.Drawing.Wordprocessing.DocProperties()
            {
                Id = 1U,
                Name = fileName
            });

            // 创建图形
            var graphic = new DocumentFormat.OpenXml.Drawing.Graphic();
            var graphicData = new DocumentFormat.OpenXml.Drawing.GraphicData();
            graphicData.Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture";

            // 创建图片
            var picture = new DocumentFormat.OpenXml.Drawing.Pictures.Picture();

            // 非视觉属性
            picture.Append(new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureProperties(
                new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualDrawingProperties()
                {
                    Id = 0U,
                    Name = fileName,
                    Description = description
                },
                new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureDrawingProperties()
            ));

            // Blip填充
            picture.Append(new DocumentFormat.OpenXml.Drawing.Pictures.BlipFill(
                new DocumentFormat.OpenXml.Drawing.Blip() { Embed = relationshipId },
                new DocumentFormat.OpenXml.Drawing.Stretch()
            ));

            // 形状属性
            picture.Append(new DocumentFormat.OpenXml.Drawing.Pictures.ShapeProperties(
                new DocumentFormat.OpenXml.Drawing.Transform2D(
                    new DocumentFormat.OpenXml.Drawing.Offset() { X = 0L, Y = 0L },
                    new DocumentFormat.OpenXml.Drawing.Extents() { Cx = emuWidth, Cy = emuHeight }
                ),
                new DocumentFormat.OpenXml.Drawing.PresetGeometry(
                    new DocumentFormat.OpenXml.Drawing.AdjustValueList()
                )
                { Preset = DocumentFormat.OpenXml.Drawing.ShapeTypeValues.Rectangle }
            ));

            graphicData.Append(picture);
            graphic.Append(graphicData);
            inline.Append(graphic);

            drawing.Append(inline);

            // 添加到段落
            Run run = new Run();
            run.AppendChild(drawing);
            paragraph.AppendChild(run);

            return paragraph;
        }
        private static Paragraph CreateImageParagraphInternal(string relationshipId, int width, int height, JustificationValues alignment, string description)
        {
            Paragraph paragraph = new Paragraph();

            // 段落属性
            ParagraphProperties paraProps = new ParagraphProperties();
            paraProps.Justification = new Justification() { Val = alignment };
            paragraph.AppendChild(paraProps);

            // 创建Drawing
            Drawing drawing = new Drawing();

            // Inline对象
            var inline = new DocumentFormat.OpenXml.Drawing.Wordprocessing.Inline();

            // 大小（转换为EMU）
            long emuWidth = width * 9525L;
            long emuHeight = height * 9525L;

            inline.Append(new DocumentFormat.OpenXml.Drawing.Wordprocessing.Extent()
            {
                Cx = emuWidth,
                Cy = emuHeight
            });

            // 效果范围
            inline.Append(new DocumentFormat.OpenXml.Drawing.Wordprocessing.EffectExtent()
            {
                LeftEdge = 0L,
                TopEdge = 0L,
                RightEdge = 0L,
                BottomEdge = 0L
            });

            // 文档属性
            inline.Append(new DocumentFormat.OpenXml.Drawing.Wordprocessing.DocProperties()
            {
                Id = 1U,
                //Name = fileName
            });

            // 创建图形
            var graphic = new DocumentFormat.OpenXml.Drawing.Graphic();
            var graphicData = new DocumentFormat.OpenXml.Drawing.GraphicData();
            graphicData.Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture";

            // 创建图片
            var picture = new DocumentFormat.OpenXml.Drawing.Pictures.Picture();

            // 非视觉属性
            picture.Append(new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureProperties(
                new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualDrawingProperties()
                {
                    Id = 0U,
                    //Name = fileName,
                    Description = description
                },
                new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureDrawingProperties()
            ));

            // Blip填充
            picture.Append(new DocumentFormat.OpenXml.Drawing.Pictures.BlipFill(
                new DocumentFormat.OpenXml.Drawing.Blip() { Embed = relationshipId },
                new DocumentFormat.OpenXml.Drawing.Stretch()
            ));

            // 形状属性
            picture.Append(new DocumentFormat.OpenXml.Drawing.Pictures.ShapeProperties(
                new DocumentFormat.OpenXml.Drawing.Transform2D(
                    new DocumentFormat.OpenXml.Drawing.Offset() { X = 0L, Y = 0L },
                    new DocumentFormat.OpenXml.Drawing.Extents() { Cx = emuWidth, Cy = emuHeight }
                ),
                new DocumentFormat.OpenXml.Drawing.PresetGeometry(
                    new DocumentFormat.OpenXml.Drawing.AdjustValueList()
                )
                { Preset = DocumentFormat.OpenXml.Drawing.ShapeTypeValues.Rectangle }
            ));

            graphicData.Append(picture);
            graphic.Append(graphicData);
            inline.Append(graphic);

            drawing.Append(inline);

            // 添加到段落
            Run run = new Run();
            run.AppendChild(drawing);
            paragraph.AppendChild(run);

            return paragraph;
        }


        static PartTypeInfo GetImagePartType(string extension)
        {
            if (string.IsNullOrEmpty(extension))
                return ImagePartType.Jpeg;

            switch (extension.ToLower())
            {
                case ".jpg":
                case ".jpeg":
                    return ImagePartType.Jpeg;
                case ".png":
                    return ImagePartType.Png;
                case ".gif":
                    return ImagePartType.Gif;
                case ".bmp":
                    return ImagePartType.Bmp;
                case ".ico":
                    return ImagePartType.Icon;
                case ".tiff":
                case ".tif":
                    return ImagePartType.Tiff;
                case ".svg":
                    return ImagePartType.Svg;
                case ".emf":
                    return ImagePartType.Emf;
                case ".wmf":
                    return ImagePartType.Wmf;
                default:
                    return ImagePartType.Jpeg; // 默认
            }
        }
        #endregion

        #region 目录
        public static Paragraph CreateTOCItem(string text, int level, int page)
        {
            Paragraph paragraph = new Paragraph();

            // 设置缩进
            ParagraphProperties paraProps = new ParagraphProperties();

            // 根据级别设置缩进
            int leftIndent;
            switch (level)
            {
                case 1:
                    leftIndent = 0;
                    break;
                case 2:
                    leftIndent = 360;
                    break;
                case 3:
                    leftIndent = 720;
                    break;
                default:
                    leftIndent = (level - 1) * 360;
                    break;
            }

            paraProps.Append(new Indentation() { Left = leftIndent.ToString() });

            // 设置制表符用于页码对齐
            paraProps.Append(new Tabs(
                new TabStop()
                {
                    Val = TabStopValues.Right,
                    Leader = TabStopLeaderCharValues.Dot,
                    Position = 9000
                }
            ));

            paragraph.AppendChild(paraProps);

            // 添加标题文本
            Run textRun = new Run();

            // 根据级别设置字体大小
            RunProperties textProps = new RunProperties();
            textProps.Append(new FontSize() { Val = (24).ToString() });

            // 一级标题加粗
            //if (level == 1)
            //{
            //    textProps.Bold = new Bold();
            //}

            textRun.AppendChild(textProps);
            textRun.AppendChild(new Text(text));

            paragraph.AppendChild(textRun);

            // 添加制表符
            Run tabRun = new Run();
            tabRun.AppendChild(new TabChar());
            paragraph.AppendChild(tabRun);

            // 添加页码
            Run pageRun = new Run();
            RunProperties pageProps = new RunProperties();
            pageProps.Append(new FontSize() { Val = (24).ToString() });
            pageRun.AppendChild(pageProps);
            pageRun.AppendChild(new Text(page.ToString()));
            paragraph.AppendChild(pageRun);

            return paragraph;
        }

        // 创建分页符
        public static Paragraph CreatePageBreak()
        {
            Paragraph paragraph = new Paragraph();
            Run run = new Run();
            run.AppendChild(new Break() { Type = BreakValues.Page });
            paragraph.AppendChild(run);
            return paragraph;
        }
        public static Paragraph CreateTOCHeading()
        {
            Paragraph paragraph = new Paragraph();

            ParagraphProperties paraProps = new ParagraphProperties();
            paraProps.Justification = new Justification() { Val = JustificationValues.Center };
            //paraProps.Append(new SpacingBetweenLines() { Before = "240", After = "120" });
            paraProps.Append(new SpacingBetweenLines() { Before = "50", After = "50" });
            paragraph.AppendChild(paraProps);

            Run run = new Run();
            RunProperties runProps = new RunProperties();
            runProps.Bold = new Bold();
            runProps.Append(new FontSize() { Val = "36" });
            run.AppendChild(runProps);
            run.AppendChild(new Text("目录"));

            paragraph.AppendChild(run);
            return paragraph;
        }
        #endregion
    }
}
