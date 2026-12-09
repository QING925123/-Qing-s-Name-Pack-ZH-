using System;
using System.Text;

namespace QingNameZH.Utils
{
    /// <summary>
    /// 极简 CSV 行解析器。名称包只要两列：原文、译文。
    /// 支持：
    ///   - 空行、以 # 开头的注释行（忽略）
    ///   - 双引号包裹的字段，字段内可含逗号
    ///   - 字段内双引号转义写作两个双引号 ""
    ///   - 只有一列的行视为无效（返回 false）
    /// 多余列会被忽略，不会报错——名称包不追求严格 CSV 兼容。
    /// </summary>
    internal static class CsvLineParser
    {
        /// <summary>空行 / 注释行（# 或 //）应当被跳过：既不算有效词条，也不算坏行。</summary>
        public static bool IsSkippable(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return true;
            }

            string trimmed = line.TrimStart();
            return trimmed.StartsWith("#", StringComparison.Ordinal)
                || trimmed.StartsWith("//", StringComparison.Ordinal);
        }

        /// <summary>尝试解析一行，成功时输出前两列。</summary>
        public static bool TryParse(string line, out string key, out string value)
        {
            key = null;
            value = null;
            if (line == null)
            {
                return false;
            }

            // 跳过空行与注释（# 或 // 开头的行）
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed[0] == '#' || trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                return false;
            }

            bool inQuotes = false;
            StringBuilder current = new StringBuilder(32);
            string first = null;
            string second = null;
            int column = 0;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];

                if (inQuotes)
                {
                    if (c == '"')
                    {
                        // 连续两个引号 = 字面引号
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            current.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        current.Append(c);
                    }
                    continue;
                }

                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    if (column == 0)
                    {
                        first = current.ToString();
                        column = 1;
                    }
                    else if (column == 1)
                    {
                        second = current.ToString();
                        column = 2;
                    }
                    current.Length = 0;
                }
                else
                {
                    current.Append(c);
                }
            }

            // 收尾：把最后一列补上（只关心前两列）
            if (column == 0)
            {
                first = current.ToString();
            }
            else if (column == 1)
            {
                second = current.ToString();
            }

            if (first == null || second == null)
            {
                return false;
            }

            key = first.Trim();
            value = second.Trim();
            return key.Length > 0 && value.Length > 0;
        }
    }
}
