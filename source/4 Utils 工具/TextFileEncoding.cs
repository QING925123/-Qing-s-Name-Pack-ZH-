using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QingNameZH.Utils
{
    /// <summary>
    /// 文本文件编码读取。
    /// 名称包统一要求 UTF-8（带不带 BOM 都行）；不做 GB18030 回退——
    /// .NET Core 里没有内置 GBK 解码器，硬回退反而会把文件读成乱码且不报错。
    /// 读到替换字符 U+FFFD 时记一条错误，提示作者转存 UTF-8。
    /// </summary>
    internal static class TextFileEncoding
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>按行读取，自动跳过 UTF-8 BOM。</summary>
        public static List<string> ReadAllLines(string path, out int invalidLineCount)
        {
            invalidLineCount = 0;
            List<string> result = new List<string>(256);
            if (!File.Exists(path))
            {
                return result;
            }

            byte[] bytes = File.ReadAllBytes(path);
            int offset = 0;

            // 去掉 UTF-8 BOM
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                offset = 3;
            }

            string text;
            try
            {
                text = StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                // 非合法 UTF-8：用宽松解码保住能读的部分，并统计坏行
                text = Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
                int bad = 0;
                foreach (char ch in text)
                {
                    if (ch == '\uFFFD')
                    {
                        bad++;
                    }
                }
                invalidLineCount = Math.Max(1, bad / 8);
            }

            using (StringReader reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    result.Add(line);
                }
            }
            return result;
        }
    }
}
