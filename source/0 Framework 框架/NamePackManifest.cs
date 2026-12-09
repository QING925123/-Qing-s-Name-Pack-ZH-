using System;
using System.IO;
using System.Xml;

namespace QingNameZH.Framework
{
    /// <summary>
    /// pack.xml 的解析模型。字段全部是可选的：pack.xml 缺失或字段缺省时用目录名兜底。
    /// 示例：
    /// <code>
    /// &lt;NamePack&gt;
    ///   &lt;displayName&gt;默认人名汉化包&lt;/displayName&gt;
    ///   &lt;author&gt;青茗&lt;/author&gt;
    ///   &lt;description&gt;……&lt;/description&gt;
    ///   &lt;language&gt;ChineseSimplified&lt;/language&gt;
    ///   &lt;version&gt;1&lt;/version&gt;
    /// &lt;/NamePack&gt;
    /// </code>
    /// </summary>
    internal sealed class NamePackManifest
    {
        public string DisplayName;
        public string Author;
        public string Description;

        /// <summary>预留字段：当前版本只解析、不参与任何判定；将来做「包版本过旧」提示时用。</summary>
        public string Language;

        /// <summary>预留字段：同上，当前不参与任何判定。</summary>
        public int Version = 1;

        /// <summary>
        /// 包类型：<c>translator</c>（原文→译文映射，默认）或 <c>generator</c>（纯中文词库，生成时随机取名）。
        /// </summary>
        public string Type = "translator";

        /// <summary>
        /// 设置界面归属页：<c>names</c>（姓名，默认）或 <c>places</c>（地名与组织）。
        /// </summary>
        public string Category = "names";

        /// <summary>读取 pack.xml；文件不存在或解析失败时返回 null，由调用方兜底。</summary>
        public static NamePackManifest TryLoad(string xmlPath, out string error)
        {
            error = null;
            if (!File.Exists(xmlPath))
            {
                return null;
            }

            try
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(xmlPath);
                XmlElement root = doc.DocumentElement;
                if (root == null)
                {
                    error = "pack.xml 没有根节点";
                    return null;
                }

                NamePackManifest manifest = new NamePackManifest();
                manifest.DisplayName = ReadElement(root, "displayName");
                manifest.Author = ReadElement(root, "author");
                manifest.Description = ReadElement(root, "description");
                manifest.Language = ReadElement(root, "language");
                manifest.Type = Normalize(ReadElement(root, "type"), "translator");
                manifest.Category = Normalize(ReadElement(root, "category"), "names");

                string versionText = ReadElement(root, "version");
                if (!int.TryParse(versionText, out manifest.Version))
                {
                    manifest.Version = 1;
                }

                return manifest;
            }
            catch (XmlException ex)
            {
                error = "pack.xml 解析失败：" + ex.Message;
                return null;
            }
            catch (IOException ex)
            {
                error = "pack.xml 读取失败：" + ex.Message;
                return null;
            }
        }

        private static string ReadElement(XmlElement root, string name)
        {
            XmlNode node = root.SelectSingleNode(name);
            return node?.InnerText?.Trim();
        }

        /// <summary>取值小写化；空值回退到默认值，未知值也回退（不阻断加载）。</summary>
        private static string Normalize(string value, string fallback)
        {
            if (string.IsNullOrEmpty(value))
            {
                return fallback;
            }
            return value.Trim().ToLowerInvariant();
        }
    }
}
