using System;
using System.Collections.Generic;
using System.IO;
using QingNameZH.Utils;
using Verse;

namespace QingNameZH.Framework
{
    /// <summary>
    /// 扫描所有已加载 mod 的 <c>NamePacks/</c> 目录，得到名称包列表。
    /// 发现规则：
    ///   - 每个 mod 的每个加载目录（foldersToLoadDescendingOrder）下找 NamePacks；
    ///   - NamePacks 的每个子目录 = 一个包（pack.xml 可选，*.csv 必需）；
    ///   - NamePacks 下直接放的 *.csv 也算一个匿名包，方便单文件分享。
    /// 只读操作，可以随时重扫（设置界面的「重新扫描」）。
    /// </summary>
    internal static class NamePackLoader
    {
        private const string PacksFolderName = "NamePacks";

        public static List<NamePack> ScanAll()
        {
            List<NamePack> packs = new List<NamePack>();
            HashSet<string> visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (ModContentPack mod in LoadedModManager.RunningModsListForReading)
            {
                if (mod == null)
                {
                    continue;
                }

                foreach (string folder in mod.foldersToLoadDescendingOrder)
                {
                    if (string.IsNullOrEmpty(folder))
                    {
                        continue;
                    }

                    string packsDir = Path.Combine(folder, PacksFolderName);
                    if (!Directory.Exists(packsDir))
                    {
                        continue;
                    }

                    // 同一个目录可能被多个 mod 共享（理论上不会，防御一下）
                    if (!visitedDirs.Add(packsDir))
                    {
                        continue;
                    }

                    ScanPacksDirectory(packsDir, mod, packs);
                }
            }

            // 按显示名排序，UI 稳定
            packs.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
            return packs;
        }

        private static void ScanPacksDirectory(string packsDir, ModContentPack mod, List<NamePack> output)
        {
            // 1) 子目录形式的包
            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(packsDir);
            }
            catch (Exception ex)
            {
                Log.Warning("[QingNameZH] 无法枚举名称包目录 " + packsDir + "：" + ex.Message);
                return;
            }

            foreach (string dir in subDirs)
            {
                NamePack pack = BuildPackFromDirectory(dir, mod);
                if (pack != null)
                {
                    output.Add(pack);
                }
            }

            // 2) 单文件形式的匿名包（NamePacks/*.csv）
            string[] looseCsv;
            try
            {
                looseCsv = Directory.GetFiles(packsDir, "*.csv", SearchOption.TopDirectoryOnly);
            }
            catch (Exception)
            {
                looseCsv = Array.Empty<string>();
            }

            foreach (string csv in looseCsv)
            {
                NamePack pack = BuildPackFromSingleFile(csv, mod);
                if (pack != null)
                {
                    output.Add(pack);
                }
            }
        }

        private static NamePack BuildPackFromDirectory(string dir, ModContentPack mod)
        {
            string folderName = Path.GetFileName(dir);
            string manifestError;
            NamePackManifest manifest = NamePackManifest.TryLoad(Path.Combine(dir, "pack.xml"), out manifestError);
            if (manifestError != null)
            {
                Log.Warning("[QingNameZH] " + manifestError + "（" + dir + "）");
            }

            NamePack pack = new NamePack
            {
                Id = mod.PackageId + "/" + folderName,
                DisplayName = FirstNonEmpty(manifest?.DisplayName, folderName),
                Author = manifest?.Author ?? string.Empty,
                Description = manifest?.Description ?? string.Empty,
                SourceModName = mod.Name ?? string.Empty,
                SourcePackageId = mod.PackageId ?? string.Empty,
                RootPath = dir,
                IsBuiltIn = IsBuiltInMod(mod),
                Kind = ParseKind(manifest?.Type),
                Category = manifest?.Category ?? "names"
            };

            if (pack.Kind == PackKind.Generator)
            {
                return BuildGeneratorPack(pack, dir);
            }

            if (pack.Kind == PackKind.PlaceGenerator)
            {
                return BuildPlaceGeneratorPack(pack, dir);
            }

            string[] csvFiles;
            try
            {
                csvFiles = Directory.GetFiles(dir, "*.csv", SearchOption.AllDirectories);
            }
            catch (Exception ex)
            {
                Log.Warning("[QingNameZH] 无法读取名称包 " + dir + "：" + ex.Message);
                return null;
            }

            if (csvFiles.Length == 0)
            {
                return null;
            }

            // 同一包内多份 CSV 必须按确定顺序合并：规范里承诺「后读的覆盖先读的」，
            // 而 Directory.GetFiles 的返回顺序不保证（NTFS 通常按名序，但 API 不承诺）。
            // 不排序的话，覆盖关系就成了文件系统的偶然。
            Array.Sort(csvFiles, StringComparer.OrdinalIgnoreCase);

            foreach (string csv in csvFiles)
            {
                pack.CsvFiles.Add(csv);
            }

            CountEntries(pack);
            return pack;
        }

