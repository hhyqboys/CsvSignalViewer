using Microsoft.Win32;
using System.IO;

namespace CsvSignalViewer.Services
{
    /// <summary>
    /// 动态定位 TestingSoftware 在本机生成的 CSV 目录。
    /// TestingSoftware 默认写到 %LOCALAPPDATA%\TestingSoftware\RealtimeCsv，
    /// 但安装位置/用户目录可能不同（换机、换用户、装在别的盘），因此按候选列表逐个探测并择优。
    /// </summary>
    public static class CsvFolderLocator
    {
        private const string RealtimeFolderName = "RealtimeCsv";

        /// <summary>返回找到的目录（优先含 CSV 且最新的），找不到返回 null。</summary>
        public static string? FindTestingSoftwareFolder()
        {
            List<string> candidates = CollectCandidates();

            string? best = null;
            long bestScore = long.MinValue;

            foreach (string dir in candidates)
            {
                if (!Directory.Exists(dir))
                {
                    continue;
                }

                int csvCount = 0;
                long newest = 0;

                try
                {
                    foreach (string file in Directory.EnumerateFiles(dir, "*.csv"))
                    {
                        csvCount++;
                        long ticks = File.GetLastWriteTimeUtc(file).Ticks;
                        if (ticks > newest) newest = ticks;
                    }
                }
                catch (Exception)
                {
                    // 目录无权限：跳过
                    continue;
                }

                // 有 CSV 的目录优先级远高于空目录；同样有 CSV 时取最新的
                long score = (csvCount > 0 ? 1_000_000_000_000L : 0) + (long)csvCount * 1_000_000L + newest / 10_000L;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = dir;
                }
            }

            return best;
        }

        private static List<string> CollectCandidates()
        {
            List<string> list = new List<string>();

            void Add(string? dir)
            {
                if (string.IsNullOrWhiteSpace(dir)) return;
                try
                {
                    string full = Path.GetFullPath(dir);
                    if (!list.Contains(full, StringComparer.OrdinalIgnoreCase))
                    {
                        list.Add(full);
                    }
                }
                catch (Exception)
                {
                    // 非法路径忽略
                }
            }

            // 1) TestingSoftware 的默认落盘位置（当前用户 / 漫游 / 公共文档）
            Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TestingSoftware", RealtimeFolderName));
            Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TestingSoftware", RealtimeFolderName));
            Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), "TestingSoftware", RealtimeFolderName));
            Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TestingSoftware", RealtimeFolderName));

            // 2) 从卸载登记里找出 TestingSoftware / ElectricControl 的安装目录，再拼常见数据子目录
            foreach (string installDir in FindInstallLocations())
            {
                Add(Path.Combine(installDir, RealtimeFolderName));
                Add(Path.Combine(installDir, "Csv"));
                Add(Path.Combine(installDir, "CsvData"));
                Add(Path.Combine(installDir, "Data"));
                Add(Path.Combine(installDir, "Logs"));
                Add(installDir);
            }

            // 3) 兜底：在 %LOCALAPPDATA% 下浅层搜名为 RealtimeCsv 的目录（最多两层）
            AddRangeDepth(list, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), 2);

            return list;
        }

        private static void AddRangeDepth(List<string> list, string root, int depth)
        {
            if (depth <= 0 || string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;

            try
            {
                foreach (string dir in Directory.EnumerateDirectories(root))
                {
                    if (Path.GetFileName(dir).Equals(RealtimeFolderName, StringComparison.OrdinalIgnoreCase))
                    {
                        string full = Path.GetFullPath(dir);
                        if (!list.Contains(full, StringComparer.OrdinalIgnoreCase))
                        {
                            list.Add(full);
                        }

                        continue;
                    }

                    AddRangeDepth(list, dir, depth - 1);
                }
            }
            catch (Exception)
            {
                // 权限不足或无此目录
            }
        }

        private static IEnumerable<string> FindInstallLocations()
        {
            List<string> result = new List<string>();

            string[] roots =
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };

            RegistryKey[] hives = { Registry.LocalMachine, Registry.CurrentUser };

            foreach (RegistryKey hive in hives)
            {
                foreach (string root in roots)
                {
                    try
                    {
                        using RegistryKey? uninstall = hive.OpenSubKey(root);
                        if (uninstall is null) continue;

                        foreach (string sub in uninstall.GetSubKeyNames())
                        {
                            try
                            {
                                using RegistryKey? entry = uninstall.OpenSubKey(sub);
                                if (entry is null) continue;

                                string display = (entry.GetValue("DisplayName") as string) ?? string.Empty;
                                if (!display.Contains("TestingSoftware", StringComparison.OrdinalIgnoreCase)
                                    && !display.Contains("ElectricControl", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                    }

                                string? location = entry.GetValue("InstallLocation") as string;
                                if (!string.IsNullOrEmpty(location))
                                {
                                    result.Add(Environment.ExpandEnvironmentVariables(location.Trim('"', ' ')));
                                    continue;
                                }

                                string? icon = entry.GetValue("DisplayIcon") as string;
                                if (!string.IsNullOrEmpty(icon))
                                {
                                    string path = Environment.ExpandEnvironmentVariables(icon.Split(',')[0].Trim('"', ' '));
                                    string? dir = Path.GetDirectoryName(path);
                                    if (!string.IsNullOrEmpty(dir))
                                    {
                                        result.Add(dir);
                                    }
                                }
                            }
                            catch (Exception)
                            {
                                // 单个键读取失败不影响其它
                            }
                        }
                    }
                    catch (Exception)
                    {
                        // 没有该键
                    }
                }
            }

            return result;
        }
    }
}