        /// <summary>
        /// 生成器包：读 <c>first_male.txt</c> / <c>first_female.txt</c> / <c>last.txt</c> / <c>nick.txt</c>，
        /// 每行一个词。# 开头的行视为注释。至少要有姓氏与一个性别的名字才算有效包。
        /// </summary>
        private static NamePack BuildGeneratorPack(NamePack pack, string dir)
        {
            pack.MaleNames = ReadWordFile(dir, "first_male");
            pack.FemaleNames = ReadWordFile(dir, "first_female");
            pack.LastNames = ReadWordFile(dir, "last");
            pack.NickNames = ReadWordFile(dir, "nick");

            bool hasFirst = (pack.MaleNames != null && pack.MaleNames.Count > 0)
                            || (pack.FemaleNames != null && pack.FemaleNames.Count > 0);
            if (!hasFirst || pack.LastNames == null || pack.LastNames.Count == 0)
            {
                Log.Warning("[QingNameZH] 生成器包 " + dir + " 缺少 first_male.txt / first_female.txt / last.txt，已跳过");
                return null;
            }

            pack.EntryCount = pack.MaleNames.Count + pack.FemaleNames.Count + pack.LastNames.Count + pack.NickNames.Count;
            return pack;
        }

        /// <summary>
        /// 地名生成器包：读四组词表。
        ///   - <c>settlement_core.txt</c> / <c>settlement_suffix.txt</c>：定居点，核心 + 后缀；
        ///   - <c>faction_core.txt</c> / <c>faction_form.txt</c>：派系与组织，核心 + 政体；
        ///   - <c>landmark_core.txt</c> / <c>landmark_suffix.txt</c>：地标与地图点，核心 + 地形；
        ///   - <c>ship.txt</c>：商船整名（可选）。
        /// 至少要有一组「核心 + 组合词」完整，否则生成出来只能是半截名字，视为无效包。
        /// </summary>
        private static NamePack BuildPlaceGeneratorPack(NamePack pack, string dir)
        {
            pack.PlaceSettlementCore = ReadWordFile(dir, "settlement_core");
            pack.PlaceSettlementSuffix = ReadWordFile(dir, "settlement_suffix");
            pack.PlaceFactionCore = ReadWordFile(dir, "faction_core");
            pack.PlaceFactionForm = ReadWordFile(dir, "faction_form");
            pack.PlaceLandmarkCore = ReadWordFile(dir, "landmark_core");
            pack.PlaceLandmarkSuffix = ReadWordFile(dir, "landmark_suffix");
            pack.PlaceShipNames = ReadWordFile(dir, "ship");

            if (!IsPairComplete(pack.PlaceSettlementCore, pack.PlaceSettlementSuffix)
                && !IsPairComplete(pack.PlaceFactionCore, pack.PlaceFactionForm)
                && !IsPairComplete(pack.PlaceLandmarkCore, pack.PlaceLandmarkSuffix)
                && (pack.PlaceShipNames == null || pack.PlaceShipNames.Count == 0))
            {
                Log.Warning("[QingNameZH] 地名生成包 " + dir +
                            " 缺少可用的词表：至少要有一组 settlement_core + settlement_suffix、faction_core + faction_form、" +
                            "landmark_core + landmark_suffix 完整，或提供 ship.txt，已跳过");
                return null;
            }

            pack.PlaceWordCount = Count(pack.PlaceSettlementCore) + Count(pack.PlaceSettlementSuffix)
                                  + Count(pack.PlaceFactionCore) + Count(pack.PlaceFactionForm)
                                  + Count(pack.PlaceLandmarkCore) + Count(pack.PlaceLandmarkSuffix)
                                  + Count(pack.PlaceShipNames);
            pack.EntryCount = pack.PlaceWordCount;
            return pack;
        }

        private static bool IsPairComplete(List<string> core, List<string> suffix)
        {
            return Count(core) > 0 && Count(suffix) > 0;
        }

        private static int Count(List<string> words)
        {
            return words == null ? 0 : words.Count;
        }

        private static PackKind ParseKind(string type)
        {
            if (string.Equals(type, "generator", StringComparison.OrdinalIgnoreCase))
            {
                return PackKind.Generator;
            }

            if (string.Equals(type, "placegenerator", StringComparison.OrdinalIgnoreCase))
            {
                return PackKind.PlaceGenerator;
            }

            return PackKind.Translator;
        }

        /// <summary>按文件名（不含扩展名、忽略大小写）读取词表；文件不存在返回空列表。</summary>
        private static List<string> ReadWordFile(string dir, string baseName)
        {
            List<string> words = new List<string>();
            string path = null;
            try
            {
                foreach (string file in Directory.GetFiles(dir, "*.txt", SearchOption.TopDirectoryOnly))
                {
                    if (string.Equals(Path.GetFileNameWithoutExtension(file), baseName, StringComparison.OrdinalIgnoreCase))
                    {
                        path = file;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[QingNameZH] 无法读取词表目录 " + dir + "：" + ex.Message);
                return words;
            }

            if (path == null)
            {
                return words;
            }

            try
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    string word = raw.Trim();
                    if (word.Length == 0 || word.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    words.Add(word);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[QingNameZH] 读取词表 " + path + " 失败：" + ex.Message);
            }

            return words;
        }

        private static NamePack BuildPackFromSingleFile(string csvPath, ModContentPack mod)
        {
            string fileName = Path.GetFileNameWithoutExtension(csvPath);
            NamePack pack = new NamePack
            {
                Id = mod.PackageId + "/" + fileName,
                DisplayName = fileName,
                SourceModName = mod.Name ?? string.Empty,
                SourcePackageId = mod.PackageId ?? string.Empty,
                RootPath = Path.GetDirectoryName(csvPath) ?? string.Empty,
                IsBuiltIn = IsBuiltInMod(mod)
            };
            pack.CsvFiles.Add(csvPath);
            CountEntries(pack);
            return pack;
        }

        /// <summary>统计有效词条数与坏行数，顺便暴露编码问题。</summary>
        private static void CountEntries(NamePack pack)
        {
            int count = 0;
            int bad = 0;
            foreach (string csv in pack.CsvFiles)
            {
                int invalidLines;
                List<string> lines = TextFileEncoding.ReadAllLines(csv, out invalidLines);
                bad += invalidLines;
                foreach (string line in lines)
                {
                    if (CsvLineParser.IsSkippable(line))
                    {
                        continue;
                    }

                    if (CsvLineParser.TryParse(line, out _, out _))
                    {
                        count++;
                    }
                    else
                    {
                        bad++;
                    }
                }
            }

            pack.EntryCount = count;
            pack.InvalidLineCount = bad;
        }

        /// <summary>与 About.xml 的 packageId 保持一致；改包名时两处要一起改。</summary>
        private static bool IsBuiltInMod(ModContentPack mod)
        {
            return string.Equals(mod.PackageId, "Qing.NameZH", StringComparison.OrdinalIgnoreCase);
        }

        private static string FirstNonEmpty(string a, string b)
        {
            return string.IsNullOrEmpty(a) ? b : a;
        }
    }
}
